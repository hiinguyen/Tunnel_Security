using LineGateway.Gi;
using LineGateway.MqttPart;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class LegacyBridgeTests
{
    private const uint Phys = 0x0A0B0C0D;
    private const string Uid = "0A0B0C0D";

    private readonly FakeTimeProvider _time = new(TestClock.Start);
    private readonly FakeMqttOut _mqtt = new();
    private readonly FakeLineIdentity _identity = new();
    private readonly FakeGatewayInterface _gi = new();
    private readonly DropCounters _drops = new();

    private LegacyBridge Create(ContractMode mode = ContractMode.Legacy) =>
        new(_mqtt, _identity, _gi, mode, _drops, _time, NullLogger<LegacyBridge>.Instance);

    private static string Up(byte node, UplinkKind kind) => GatewayTopics.NodeUplink(TestIds.Line, node, kind);

    private static string Down(byte node) => GatewayTopics.NodeDownlink(TestIds.Line, node);

    private static WireFrame Decode(MqttOut message)
    {
        Assert.True(WireFrameCodec.TryDecode(message.Payload, out var frame, out var error), error);
        return frame!;
    }

    private static byte[] Frame(NodeCommand command, byte node, byte[] payload) => WireFrameCodec.Encode((byte)command, node, payload);

    private static byte[] ControlOn() => SensorTlvCodec.Encode([ControlPayload.Actuator(ActuatorTypeByte.Speaker, 1, on: true)]);

    private Task Downlink(LegacyBridge bridge, byte node, NodeCommand command, byte[] payload, string? topic = null) =>
        bridge.OnDownlinkAsync(topic ?? Down(node), Frame(command, node, payload), default);

    // ---- Chiều lên: GI -> khung LAN ----

    [Theory]
    [InlineData(ContractMode.Legacy)]
    [InlineData(ContractMode.Dual)]
    public async Task Measurement_becomes_an_A7_frame_on_up_data_with_a_timestamp_tlv_then_the_original_values(ContractMode mode)
    {
        var bridge = Create(mode);
        var sourceTime = TestClock.Start.AddMilliseconds(-40);
        var record = Rec.Measurement(7, TestClock.Start, RecordPriority.Normal, sourceTime, Rec.Light(352.5f), Rec.TempHum(28.5f, 71f, ordinal: 2));

        await bridge.HandleAsync(record, default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(Up(7, UplinkKind.Data), sent.Topic);
        Assert.False(sent.AtLeastOnce);   // lan doc 4.1: dữ liệu A7 QoS 0
        Assert.False(sent.Retain);
        var frame = Decode(sent);
        Assert.Equal(((byte)NodeCommand.SensorData, (byte)7), (frame.Command, frame.NodeId));
        var entries = SensorTlvCodec.Parse(frame.Payload);
        Assert.Equal(3, entries.Count);
        Assert.True(MetaTlv.TryGetTimestamp(entries, out var at));
        Assert.Equal(sourceTime, at);
        Assert.Equal(((byte)SensorTypeByte.Light, (byte)1), (entries[1].TypeByte, entries[1].Seq));
        Assert.Equal(352.5f, LightSensorValue.FromBytes(entries[1].Value).Lux);
        Assert.Equal(((byte)SensorTypeByte.TemperatureHumidity, (byte)2), (entries[2].TypeByte, entries[2].Seq));
        Assert.Equal(new TemperatureHumidityValue(28.5f, 71f), TemperatureHumidityValue.FromBytes(entries[2].Value));
    }

    [Fact]
    public async Task Measurement_without_a_source_time_gets_the_receive_time_so_old_stations_do_not_misdate_it()
    {
        var bridge = Create();
        var received = TestClock.Start.AddSeconds(3);

        await bridge.HandleAsync(Rec.Measurement(7, received, Rec.Light(1)), default);

        var entries = SensorTlvCodec.Parse(Decode(Assert.Single(_mqtt.Sent)).Payload);
        Assert.True(MetaTlv.TryGetTimestamp(entries, out var at));
        Assert.Equal(received, at);
    }

    [Fact]
    public async Task Unknown_tlv_values_are_passed_on_unchanged_in_the_legacy_frame()
    {
        var bridge = Create();

        await bridge.HandleAsync(Rec.Measurement(7, TestClock.Start, Rec.Unknown(0x7E, [1, 2, 3])), default);

        var entry = SensorTlvCodec.Parse(Decode(Assert.Single(_mqtt.Sent)).Payload)[1];
        Assert.Equal(0x7E, entry.TypeByte);
        Assert.Equal(new byte[] { 1, 2, 3 }, entry.Value);
    }

    [Fact]
    public async Task Heartbeat_becomes_a_retained_A4_keepalive_on_up_status()
    {
        var bridge = Create();
        var heartbeat = new GsanHeartbeat((byte)NodePowerState.On, 0, GsanSensorFlags.Radar | GsanSensorFlags.Camera, 50f);

        await bridge.HandleAsync(Rec.Heartbeat(7, TestClock.Start, heartbeat), default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(Up(7, UplinkKind.Status), sent.Topic);
        Assert.True(sent.Retain);
        Assert.True(sent.AtLeastOnce);
        var frame = Decode(sent);
        Assert.Equal(((byte)NodeCommand.KeepAlive, (byte)7), (frame.Command, frame.NodeId));
        Assert.True(KeepAliveStatus.TryParse(frame.Payload, out var status));
        Assert.Equal((NodePowerState.On, NodeErrorFlags.None, null), (status!.State, status.Errors, status.KnownBatteryPercent));
    }

    [Fact]
    public async Task Malformed_heartbeat_and_non_measurement_records_publish_nothing()
    {
        var bridge = Create();
        var badHeartbeat = new GiRecordUp(7, "pi", RecordKind.BlockState, [new GiValue(0, 0, new byte[] { 1, 2 })], LinkChannel.Lan,
            RecordPriority.Normal, null, false, TestClock.Start);
        var edgeAi = new GiRecordUp(7, "ai", RecordKind.EdgeAi, [Rec.Light(1)], LinkChannel.Lan, RecordPriority.Normal, null, false, TestClock.Start);

        await bridge.HandleAsync(badHeartbeat, default);
        await bridge.HandleAsync(edgeAi, default);

        Assert.Empty(_mqtt.Sent);
    }

    // ---- Chiều xuống: khung LAN -> GI ----

    [Fact]
    public async Task Downlink_A6_for_node_7_becomes_a_control_to_node_7_and_the_gi_result_goes_back_as_up_ack()
    {
        var bridge = Create();
        var payload = ControlOn();

        await Downlink(bridge, 7, NodeCommand.Control, payload);

        var down = Assert.IsType<GiControlDown>(Assert.Single(_gi.Sent));
        Assert.Equal(((ushort)7, (byte)0xA6, false, "nh"), (down.Node, down.OpCode, down.IsConfig, down.Block));
        Assert.Equal(payload, down.Args.ToArray());
        Assert.Equal(TestClock.Start + LegacyBridge.CommandTtl, down.Until);
        Assert.True(bridge.Owns(down.CommandId));

        var reply = CommandAck.Encode(CommandResultCode.Ok);
        await bridge.HandleAsync(new GiCommandResultUp(down.CommandId, GiCommandState.Done, 1, 0, null, reply, LinkChannel.Lan, false,
            TestClock.Start), default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(Up(7, UplinkKind.Ack), sent.Topic);
        Assert.True(sent.AtLeastOnce);
        Assert.False(sent.Retain);
        var frame = Decode(sent);
        Assert.Equal(((byte)NodeCommand.Control, (byte)7), (frame.Command, frame.NodeId));
        Assert.Equal(reply, frame.Payload);
        Assert.False(bridge.Owns(down.CommandId));   // xong thì quên
    }

    [Fact]
    public async Task Config_commands_are_marked_as_config_and_their_reply_goes_to_up_config()
    {
        var bridge = Create();
        var write = new NodeConfig(SampleIntervalMs: 500).ToBytes();

        await Downlink(bridge, 7, NodeCommand.WriteConfig, write);

        var down = Assert.IsType<GiControlDown>(Assert.Single(_gi.Sent));
        Assert.True(down.IsConfig);
        await bridge.HandleAsync(new GiCommandResultUp(down.CommandId, GiCommandState.Done, 1, 0, null, CommandAck.Encode(CommandResultCode.Ok),
            LinkChannel.Lan, false, TestClock.Start), default);
        Assert.Equal(Up(7, UplinkKind.Config), Assert.Single(_mqtt.Sent).Topic);
    }

    [Theory]
    [InlineData(GiCommandState.Sent)]
    [InlineData(GiCommandState.Unreachable)]
    [InlineData(GiCommandState.Expired)]
    [InlineData(GiCommandState.Timeout)]
    public async Task States_without_a_node_reply_publish_nothing_on_the_legacy_tree(GiCommandState state)
    {
        var bridge = Create();
        await Downlink(bridge, 7, NodeCommand.Control, ControlOn());
        var down = Assert.IsType<GiControlDown>(Assert.Single(_gi.Sent));

        await bridge.HandleAsync(new GiCommandResultUp(down.CommandId, state, 0, null, null, null, null, false, TestClock.Start), default);

        Assert.Empty(_mqtt.Sent);   // hợp đồng cũ chỉ có phản hồi thật của Node; Station cũ tự báo "chưa rõ"
    }

    [Fact]
    public async Task A_late_node_reply_is_still_forwarded_and_the_command_stays_tracked()
    {
        var bridge = Create();
        await Downlink(bridge, 7, NodeCommand.Control, ControlOn());
        var down = Assert.IsType<GiControlDown>(Assert.Single(_gi.Sent));
        await bridge.HandleAsync(new GiCommandResultUp(down.CommandId, GiCommandState.Timeout, 1, null, null, null, null, false, TestClock.Start), default);
        Assert.True(bridge.Owns(down.CommandId));

        await bridge.HandleAsync(new GiCommandResultUp(down.CommandId, GiCommandState.Done, 1, 0, null, CommandAck.Encode(CommandResultCode.Ok),
            LinkChannel.Lan, Late: true, TestClock.Start), default);

        Assert.Equal(Up(7, UplinkKind.Ack), Assert.Single(_mqtt.Sent).Topic);
    }

    [Fact]
    public async Task Result_for_a_command_the_bridge_does_not_own_is_ignored()
    {
        var bridge = Create();

        await bridge.HandleAsync(new GiCommandResultUp(Guid.NewGuid(), GiCommandState.Done, 1, 0, null, CommandAck.Encode(CommandResultCode.Ok),
            LinkChannel.Lan, false, TestClock.Start), default);

        Assert.Empty(_mqtt.Sent);
    }

    [Fact]
    public async Task Node_255_is_a_broadcast_with_the_same_opcode_and_args_and_no_tracking()
    {
        var bridge = Create();
        var payload = ControlOn();

        await Downlink(bridge, 255, NodeCommand.Control, payload);

        var down = Assert.IsType<GiBroadcastDown>(Assert.Single(_gi.Sent));
        Assert.Equal((byte)0xA6, down.OpCode);
        Assert.Equal(payload, down.Args.ToArray());
    }

    [Fact]
    public async Task Node_zero_A1_challenge_becomes_an_auth_challenge_for_the_right_pi_uid()
    {
        var bridge = Create();

        await Downlink(bridge, 0, NodeCommand.JoinRequest, JoinProtocol.EncodeChallenge(Phys, 0xCAFEBABE));

        var down = Assert.IsType<GiAuthChallengeDown>(Assert.Single(_gi.Sent));
        Assert.Equal((Uid, 0xCAFEBABEu), (down.PiUid, down.Nonce));
    }

    [Fact]
    public async Task Node_zero_A3_becomes_a_node_assignment_for_the_right_pi_uid()
    {
        var bridge = Create();

        await Downlink(bridge, 0, NodeCommand.WriteConfig, NodeAssignment.Encode(Phys, 9));

        var down = Assert.IsType<GiAssignNodeDown>(Assert.Single(_gi.Sent));
        Assert.Equal((Uid, (ushort)9), (down.PiUid, down.Node));
    }

    [Fact]
    public async Task Frames_that_do_not_match_their_topic_or_fail_validation_are_ignored()
    {
        var bridge = Create();
        var challenge = JoinProtocol.EncodeChallenge(Phys, 1);
        var corrupt = Frame(NodeCommand.Control, 7, ControlOn());
        corrupt[^2] ^= 0xFF;   // hỏng CRC

        await bridge.OnDownlinkAsync(Down(7), Frame(NodeCommand.Control, 8, ControlOn()), default);                     // node trong khung khác chủ đề
        await bridge.OnDownlinkAsync(Down(7), corrupt, default);
        await bridge.OnDownlinkAsync(Down(7), new byte[] { 1, 2, 3 }, default);
        await bridge.OnDownlinkAsync(GatewayTopics.NodeDownlink(2, 7), Frame(NodeCommand.Control, 7, ControlOn()), default);   // tuyến khác
        await bridge.OnDownlinkAsync(Up(7, UplinkKind.Ack), Frame(NodeCommand.Control, 7, ControlOn()), default);       // không phải /down
        await bridge.OnDownlinkAsync("garbage", Frame(NodeCommand.Control, 7, ControlOn()), default);
        await Downlink(bridge, 7, NodeCommand.SensorData, ControlOn());                                                 // A7 không phải lệnh tới Node
        await Downlink(bridge, 0, NodeCommand.JoinRequest, challenge[..5]);                                             // thách đố sai độ dài

        Assert.Empty(_gi.Sent);
    }

    [Fact]
    public async Task Node_254_is_still_a_valid_command_target()
    {
        var bridge = Create();

        await Downlink(bridge, 254, NodeCommand.Control, ControlOn());   
        Assert.IsType<GiControlDown>(Assert.Single(_gi.Sent));
    }

    // ---- Mất broker ----

    [Fact]
    public async Task Disconnected_broker_drops_and_counts_the_legacy_frame_without_throwing()
    {
        _mqtt.IsConnected = false;
        var bridge = Create();

        await bridge.HandleAsync(Rec.Measurement(7, TestClock.Start, Rec.Light(1)), default);

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(1, _drops.Get(DropCounters.NoBroker));
    }

    // ---- Chế độ V1: dữ liệu Node ngừng, gia nhập còn ----

    [Fact]
    public async Task In_V1_mode_node_data_and_state_are_not_published_on_the_legacy_tree()
    {
        var bridge = Create(ContractMode.V1);
        Assert.False(bridge.CarriesNodeTraffic);

        await bridge.HandleAsync(Rec.Measurement(7, TestClock.Start, Rec.Light(1)), default);
        await bridge.HandleAsync(Rec.Heartbeat(7, TestClock.Start, new GsanHeartbeat(2, 0, GsanSensorFlags.Radar, 40f)), default);

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(0, _drops.Get(DropCounters.NoBroker));
    }

    [Fact]
    public async Task In_V1_mode_node_commands_and_broadcasts_on_the_legacy_tree_are_ignored()
    {
        var bridge = Create(ContractMode.V1);

        await Downlink(bridge, 7, NodeCommand.Control, ControlOn());
        await Downlink(bridge, 255, NodeCommand.Control, ControlOn());

        Assert.Empty(_gi.Sent);
    }

    [Fact]
    public async Task In_V1_mode_the_join_handshake_still_travels_on_the_legacy_tree_in_both_directions()
    {
        var bridge = Create(ContractMode.V1);
        var hello = new GiJoinRequestUp(Uid, null, JoinReason.NewDevice, null, "10.0.1.12", TestClock.Start, 1, TestClock.Start);

        await bridge.HandleAsync(hello, default);
        await bridge.HandleAsync(new GiAuthResponseUp(Uid, 0x160B6BBA, TestClock.Start), default);
        await bridge.HandleAsync(new GiAssignmentResultUp(Uid, 9, Accepted: true, TestClock.Start), default);
        await Downlink(bridge, 0, NodeCommand.JoinRequest, JoinProtocol.EncodeChallenge(Phys, 5));
        await Downlink(bridge, 0, NodeCommand.WriteConfig, NodeAssignment.Encode(Phys, 9));

        var sent = _mqtt.Sent;
        Assert.Equal([Up(0, UplinkKind.Join), Up(0, UplinkKind.Join), Up(0, UplinkKind.Config)], sent.Select(m => m.Topic));
        Assert.All(sent, m => Assert.True(m.AtLeastOnce));
        Assert.Equal(JoinProtocol.EncodeRequest(Phys), Decode(sent[0]).Payload);
        Assert.Equal(JoinProtocol.EncodeResponse(Phys, 0x160B6BBA), Decode(sent[1]).Payload);
        Assert.True(NodeAssignment.TryDecodeConfirm(Decode(sent[2]).Payload, out var phys, out var result));
        Assert.Equal((Phys, CommandResultCode.Ok), (phys, result));
        Assert.IsType<GiAuthChallengeDown>(_gi.Sent[0]);
        Assert.IsType<GiAssignNodeDown>(_gi.Sent[1]);
    }

    [Fact]
    public async Task A_rejected_assignment_is_confirmed_to_the_station_as_Rejected()
    {
        var bridge = Create();

        await bridge.HandleAsync(new GiAssignmentResultUp(Uid, 9, Accepted: false, TestClock.Start), default);

        Assert.True(NodeAssignment.TryDecodeConfirm(Decode(Assert.Single(_mqtt.Sent)).Payload, out _, out var result));
        Assert.Equal(CommandResultCode.Rejected, result);
    }

    [Fact]
    public async Task Join_with_a_malformed_hardware_uid_is_skipped()
    {
        var bridge = Create();

        await bridge.HandleAsync(new GiJoinRequestUp("PI-00A1B2", null, JoinReason.NewDevice, null, null, TestClock.Start, 1, TestClock.Start), default);

        Assert.Empty(_mqtt.Sent);
    }
}
