using BackendV2.Gateway.Health;
using BackendV2.Models;
using Microsoft.Extensions.Time.Testing;
using WireProtocol.Usms;

namespace BackendV2.Tests;

/// <summary>Luật sức khoẻ tuyến của hợp đồng v1.0 (B7, phần Station): LWT, im lặng 90 s, mất broker 10 s.</summary>
public class HealthTrackerV1Tests
{
    private static readonly TimeSpan NodeTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan BrokerLoss = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
    private readonly HealthTracker _tracker = new(NodeTimeout, Silence, BrokerLoss);

    private DateTimeOffset Now => _time.GetUtcNow();

    private void LineWithNodesOnline(int line, params byte[] nodes)
    {
        _tracker.GatewayTraffic(line, Now);
        foreach (var node in nodes)
        {
            _tracker.NodeSeen(line, node, Now, null);
        }
    }

    [Fact]
    public void Lwt_makes_the_line_lost_and_its_nodes_unknown()
    {
        LineWithNodesOnline(1, 1, 2);
        LineWithNodesOnline(2, 1);
        _time.Advance(TimeSpan.FromSeconds(5));

        var transitions = _tracker.GatewayState(1, online: false, Now);

        Assert.Equal(Liveness.Offline, _tracker.Gateways().Single(g => g.LineId == 1).State);
        Assert.All(_tracker.Nodes().Where(n => n.LineId == 1), n => Assert.Equal(Liveness.Unknown, n.State));
        Assert.Equal(3, transitions.Count);
        Assert.Equal(Liveness.Online, _tracker.Gateways().Single(g => g.LineId == 2).State);
        Assert.Equal(Liveness.Online, _tracker.Nodes().Single(n => n.LineId == 2).State);
    }

    [Fact]
    public void Silence_of_90_seconds_makes_the_line_lost_and_its_nodes_unknown()
    {
        LineWithNodesOnline(1, 1);

        _time.Advance(TimeSpan.FromSeconds(89));
        Assert.Empty(_tracker.TickSilence(Now));

        _time.Advance(TimeSpan.FromSeconds(1));
        var transitions = _tracker.TickSilence(Now);

        Assert.Equal(Liveness.Offline, _tracker.Gateways().Single().State);
        Assert.Equal(Liveness.Unknown, _tracker.Nodes().Single().State);
        Assert.True(transitions[0].IsGateway);
        Assert.Equal((Liveness.Online, Liveness.Offline), (transitions[0].From, transitions[0].To));
        Assert.Empty(_tracker.TickSilence(Now)); // Không báo lại mỗi giây.
    }

    [Fact]
    public void Any_traffic_restarts_the_silence_window_and_revives_a_lost_line()
    {
        LineWithNodesOnline(1, 1);
        _time.Advance(TimeSpan.FromSeconds(80));
        _tracker.GatewayTraffic(1, Now);

        _time.Advance(TimeSpan.FromSeconds(80));
        Assert.Empty(_tracker.TickSilence(Now));

        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Single(_tracker.TickSilence(Now), t => t.IsGateway);

        var back = _tracker.GatewayTraffic(1, Now);
        Assert.Equal(Liveness.Online, Assert.Single(back).To);
        Assert.Equal(Liveness.Online, _tracker.Gateways().Single().State);
    }

    [Fact]
    public void Silence_rule_is_off_when_not_configured()
    {
        var legacy = new HealthTracker(NodeTimeout);
        legacy.GatewayState(1, online: true, Now);

        Assert.Empty(legacy.TickSilence(Now + TimeSpan.FromHours(1)));
        Assert.Empty(legacy.ObserveBroker(connected: false, since: Now, Now + TimeSpan.FromHours(1)));
        Assert.Equal(Liveness.Online, legacy.Gateways().Single().State);
    }

    [Fact]
    public void Broker_lost_for_10_seconds_makes_every_line_unknown()
    {
        LineWithNodesOnline(1, 1, 2);
        LineWithNodesOnline(2, 1);
        var lostAt = Now;

        _time.Advance(TimeSpan.FromSeconds(9));
        Assert.Empty(_tracker.ObserveBroker(connected: false, lostAt, Now));
        Assert.All(_tracker.Gateways(), g => Assert.Equal(Liveness.Online, g.State));

        _time.Advance(TimeSpan.FromSeconds(1));
        var transitions = _tracker.ObserveBroker(connected: false, lostAt, Now);

        Assert.All(_tracker.Gateways(), g => Assert.Equal(Liveness.Unknown, g.State));
        Assert.All(_tracker.Nodes(), n => Assert.Equal(Liveness.Unknown, n.State));
        Assert.Equal(5, transitions.Count);
        Assert.Empty(_tracker.ObserveBroker(connected: false, lostAt, Now)); // Chỉ áp một lần cho mỗi lần mất.
    }

    [Fact]
    public void Short_broker_loss_changes_nothing()
    {
        LineWithNodesOnline(1, 1);
        var lostAt = Now;
        _time.Advance(TimeSpan.FromSeconds(4));

        Assert.Empty(_tracker.ObserveBroker(connected: false, lostAt, Now));
        Assert.Empty(_tracker.ObserveBroker(connected: true, Now, Now));
        Assert.Equal(Liveness.Online, _tracker.Gateways().Single().State);
    }

    [Fact]
    public void Silence_rule_stays_suspended_until_a_full_window_has_passed_after_the_broker_is_back()
    {
        LineWithNodesOnline(1, 1);
        var lostAt = Now;
        _time.Advance(TimeSpan.FromSeconds(10));
        _tracker.ObserveBroker(connected: false, lostAt, Now);

        // Mất broker rất lâu: luật im lặng không được làm tuyến thành Mất.
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.Empty(_tracker.TickSilence(Now));
        Assert.Equal(Liveness.Unknown, _tracker.Gateways().Single().State);

        var backAt = Now;
        _tracker.ObserveBroker(connected: true, backAt, backAt);
        _time.Advance(TimeSpan.FromSeconds(89));
        Assert.Empty(_tracker.TickSilence(Now));

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Single(_tracker.TickSilence(Now), t => t.IsGateway && t.To == Liveness.Offline);
    }

    [Fact]
    public void Traffic_after_the_broker_is_back_brings_the_line_from_unknown_to_online_and_nodes_get_a_fresh_deadline()
    {
        LineWithNodesOnline(1, 1);
        var lostAt = Now;
        _time.Advance(TimeSpan.FromSeconds(10));
        _tracker.ObserveBroker(connected: false, lostAt, Now);
        _time.Advance(TimeSpan.FromSeconds(60));
        _tracker.ObserveBroker(connected: true, Now, Now);
        _tracker.ResetDeadlines(Now); // DeviceHealthService gọi khi nối lại; không được làm sống lại node của tuyến chưa rõ.

        Assert.Empty(_tracker.Tick(Now + NodeTimeout + TimeSpan.FromSeconds(1)));
        Assert.Equal(Liveness.Unknown, _tracker.Nodes().Single().State);

        var back = _tracker.GatewayTraffic(1, Now);
        Assert.Equal(Liveness.Online, Assert.Single(back).To);
        var offline = _tracker.Tick(Now + NodeTimeout);
        Assert.Equal(Liveness.Unknown, Assert.Single(offline).From);
    }

    [Fact]
    public void Status_keeps_the_gateway_minor_version()
    {
        _tracker.GatewayStatus(1, """{"version":"1.4.0"}""", Now, protocolMinor: 3);

        Assert.Equal(3, _tracker.Gateways().Single().ProtocolMinor);
        Assert.Equal("""{"version":"1.4.0"}""", _tracker.Gateways().Single().StatusJson);
    }

    [Fact]
    public void Node_link_fact_is_kept_as_is_and_dropped_with_the_node_and_line()
    {
        var fact = new NodeLinkFact("up", Now.AddSeconds(-10), "down", null, "10.0.1.12", Now);
        _tracker.NodeLink(1, 3, fact);
        _tracker.NodeLink(2, 3, fact with { Lan = "down" });

        Assert.Equal(fact, _tracker.LinkOf(1, 3));
        Assert.Equal("down", _tracker.LinkOf(2, 3)!.Lan);
        Assert.Null(_tracker.LinkOf(1, 4));

        _tracker.RemoveNode(1, 3);
        Assert.Null(_tracker.LinkOf(1, 3));
        _tracker.RemoveLine(2);
        Assert.Null(_tracker.LinkOf(2, 3));
    }

    [Fact]
    public void Latest_linkstats_is_kept_per_gateway()
    {
        _tracker.AddLine(1);
        var stats = new UsmsLinkStatsMessage { WindowSeconds = 60, Nodes = [new UsmsNodeLinkStats { Node = 3, Records = 10 }] };

        _tracker.GatewayLinkStats(1, stats, Now);

        Assert.Same(stats, _tracker.Gateways().Single().LinkStats);
    }
}
