using BackendV2.Gateway;
using BackendV2.Gateway.Alerts;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Ingestion;
using BackendV2.Gateway.Ingress;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway.Provisioning;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using WireProtocol;
using WireProtocol.Usms;

namespace BackendV2.Tests.Ingress;

internal sealed class FakeHealth : IGatewayHealth
{
    public List<(int Line, byte Node, KeepAliveStatus? Status)> NodeSeen { get; } = [];
    public List<(int Line, bool Online)> GatewayStates { get; } = [];
    public List<int> Traffic { get; } = [];
    public List<(int Line, UsmsStatusMessage Status)> Statuses { get; } = [];
    public List<(int Line, byte Node, UsmsLinkMessage Link, DateTimeOffset At)> Links { get; } = [];
    public List<(int Line, UsmsLinkStatsMessage Stats)> LinkStats { get; } = [];
    public bool GatewayOnline { get; set; } = true;

    public void OnNodeSeen(int lineId, byte nodeByteId, KeepAliveStatus? status = null) => NodeSeen.Add((lineId, nodeByteId, status));

    public void OnGatewayState(int lineId, bool online) => GatewayStates.Add((lineId, online));

    public void OnGatewayTraffic(int lineId) => Traffic.Add(lineId);

    public void OnGatewayStatus(int lineId, UsmsStatusMessage status) => Statuses.Add((lineId, status));

    public void OnNodeLink(int lineId, byte nodeByteId, UsmsLinkMessage link, DateTimeOffset receivedAt) =>
        Links.Add((lineId, nodeByteId, link, receivedAt));

    public void OnLinkStats(int lineId, UsmsLinkStatsMessage stats, DateTimeOffset receivedAt) => LinkStats.Add((lineId, stats));

    public bool IsGatewayOnline(int lineId) => GatewayOnline;
}

internal sealed class FakeIngestion : IMeasurementIngestion
{
    public List<(NodeEntry Node, IReadOnlyList<DecodedMeasurement> Measurements, DateTimeOffset MeasuredAt)> Calls { get; } = [];

    public Task HandleItemsAsync(NodeEntry node, IReadOnlyList<DecodedMeasurement> measurements, DateTimeOffset measuredAt)
    {
        Calls.Add((node, measurements, measuredAt));
        return Task.CompletedTask;
    }
}

internal sealed class FakeCommandStates : ICommandStateSink
{
    public List<(int Line, UsmsCommandStateMessage State)> Received { get; } = [];

    public void OnCommandState(int gateway, UsmsCommandStateMessage state) => Received.Add((gateway, state));
}

internal sealed class FakeAlertSink : IAlertSink
{
    public List<AlertEvent> Events { get; } = [];

    public void Post(AlertEvent e) => Events.Add(e);
}

internal sealed class FakeRawPackets : IRawPacketSink
{
    public List<RawPacket> Packets { get; } = [];

    public void Enqueue(RawPacket packet) => Packets.Add(packet);
}

internal sealed class FakeRegistry : IRegistrySink
{
    public List<(int Line, UsmsJoinMessage Join, DateTimeOffset At)> Joins { get; } = [];
    public List<(int Line, long Revision)> Reported { get; } = [];

    public void OnJoin(int gateway, UsmsJoinMessage join, DateTimeOffset receivedAt) => Joins.Add((gateway, join, receivedAt));

    public void OnReportedRevision(int gateway, long revision, DateTimeOffset receivedAt) => Reported.Add((gateway, revision));
}

internal sealed class FakeLegacy : ILegacyMessageHandler
{
    public List<string> Topics { get; } = [];

    public Task HandleAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        Topics.Add(topic);
        return Task.CompletedTask;
    }
}

/// <summary>Bộ dựng GatewayIngress với toàn bộ phụ thuộc giả: tuyến 1 đang hoạt động, Node 3 và 7 đã duyệt.</summary>
internal sealed class IngressRig
{
    public const string Station = "ST-01";
    public static readonly DateTimeOffset T0 = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Time { get; } = new(T0);
    public TopologyCache Topology { get; } = new();
    public FakeHealth Health { get; } = new();
    public FakeIngestion Ingestion { get; } = new();
    public FakeCommandStates Commands { get; } = new();
    public FakeAlertSink Alerts { get; } = new();
    public FakeRawPackets RawPackets { get; } = new();
    public FakeRegistry Registry { get; } = new();
    public FakeLegacy Legacy { get; } = new();
    public IngressCounters Counters { get; } = new();
    public CapturingLogger<GatewayIngress> Logger { get; } = new();
    public GatewayIngress Ingress { get; }

    public IngressRig()
    {
        Topology.UpsertLine(new LineEntry(1, "Tuyến 1", "hw-1"));
        Topology.UpsertNode(new NodeEntry(1, 3, "L1-N3", 100));
        Topology.UpsertNode(new NodeEntry(1, 7, "L1-N7", 101));
        Ingress = new GatewayIngress(
            Topology, Health, Ingestion, Commands, Alerts, RawPackets, Registry, Legacy, Counters, new DuplicateFilter(),
            Options.Create(new StationOptions { Id = Station }), Time, Logger);
    }

    public Task SendAsync(string topic, string json) =>
        Ingress.HandleAsync(topic, System.Text.Encoding.UTF8.GetBytes(json), CancellationToken.None);

    public static string Topic(string suffix, int gw = 1) => $"usms/{Station}/gw/{gw}/{suffix}";

    /// <summary>Phong bì hợp lệ v1.0; <paramref name="body"/> là phần còn lại của JSON (không có dấu ngoặc ngoài).</summary>
    public static string Envelope(string body, long boot = 1, long seq = 1, int gw = 1, string v = "1.0", long ts = 1) =>
        $$"""{"v":"{{v}}","gw":{{gw}},"boot":{{boot}},"seq":{{seq}},"ts":{{ts}},{{body}}}""";
}
