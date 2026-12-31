using System.Text.Json;
using BackendV2.Gateway;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway.Provisioning;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.EntityFrameworkCore;
using WireProtocol.Usms;

namespace BackendV2.Tests.Provisioning;

/// <summary>B9 phía Station: join, duyệt, đăng registry, theo dõi mức áp. Chạy trên CSDL thật, broker giả.</summary>
public sealed class RegistryFlowTests : IAsyncLifetime
{
    private GatewayTestHost _host = null!;
    private RegistryPublisher _registry = null!;

    private NodeLifecycleService Lifecycle => _host.Get<NodeLifecycleService>();

    public async Task InitializeAsync()
    {
        _host = await GatewayTestHost.CreateAsync();
        _registry = await _host.StartAsync<RegistryPublisher>();
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    private Task<NodeRegistration?> FindAsync(string piUid) =>
        _host.DbAsync(db => db.NodeRegistrations.AsNoTracking().FirstOrDefaultAsync(r => r.PiUid == piUid));

    private Task<LineRegistry?> LineAsync() => _host.DbAsync(db => db.LineRegistries.AsNoTracking().FirstOrDefaultAsync());

    private async Task<NodeRegistration> JoinAsync(string piUid, string? nhUid = "NH-1")
    {
        var at = _host.Time.GetUtcNow().AddMilliseconds(1); // Mỗi yêu cầu một mốc riêng (Sqlite chỉ giữ tới 0,1 ms).
        _host.Time.SetUtcNow(at);
        _registry.OnJoin(1, new UsmsJoinMessage { PiUid = piUid, NhUid = nhUid, Reason = NodeRegistry.ReasonNewDevice }, at);
        await Eventually.TrueAsync(async () => (await FindAsync(piUid))?.LastRequestAt == at, $"the request of {piUid} is stored");
        return (await FindAsync(piUid))!;
    }

    private UsmsRegistryMessage LastPublished() =>
        JsonSerializer.Deserialize<UsmsRegistryMessage>(_host.Publisher.Messages[^1].Payload, UsmsJson.Options)!;

    private Task PublishedAsync(int count) => Eventually.TrueAsync(() =>
    {
        _host.Time.Advance(RegistryPublisher.CoalesceWindow);
        return _host.Publisher.Messages.Count >= count;
    }, $"{count} registry message(s) are published");

    private Task SentAsync(long rev) => Eventually.TrueAsync(async () => (await LineAsync())?.SentRev == rev, $"rev {rev} is recorded as sent");

    private async Task<NodeRegistration> JoinAndApproveAsync(string piUid)
    {
        var request = await JoinAsync(piUid);
        return await Lifecycle.ApproveAsync(request.Id, null, null, "admin", CancellationToken.None);
    }

    [Fact]
    public async Task Approved_device_becomes_a_node_and_goes_from_saved_to_sent_to_applied()
    {
        var request = await JoinAsync("PI-1");
        Assert.True(request.IsAwaitingDecision);
        Assert.Empty(_host.Publisher.Messages); // Chưa ai quyết thì không đăng gì.

        var approved = await Lifecycle.ApproveAsync(request.Id, null, null, "admin", CancellationToken.None);
        Assert.Equal(DecisionLevel.Saved, NodeRegistry.LevelOf(approved, await LineAsync()));
        Assert.True(_host.Get<TopologyCache>().TryGetNode(1, 1, out var node));
        Assert.Equal("L1-N1", node.NodeId);

        await PublishedAsync(1);
        await SentAsync(1);
        var message = Assert.Single(_host.Publisher.Messages);
        Assert.Equal(("usms/ST-01/gw/1/registry", true, MqttQos.AtLeastOnce), (message.Topic, message.Retain, message.Qos));
        var item = Assert.Single(LastPublished().Items);
        Assert.Equal(("PI-1", "NH-1", (ushort)1, UsmsRegistryStates.Approved), (item.PiUid, item.NhUid, item.Node, item.State));
        Assert.Equal(DecisionLevel.Sent, NodeRegistry.LevelOf((await FindAsync("PI-1"))!, await LineAsync()));

        _registry.OnReportedRevision(1, 1, _host.Time.GetUtcNow());
        await Eventually.TrueAsync(async () => (await LineAsync())!.ReportedRev == 1, "the reported rev is stored");
        Assert.Equal(DecisionLevel.Applied, NodeRegistry.LevelOf((await FindAsync("PI-1"))!, await LineAsync()));
    }

    [Fact]
    public async Task Decisions_made_together_share_one_revision_and_each_later_change_gets_a_higher_one()
    {
        await JoinAndApproveAsync("PI-1");
        await JoinAndApproveAsync("PI-2");
        await PublishedAsync(1);
        await SentAsync(1);
        Assert.Equal(2, LastPublished().Items.Count);

        await JoinAndApproveAsync("PI-3");
        await PublishedAsync(2);

        Assert.Equal([1L, 2L], _host.Publisher.Messages
            .Select(m => JsonSerializer.Deserialize<UsmsRegistryMessage>(m.Payload, UsmsJson.Options)!.Revision));
    }

    [Fact]
    public async Task Revoking_publishes_at_once_and_the_number_is_never_reused()
    {
        var first = await JoinAndApproveAsync("PI-1");
        await PublishedAsync(1);

        await Lifecycle.RevokeAsync(first.Id, "admin", CancellationToken.None);

        // Không tua đồng hồ: thu hồi không chờ gộp.
        await Eventually.TrueAsync(() => _host.Publisher.Messages.Count == 2, "the revocation is published");
        Assert.Equal(UsmsRegistryStates.Revoked, Assert.Single(LastPublished().Items).State);
        Assert.False(_host.Get<TopologyCache>().TryGetNode(1, 1, out _));
        Assert.Equal("L1-N2", (await JoinAndApproveAsync("PI-2")).NodeId);

        var again = await JoinAsync("PI-1");
        Assert.Equal((true, RegistrationDecision.Revoked), (again.IsAwaitingDecision, again.Decision));
    }

    [Fact]
    public async Task Rejected_device_is_listed_as_rejected_and_does_not_ask_again()
    {
        var request = await JoinAsync("PI-1");
        await Lifecycle.RejectAsync(request.Id, "admin", CancellationToken.None);
        await PublishedAsync(1);

        Assert.Equal(UsmsRegistryStates.Rejected, Assert.Single(LastPublished().Items).State);
        Assert.False((await JoinAsync("PI-1")).IsAwaitingDecision);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Lifecycle.RejectAsync(request.Id, "admin", CancellationToken.None));
    }

    [Fact]
    public async Task Replacement_device_takes_over_the_node_number_and_the_old_one_is_revoked()
    {
        await JoinAndApproveAsync("PI-OLD");
        var replacement = await JoinAsync("PI-NEW");

        var approved = await Lifecycle.ApproveAsync(replacement.Id, 1, null, "admin", CancellationToken.None);

        Assert.Equal("L1-N1", approved.NodeId);
        Assert.Equal(RegistrationDecision.Revoked, (await FindAsync("PI-OLD"))!.Decision);
        Assert.Equal("PI-NEW", await _host.DbAsync(db => db.Nodes.Select(n => n.HardwareId).SingleAsync()));
    }

    [Fact]
    public async Task New_embedded_board_needs_approval_but_keeps_the_node()
    {
        await JoinAndApproveAsync("PI-1");
        var changed = await JoinAsync("PI-1", "NH-2");
        Assert.Equal((true, "NH-1"), (changed.IsAwaitingDecision, changed.NhUid));
        await Assert.ThrowsAsync<InvalidOperationException>( // Người duyệt đã xem một mạch khác với yêu cầu mới nhất.
            () => Lifecycle.ApproveAsync(changed.Id, null, "NH-1", "admin", CancellationToken.None));

        var approved = await Lifecycle.ApproveAsync(changed.Id, null, "NH-2", "admin", CancellationToken.None);

        Assert.Equal(("L1-N1", "NH-2"), (approved.NodeId, approved.NhUid));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Lifecycle.ApproveAsync(changed.Id, null, "NH-2", "admin", CancellationToken.None));
    }

    [Fact]
    public async Task Rejected_board_swap_is_not_asked_again_but_another_board_is()
    {
        await JoinAndApproveAsync("PI-1");
        var swap = await JoinAsync("PI-1", "NH-2");
        await Lifecycle.RejectAsync(swap.Id, "admin", CancellationToken.None);

        var again = await JoinAsync("PI-1", "NH-2");
        Assert.Equal((false, RegistrationDecision.Approved, "NH-1"), (again.IsAwaitingDecision, again.Decision, again.NhUid));
        Assert.True((await JoinAsync("PI-1", "NH-3")).IsAwaitingDecision);
    }

    [Fact]
    public async Task Rejected_revoked_device_is_not_asked_again()
    {
        var device = await JoinAndApproveAsync("PI-1");
        await Lifecycle.RevokeAsync(device.Id, "admin", CancellationToken.None);
        await JoinAsync("PI-1");
        await Lifecycle.RejectAsync(device.Id, "admin", CancellationToken.None);

        Assert.False((await JoinAsync("PI-1")).IsAwaitingDecision);
    }

    [Fact]
    public async Task Approved_device_cannot_take_over_another_node_and_leave_its_own_behind()
    {
        await JoinAndApproveAsync("PI-1");
        await JoinAndApproveAsync("PI-2");
        var swap = await JoinAsync("PI-1", "NH-2");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Lifecycle.ApproveAsync(swap.Id, 2, null, "admin", CancellationToken.None));

        Assert.Equal("L1-N1", (await Lifecycle.ApproveAsync(swap.Id, 1, null, "admin", CancellationToken.None)).NodeId);
    }

    [Fact]
    public async Task Broker_outage_delays_the_list_and_it_is_sent_with_the_same_revision()
    {
        _host.Publisher.Connected = false;
        await JoinAndApproveAsync("PI-1");
        await Eventually.TrueAsync(async () =>
        {
            _host.Time.Advance(TimeSpan.FromSeconds(1));
            return (await LineAsync())?.Rev == 1;
        }, "publishing was attempted");
        Assert.Equal(0, (await LineAsync())!.SentRev);

        _host.Publisher.Connected = true;
        await _registry.OnBrokerConnectedAsync(CancellationToken.None);

        await Eventually.TrueAsync(() => _host.Publisher.Messages.Count > 0, "the list is published after reconnecting");
        Assert.Equal(1, LastPublished().Revision);
    }

    [Fact]
    public async Task Restored_database_stops_publishing_until_an_administrator_confirms()
    {
        _registry.OnReportedRevision(1, 40, _host.Time.GetUtcNow());
        await Eventually.TrueAsync(async () => (await LineAsync())?.NeedsReconcile == true, "the mismatch is detected");
        await JoinAndApproveAsync("PI-1");
        _host.Time.Advance(TimeSpan.FromMinutes(1));
        await JoinAsync("PI-2"); // Đi cùng một luồng nên khi xong thì lượt đăng ở trên đã được xét.
        Assert.Empty(_host.Publisher.Messages);

        await Lifecycle.ConfirmRegistryAsync(1, CancellationToken.None);

        await Eventually.TrueAsync(() => _host.Publisher.Messages.Count > 0, "the confirmed list is published");
        Assert.Equal(41, LastPublished().Revision);
        Assert.Single(LastPublished().Items);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Lifecycle.ConfirmRegistryAsync(1, CancellationToken.None));
    }

    [Fact]
    public async Task Impossible_reported_revision_is_ignored()
    {
        _registry.OnReportedRevision(1, long.MaxValue, _host.Time.GetUtcNow());
        await JoinAndApproveAsync("PI-1");
        await PublishedAsync(1);

        Assert.Equal(1, LastPublished().Revision);
    }

    [Fact]
    public async Task Flood_of_fake_devices_only_blocks_new_ones_until_the_fakes_go_quiet()
    {
        await _host.DbAsync(db =>
        {
            db.NodeRegistrations.AddRange(Enumerable.Range(0, RegistryPublisher.MaxUndecidedPerLine)
                .Select(i => new NodeRegistration { LineId = 1, PiUid = $"FAKE-{i}", LastRequestAt = GatewayTestHost.T0 }));
            return db.SaveChangesAsync();
        });
        _registry.OnJoin(1, new UsmsJoinMessage { PiUid = "PI-1" }, _host.Time.GetUtcNow());
        _host.Time.Advance(RegistryPublisher.UndecidedExpiry + TimeSpan.FromMinutes(1));

        await JoinAsync("PI-2");

        Assert.Equal("PI-2", await _host.DbAsync(db => db.NodeRegistrations.Select(r => r.PiUid).SingleAsync()));
    }

    [Fact]
    public async Task Request_with_an_unsafe_hardware_id_is_ignored()
    {
        _registry.OnJoin(1, new UsmsJoinMessage { PiUid = "<x>" }, _host.Time.GetUtcNow());
        await JoinAsync("PI-1");

        Assert.Equal(1, await _host.DbAsync(db => db.NodeRegistrations.CountAsync()));
    }

    [Fact]
    public async Task Deleting_a_node_keeps_the_record_and_revokes_its_device()
    {
        await JoinAndApproveAsync("PI-1");

        Assert.True(await Lifecycle.DeleteNodeAsync("L1-N1", "admin", CancellationToken.None));
        Assert.False(await Lifecycle.DeleteNodeAsync("L1-N1", "admin", CancellationToken.None));

        Assert.Equal(0, await _host.DbAsync(db => db.Nodes.CountAsync()));
        var kept = await _host.DbAsync(db => db.Nodes.IgnoreQueryFilters().SingleAsync());
        Assert.Equal(("L1-N1", "admin"), (kept.Id, kept.DeletedBy));
        Assert.NotNull(kept.DeletedAt);
        Assert.Equal(RegistrationDecision.Revoked, (await FindAsync("PI-1"))!.Decision);
    }
}
