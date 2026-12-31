using System.Net;
using LineGateway.Gi;
using LineGateway.LineComms;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class GsanSessionTests
{
    private const uint Phys = 0x12345678;
    private readonly FakeGiSink _sink = new();
    private readonly NodeSessionTable _table = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 22, 8, 0, 0, TimeSpan.Zero));

    private (GsanSession Session, FakeLink Link) NewSession(string ip = "10.1.1.7")
    {
        var link = new FakeLink(ip);
        return (new GsanSession(link, _sink, _table, _time, NullLogger<GsanSession>.Instance), link);
    }

    private static WireFrame Node(NodeCommand cmd, byte node, byte[] payload) => new((byte)cmd, node, payload);

    private async Task<(GsanSession, FakeLink)> JoinAsync(byte nodeId = 7, uint phys = Phys, string ip = "10.1.1.7")
    {
        var (s, link) = NewSession(ip);
        await s.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(phys)), default);
        await s.OnChallengeAsync(0xCAFEBABE, default);
        await s.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeResponse(0x160B6BBA)), default);
        await s.OnAssignAsync(nodeId, default);
        await s.OnNodeFrameAsync(Node(NodeCommand.WriteConfig, nodeId, GsanJoin.AssignmentOk), default);
        return (s, link);
    }

    private GiControlDown Command(NodeCommand op, byte[] args, TimeSpan? ttl = null, ushort node = 7) =>
        new(Guid.NewGuid(), node, "nh", op is NodeCommand.WriteConfig, (byte)op, args, _time.GetUtcNow() + (ttl ?? TimeSpan.FromSeconds(30)), null);

    [Fact]
    public async Task Join_is_translated_between_gsan_and_gi_records()
    {
        var (s, link) = await JoinAsync();

        Assert.Equal(SessionState.Bound, s.State);
        Assert.Equal(7, s.NodeId);
        Assert.Equal(
        [
            (NodeCommand.JoinRequest, (byte)0, GsanJoin.EncodeChallenge(0xCAFEBABE)),
            (NodeCommand.WriteConfig, (byte)7, GsanJoin.EncodeAssignment(7))
        ], link.Sent.Select(x => (x.Command, x.Node, x.Payload)), new SentComparer());

        var ups = _sink.Snapshot();
        Assert.Equal(4, ups.Count);
        var request = Assert.IsType<GiJoinRequestUp>(ups[0]);
        Assert.Equal(("12345678", "10.1.1.7", 1), (request.PiUid, request.IpAddress, request.HelloCount));
        Assert.Equal(0x160B6BBAu, Assert.IsType<GiAuthResponseUp>(ups[1]).Mac);
        var assigned = Assert.IsType<GiAssignmentResultUp>(ups[2]);
        Assert.Equal(("12345678", (ushort)7, true), (assigned.PiUid, assigned.Node, assigned.Accepted));
        var link7 = Assert.IsType<GiLinkFactUp>(ups[3]);
        Assert.Equal(((ushort)7, LinkState.Up, "10.1.1.7"), (link7.Node, link7.Lan, link7.IpAddress));
        Assert.True(_table.TryGetByNode(7, out _));
        Assert.True(_table.TryGetByAddress(IPAddress.Parse("10.1.1.7"), out _));
    }

    [Fact]
    public async Task Repeated_hellos_are_counted_until_the_device_binds()
    {
        var (first, _) = NewSession("10.1.1.8");
        await first.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(Phys)), default);
        _time.Advance(TimeSpan.FromSeconds(20));
        var (second, _) = NewSession("10.1.1.8");

        await second.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(Phys)), default);

        var hello = _sink.Of<GiJoinRequestUp>()[^1];
        Assert.Equal(2, hello.HelloCount);
        Assert.Equal(_time.GetUtcNow() - TimeSpan.FromSeconds(20), hello.FirstHello);
    }

    [Fact]
    public async Task Sensor_data_becomes_one_record_without_an_inserted_timestamp()
    {
        var (s, _) = await JoinAsync();
        var payload = SensorTlvCodec.Encode([new SensorTlvEntry(0x04, 1, [0]), new SensorTlvEntry(0x02, 1, [1, 2, 3, 4])]);

        await s.OnNodeFrameAsync(Node(NodeCommand.SensorData, 7, payload), default);

        var record = Assert.IsType<GiRecordUp>(_sink.Snapshot()[^1]);
        Assert.Equal(((ushort)7, "nh", RecordKind.Measurement), (record.Node, record.Block, record.Kind));
        Assert.Equal([(4, 1), (2, 1)], record.Values.Select(v => ((int)v.TypeCode, (int)v.Ordinal)));
        Assert.Equal([1, 2, 3, 4], record.Values[1].Value.ToArray());
        Assert.Null(record.SourceTime);
        Assert.False(record.IsBackfill);
        Assert.Equal(_time.GetUtcNow(), record.ReceivedAt);
    }

    [Fact]
    public async Task Source_timestamp_is_kept_and_old_samples_are_marked_as_backfill()
    {
        var (s, _) = await JoinAsync();
        var recent = _time.GetUtcNow().AddSeconds(-5);
        var old = _time.GetUtcNow().AddMinutes(-5);

        await s.OnNodeFrameAsync(Node(NodeCommand.SensorData, 7,
            SensorTlvCodec.Encode([MetaTlv.Timestamp(recent), new SensorTlvEntry(0x04, 1, [0])])), default);
        await s.OnNodeFrameAsync(Node(NodeCommand.SensorData, 7,
            SensorTlvCodec.Encode([MetaTlv.Timestamp(old), new SensorTlvEntry(0x04, 1, [0])])), default);

        var records = _sink.Of<GiRecordUp>();
        Assert.Equal((recent.ToUnixTimeMilliseconds(), false), (records[0].SourceTime!.Value.ToUnixTimeMilliseconds(), records[0].IsBackfill));
        Assert.True(records[1].IsBackfill);
        Assert.All(records, r => Assert.DoesNotContain(r.Values, v => v.TypeCode == MetaTlv.TypeByte));
    }

    [Fact]
    public async Task Heartbeat_becomes_a_pi_block_state_record()
    {
        var (s, _) = await JoinAsync();
        var heartbeat = new GsanHeartbeat(2, 0, GsanSensorFlags.Radar | GsanSensorFlags.Camera, 50f).ToBytes();

        await s.OnNodeFrameAsync(Node(NodeCommand.KeepAlive, 7, heartbeat), default);

        var record = Assert.IsType<GiRecordUp>(_sink.Snapshot()[^1]);
        Assert.Equal(("pi", RecordKind.BlockState), (record.Block, record.Kind));
        Assert.Equal(heartbeat, Assert.Single(record.Values).Value.ToArray());
    }

    [Fact]
    public async Task Frames_with_another_node_id_and_data_before_join_are_dropped()
    {
        var (fresh, _) = NewSession("10.1.1.9");
        await fresh.OnNodeFrameAsync(Node(NodeCommand.SensorData, 7, [4, 1, 1, 0, 0]), default);
        var (s, _) = await JoinAsync();
        var before = _sink.Snapshot().Count;

        await s.OnNodeFrameAsync(Node(NodeCommand.SensorData, 8, [4, 1, 1, 0, 0]), default);

        Assert.Equal(before, _sink.Snapshot().Count);
        Assert.Equal(SessionState.AwaitingRequest, fresh.State);
    }

    [Fact]
    public async Task Reconnecting_device_replaces_its_old_session()
    {
        var (old, oldLink) = await JoinAsync();
        var (fresh, _) = NewSession();

        await fresh.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(Phys)), default);

        Assert.True(oldLink.Closed);
        Assert.Equal(SessionState.Closed, old.State);
        Assert.False(_table.TryGetByNode(7, out _));
        Assert.True(_table.TryGetPending(Phys, out var pending));
        Assert.Same(fresh, pending);
    }

    [Fact]
    public async Task Closing_a_bound_session_reports_the_lan_link_down()
    {
        var (s, _) = await JoinAsync();

        s.Close();

        var down = Assert.IsType<GiLinkFactUp>(_sink.Snapshot()[^1]);
        Assert.Equal(((ushort)7, LinkState.Down), (down.Node, down.Lan));
    }

    [Fact]
    public async Task Refused_assignment_is_reported_and_closes_the_session()
    {
        var (s, link) = NewSession();
        await s.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(Phys)), default);
        await s.OnChallengeAsync(1, default);
        await s.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeResponse(2)), default);
        await s.OnAssignAsync(7, default);

        await s.OnNodeFrameAsync(Node(NodeCommand.WriteConfig, 7, "NO"u8.ToArray()), default);

        Assert.False(_sink.Of<GiAssignmentResultUp>().Single().Accepted);
        Assert.Empty(_sink.Of<GiLinkFactUp>());
        Assert.True(link.Closed);
    }

    [Theory]
    [InlineData(NodeCommand.Control)]
    [InlineData(NodeCommand.Reset)]
    [InlineData(NodeCommand.WriteConfig)]
    public async Task Command_is_sent_once_to_the_bound_node_and_its_ack_completes_it(NodeCommand op)
    {
        var (s, link) = await JoinAsync();
        var before = link.Sent.Count;
        byte[] args = [0x80, 1, 1, 0, 1];
        var command = Command(op, args);

        Assert.True(s.TryEnqueue(command));
        await TestSessions.WaitUntilAsync(() => link.Sent.Count == before + 1);
        await s.OnNodeFrameAsync(Node(op, 7, CommandAck.Encode(CommandResultCode.Ok)), default);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 2);

        Assert.Equal((op, (byte)7), (link.Sent[^1].Command, link.Sent[^1].Node));
        Assert.Equal(args, link.Sent[^1].Payload);
        var results = _sink.Results(command.CommandId);
        Assert.Equal([GiCommandState.Sent, GiCommandState.Done], results.Select(r => r.State));
        Assert.All(results, r => Assert.Equal(1, r.Attempts));
        Assert.Equal(before + 1, link.Sent.Count);
    }

    [Fact]
    public async Task Read_config_reply_is_returned_as_the_command_result()
    {
        var (s, _) = await JoinAsync();
        var command = Command(NodeCommand.ReadConfig, []);
        var config = SensorTlvCodec.Encode([new SensorTlvEntry(0x10, 0, [0xE8, 0x03, 0, 0])]);

        s.TryEnqueue(command);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 1);
        await s.OnNodeFrameAsync(Node(NodeCommand.ReadConfig, 7, config), default);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 2);

        var done = _sink.Results(command.CommandId)[^1];
        Assert.Equal(GiCommandState.Done, done.State);
        Assert.Equal(config, done.Result!.Value.ToArray());
    }

    [Fact]
    public async Task Refusal_from_the_node_fails_the_command()
    {
        var (s, _) = await JoinAsync();
        var command = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1]);

        s.TryEnqueue(command);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 1);
        await s.OnNodeFrameAsync(Node(NodeCommand.Control, 7, CommandAck.Encode(CommandResultCode.Rejected)), default);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 2);

        var failed = _sink.Results(command.CommandId)[^1];
        Assert.Equal((GiCommandState.Failed, UsmsResultCodes.ExecutionError, (string?)null), (failed.State, failed.Code, failed.Reason));
    }

    [Fact]
    public async Task Missing_reply_times_out_without_resend_and_a_late_reply_is_still_reported()
    {
        var (s, link) = await JoinAsync();
        var before = link.Sent.Count;
        var command = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1]);

        s.TryEnqueue(command);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 1);
        _time.Advance(TimeSpan.FromSeconds(5));
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 2);

        var timeout = _sink.Results(command.CommandId)[^1];
        Assert.Equal((GiCommandState.Timeout, (string?)null, 1), (timeout.State, timeout.Reason, timeout.Attempts));

        _time.Advance(TimeSpan.FromSeconds(10));
        await s.OnNodeFrameAsync(Node(NodeCommand.Control, 7, CommandAck.Encode(CommandResultCode.Ok)), default);

        var late = _sink.Results(command.CommandId)[^1];
        Assert.Equal((GiCommandState.Done, true), (late.State, late.Late));
        Assert.Equal(before + 1, link.Sent.Count);
    }

    [Fact]
    public async Task Command_past_its_deadline_is_expired_without_being_sent()
    {
        var (s, link) = await JoinAsync();
        var before = link.Sent.Count;
        var command = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1], TimeSpan.FromSeconds(-1));

        s.TryEnqueue(command);
        await TestSessions.WaitUntilAsync(() => _sink.Results(command.CommandId).Count == 1);

        var expired = _sink.Results(command.CommandId).Single();
        Assert.Equal((GiCommandState.Expired, 0), (expired.State, expired.Attempts));
        Assert.Equal(before, link.Sent.Count);
    }

    [Fact]
    public async Task Disconnect_interrupts_the_command_in_flight_and_reports_queued_ones_unreachable()
    {
        var (s, _) = await JoinAsync();
        var inFlight = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1]);
        var queued = Command(NodeCommand.Reset, []);
        s.TryEnqueue(inFlight);
        s.TryEnqueue(queued);
        await TestSessions.WaitUntilAsync(() => _sink.Results(inFlight.CommandId).Count == 1);

        s.Close();
        await TestSessions.WaitUntilAsync(() => _sink.Results(queued.CommandId).Count == 1);

        Assert.Equal(GiCommandState.Interrupted, _sink.Results(inFlight.CommandId)[^1].State);
        var unreachable = _sink.Results(queued.CommandId).Single();
        Assert.Equal((GiCommandState.Unreachable, UsmsReasons.NoPath, 0), (unreachable.State, unreachable.Reason, unreachable.Attempts));
        Assert.False(s.TryEnqueue(Command(NodeCommand.Control, [])));
    }

    [Fact]
    public async Task Command_for_a_node_without_a_session_is_unreachable()
    {
        var service = new LineCommsService(_table, _time, NullLogger<LineCommsService>.Instance);
        await JoinAsync();
        var command = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1], node: 9);

        await service.SendAsync(command, default);

        Assert.True(service.Uplink.TryRead(out var up));
        var result = Assert.IsType<GiCommandResultUp>(up);
        Assert.Equal((command.CommandId, GiCommandState.Unreachable, UsmsReasons.NoPath), (result.CommandId, result.State, result.Reason));
    }

    [Fact]
    public async Task Broadcast_reaches_every_bound_node()
    {
        var service = new LineCommsService(_table, _time, NullLogger<LineCommsService>.Instance);
        var (_, first) = await JoinAsync(21, 0xA0000021, "10.1.1.21");
        var (_, second) = await JoinAsync(22, 0xA0000022, "10.1.1.22");
        byte[] payload = [0x00, 0x02, 1, 0, 2];

        await service.SendAsync(new GiBroadcastDown((byte)NodeCommand.Control, payload), default);

        foreach (var (link, node) in new[] { (first, (byte)21), (second, (byte)22) })
        {
            Assert.Equal((NodeCommand.Control, node), (link.Sent[^1].Command, link.Sent[^1].Node));
            Assert.Equal(payload, link.Sent[^1].Payload);
        }
    }

    [Fact]
    public async Task Join_steps_from_the_station_reach_the_pending_session_by_hardware_uid()
    {
        var service = new LineCommsService(_table, _time, NullLogger<LineCommsService>.Instance);
        var (s, link) = NewSession();
        await s.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(Phys)), default);

        await service.SendAsync(new GiAuthChallengeDown(HardwareUid.FromPhysicalId(Phys), 0xCAFEBABE), default);
        await s.OnNodeFrameAsync(Node(NodeCommand.JoinRequest, 0, GsanJoin.EncodeResponse(0x160B6BBA)), default);
        await service.SendAsync(new GiAssignNodeDown(HardwareUid.FromPhysicalId(Phys), 7), default);

        Assert.Equal([NodeCommand.JoinRequest, NodeCommand.WriteConfig], link.Sent.Select(x => x.Command));
        Assert.Equal(SessionState.AwaitingAck, s.State);
    }

    [Fact]
    public async Task Same_opcode_command_waits_for_the_late_window_so_a_late_reply_is_not_taken_as_its_own()
    {
        var (s, link) = await JoinAsync();
        var first = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1]);
        var second = Command(NodeCommand.Control, [0x80, 1, 1, 0, 0]);
        s.TryEnqueue(first);
        await TestSessions.WaitUntilAsync(() => _sink.Results(first.CommandId).Count == 1);
        _time.Advance(TimeSpan.FromSeconds(5));
        await TestSessions.WaitUntilAsync(() => _sink.Results(first.CommandId).Count == 2);
        var sentBefore = link.Sent.Count;

        s.TryEnqueue(second);
        await Task.Delay(50);
        Assert.Equal(sentBefore, link.Sent.Count);   // chưa gửi: phản hồi muộn của lệnh trước còn có thể tới

        await s.OnNodeFrameAsync(Node(NodeCommand.Control, 7, CommandAck.Encode(CommandResultCode.Ok)), default);
        await TestSessions.WaitUntilAsync(() => _sink.Results(second.CommandId).Count == 1);

        Assert.True(_sink.Results(first.CommandId)[^1].Late);
        Assert.Equal(GiCommandState.Sent, _sink.Results(second.CommandId).Single().State);
        Assert.Equal(sentBefore + 1, link.Sent.Count);
    }

    [Fact]
    public async Task Same_opcode_command_is_sent_once_the_late_window_closes_without_a_reply()
    {
        var (s, link) = await JoinAsync();
        var first = Command(NodeCommand.Reset, []);
        var second = Command(NodeCommand.Reset, [], TimeSpan.FromMinutes(1));
        s.TryEnqueue(first);
        await TestSessions.WaitUntilAsync(() => _sink.Results(first.CommandId).Count == 1);
        _time.Advance(TimeSpan.FromSeconds(5));
        await TestSessions.WaitUntilAsync(() => _sink.Results(first.CommandId).Count == 2);
        var sentBefore = link.Sent.Count;

        s.TryEnqueue(second);
        await Task.Delay(50);
        _time.Advance(LineCommsTimings.Default.LateWindow);
        await TestSessions.WaitUntilAsync(() => _sink.Results(second.CommandId).Count == 1);

        Assert.Equal(sentBefore + 1, link.Sent.Count);
    }

    [Fact]
    public async Task Send_failure_reports_unreachable_and_the_node_keeps_serving_commands()
    {
        var link = new FailingOnceLink("10.1.1.7");
        var s = await TestSessions.BindAsync(_table, "10.1.1.7", 7, Phys, _sink, _time, link);
        var broken = Command(NodeCommand.Control, [0x80, 1, 1, 0, 1]);
        var next = Command(NodeCommand.Reset, []);
        link.FailNext = true;

        s.TryEnqueue(broken);
        s.TryEnqueue(next);
        await TestSessions.WaitUntilAsync(() => _sink.Results(next.CommandId).Count == 1);

        var unreachable = _sink.Results(broken.CommandId).Single();
        Assert.Equal((GiCommandState.Unreachable, UsmsReasons.NoPath, 0), (unreachable.State, unreachable.Reason, unreachable.Attempts));
        Assert.Equal(GiCommandState.Sent, _sink.Results(next.CommandId).Single().State);
    }

    [Fact]
    public async Task Command_too_big_for_one_gsan_frame_is_unreachable_too_big()
    {
        var service = new LineCommsService(_table, _time, NullLogger<LineCommsService>.Instance);
        await JoinAsync();
        var command = Command(NodeCommand.WriteConfig, new byte[FrameStreamReader.DefaultMaxPayload + 1]);

        await service.SendAsync(command, default);

        Assert.True(service.Uplink.TryRead(out var up));
        Assert.Equal(UsmsReasons.TooBig, Assert.IsType<GiCommandResultUp>(up).Reason);
    }

    [Fact]
    public void Full_uplink_drops_data_records_but_never_command_results_or_link_facts()
    {
        var service = new LineCommsService(_table, _time, NullLogger<LineCommsService>.Instance, capacity: 2);
        GiRecordUp Data() => new(7, "nh", RecordKind.Measurement, [new GiValue(4, 1, new byte[] { 0 })], LinkChannel.Lan,
            RecordPriority.Normal, null, false, _time.GetUtcNow());

        service.Emit(Data());
        service.Emit(Data());
        service.Emit(Data());
        service.Emit(new GiCommandResultUp(Guid.NewGuid(), GiCommandState.Done, 1, 0, null, null, LinkChannel.Lan, false, _time.GetUtcNow()));
        service.Emit(new GiLinkFactUp(7, LinkState.Down, LinkState.Unknown, null, null, null, null, null, _time.GetUtcNow()));

        Assert.Equal(1, service.DroppedUplink);
        var read = new List<GiUp>();
        while (service.Uplink.TryRead(out var up)) read.Add(up);
        Assert.Equal([typeof(GiRecordUp), typeof(GiRecordUp), typeof(GiCommandResultUp), typeof(GiLinkFactUp)], read.Select(u => u.GetType()));

        service.Emit(Data());   // đã đọc ra: còn chỗ cho dữ liệu mới
        Assert.Equal(1, service.DroppedUplink);
    }

    private sealed class FailingOnceLink(string ip) : INodeLink
    {
        private readonly FakeLink _inner = new(ip);

        public bool FailNext { get; set; }

        public System.Net.IPAddress RemoteAddress => _inner.RemoteAddress;

        public Task SendAsync(NodeCommand command, byte nodeId, byte[] payload, CancellationToken ct)
        {
            if (FailNext && command != NodeCommand.JoinRequest && command != NodeCommand.WriteConfig)
            {
                FailNext = false;
                throw new IOException("broken pipe");
            }

            return _inner.SendAsync(command, nodeId, payload, ct);
        }

        public void Close() => _inner.Close();
    }

    private sealed class SentComparer : IEqualityComparer<(NodeCommand, byte, byte[])>
    {
        public bool Equals((NodeCommand, byte, byte[]) a, (NodeCommand, byte, byte[]) b) =>
            a.Item1 == b.Item1 && a.Item2 == b.Item2 && a.Item3.SequenceEqual(b.Item3);

        public int GetHashCode((NodeCommand, byte, byte[]) x) => HashCode.Combine(x.Item1, x.Item2);
    }
}
