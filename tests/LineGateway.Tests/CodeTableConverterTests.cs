using System.Net;
using System.Text.Json.Nodes;
using LineGateway.Gi;
using LineGateway.MqttPart;
using WireProtocol;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class CodeTableConverterTests
{
    private static readonly DateTimeOffset Received = TestClock.Start;
    private static readonly DateTimeOffset Until = TestClock.Start.AddSeconds(30);
    private readonly CodeTableConverter _converter = new(CodeTable.Default);

    private static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    private static UsmsCommandMessage Cmd(string op, ushort node = 7, string kind = UsmsValues.KindCommand, string? args = null) => new()
    {
        Id = Guid.NewGuid(), Node = node, Op = op, Kind = kind, Args = args is null ? null : Json(args), Until = Until.ToUnixTimeMilliseconds()
    };

    // ---- Chiều lên: bản ghi GI -> mục data/event/raw ----

    [Fact]
    public void Light_becomes_one_meas_item_with_code_1_and_the_node_ordinal()
    {
        var sourceTime = Received.AddMilliseconds(-30);
        var record = Rec.Measurement(12, Received, RecordPriority.Normal, sourceTime, Rec.Light(352.5f, ordinal: 2));

        var converted = _converter.Convert(record);

        var item = Assert.Single(converted.Data);
        Assert.Equal((UsmsValues.Measurement, (ushort)12, "nh", "lan"), (item.Kind, item.Node, item.Block, item.Channel));
        Assert.Equal(Received.ToUnixTimeMilliseconds(), item.ReceivedAt);
        Assert.Equal(sourceTime.ToUnixTimeMilliseconds(), item.SourceTs);
        var measure = Assert.Single(item.Measures!);
        Assert.Equal((1, 2, 352.5), ((int)measure.Code, (int)measure.Ordinal, measure.Value));
        Assert.Empty(converted.Events);
        Assert.Empty(converted.Raw);
    }

    [Fact]
    public void Missing_source_time_leaves_ts_src_out()
    {
        var converted = _converter.Convert(Rec.Measurement(12, Received, Rec.Light(1)));

        Assert.Null(Assert.Single(converted.Data).SourceTs);
    }

    [Fact]
    public void Temperature_and_humidity_split_into_two_measures_codes_3_and_4_of_the_same_sample()
    {
        var converted = _converter.Convert(Rec.Measurement(3, Received, Rec.TempHum(28.5f, 71f, ordinal: 1)));

        var measures = Assert.Single(converted.Data).Measures!;
        Assert.Equal([(3, 1, 28.5), (4, 1, 71.0)], measures.Select(m => ((int)m.Code, (int)m.Ordinal, m.Value)));
    }

    [Fact]
    public void Water_level_uses_code_2()
    {
        var converted = _converter.Convert(Rec.Measurement(3, Received, Rec.Water(0.75f)));

        var measure = Assert.Single(Assert.Single(converted.Data).Measures!);
        Assert.Equal((2, 0.75), ((int)measure.Code, measure.Value));
    }

    [Fact]
    public void Radar_count_is_code_5_with_object_details()
    {
        var converted = _converter.Convert(Rec.Measurement(3, Received, Rec.Radar(distanceM: 4.5f, objects: 2)));

        var measure = Assert.Single(Assert.Single(converted.Data).Measures!);
        Assert.Equal((5, 2.0), ((int)measure.Code, measure.Value));
        Assert.Equal(2, measure.Detail!.AsArray().Count);
    }

    [Fact]
    public void Several_values_of_one_sample_stay_together_in_a_single_item()
    {
        var converted = _converter.Convert(Rec.Measurement(3, Received, Rec.Light(100), Rec.TempHum(20, 50), Rec.Water(1)));

        var item = Assert.Single(converted.Data);
        Assert.Equal([1, 3, 4, 2], item.Measures!.Select(m => (int)m.Code));
    }

    [Fact]
    public void Radar_with_objects_also_yields_an_intrusion_event_2101_and_keeps_the_count_in_data()
    {
        var converted = _converter.Convert(Rec.Measurement(3, Received, Rec.Radar(distanceM: 4.5f, objects: 3, ordinal: 2)));

        Assert.Equal(5, Assert.Single(Assert.Single(converted.Data).Measures!).Code);
        var evt = Assert.Single(converted.Events);
        Assert.Equal((UsmsValues.Event, (ushort)3, 2101), (evt.Kind, evt.Node, evt.Code));
        Assert.Equal(3, (int)evt.Args!["objects"]!);
        Assert.Equal((byte)2, (byte)evt.Args["o"]!);
        Assert.Equal(4.5, (double)evt.Args["nearest_m"]!, precision: 2);
    }

    [Fact]
    public void Radar_without_objects_yields_no_event()
    {
        var converted = _converter.Convert(Rec.Measurement(3, Received, Rec.Radar(distanceM: 0, objects: 0)));

        Assert.Equal(0, Assert.Single(Assert.Single(converted.Data).Measures!).Value);
        Assert.Empty(converted.Events);
    }

    [Fact]
    public void Urgent_record_goes_to_events_instead_of_data()
    {
        var record = Rec.Measurement(3, Received, RecordPriority.Urgent, sourceTime: null, Rec.Light(1));

        var converted = _converter.Convert(record);

        Assert.Empty(converted.Data);
        Assert.Equal(UsmsValues.Measurement, Assert.Single(converted.Events).Kind);
    }

    [Fact]
    public void Unknown_tlv_type_becomes_raw_with_reason_UNKNOWN_TYPE_and_the_original_bytes()
    {
        var value = Rec.Unknown(type: 0x7E, value: [0, 0, 0, 0x40]);

        var converted = _converter.Convert(Rec.Measurement(12, Received, value));

        Assert.Empty(converted.Data);
        var raw = Assert.Single(converted.Raw);
        Assert.Equal((UsmsValues.ReasonUnknownType, (ushort)12, 1), (raw.Reason, raw.Node, raw.CodeTable));
        // Byte gốc là đúng một TLV: type, ordinal, length(2, LE), value (kế hoạch Mục 5.3: "fgEEAAAAAEA=" cho 7E 01 04 00 ...).
        Assert.Equal(new byte[] { 0x7E, 0x01, 0x04, 0x00, 0x00, 0x00, 0x00, 0x40 }, raw.Bytes);
    }

    [Fact]
    public void Unknown_type_does_not_drop_the_known_values_of_the_same_record()
    {
        var converted = _converter.Convert(Rec.Measurement(12, Received, Rec.Light(5), Rec.Unknown()));

        Assert.Equal(1, Assert.Single(Assert.Single(converted.Data).Measures!).Code);
        Assert.Equal(UsmsValues.ReasonUnknownType, Assert.Single(converted.Raw).Reason);
    }

    [Fact]
    public void Type_code_above_255_is_an_unknown_type()
    {
        var value = new GiValue(0x0140, 1, new byte[] { 1, 2 });

        var raw = Assert.Single(_converter.Convert(Rec.Measurement(12, Received, value)).Raw);

        Assert.Equal(UsmsValues.ReasonUnknownType, raw.Reason);
    }

    [Theory]
    [InlineData(new byte[] { 1, 2 })]                       // ngắn hơn float 4 byte
    [InlineData(new byte[0])]
    public void Wrong_length_light_becomes_raw_BAD_FORMAT(byte[] bytes)
    {
        var value = new GiValue((ushort)SensorTypeByte.Light, 1, bytes);

        var converted = _converter.Convert(Rec.Measurement(12, Received, value));

        Assert.Empty(converted.Data);
        Assert.Equal(UsmsValues.ReasonBadFormat, Assert.Single(converted.Raw).Reason);
    }

    [Fact]
    public void Temperature_humidity_with_only_the_temperature_half_is_BAD_FORMAT_without_a_partial_value()
    {
        var value = new GiValue((ushort)SensorTypeByte.TemperatureHumidity, 1, new LightSensorValue(20).ToBytes());

        var converted = _converter.Convert(Rec.Measurement(12, Received, value));

        Assert.Empty(converted.Data);
        Assert.Equal(UsmsValues.ReasonBadFormat, Assert.Single(converted.Raw).Reason);
    }

    [Fact]
    public void Radar_with_an_empty_value_is_BAD_FORMAT()
    {
        var value = new GiValue((ushort)SensorTypeByte.Radar, 1, Array.Empty<byte>());

        Assert.Equal(UsmsValues.ReasonBadFormat, Assert.Single(_converter.Convert(Rec.Measurement(12, Received, value)).Raw).Reason);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Non_finite_float_is_dropped_and_counted_not_sent_as_raw(float lux)
    {
        var converted = _converter.Convert(Rec.Measurement(12, Received, Rec.Light(lux)));

        Assert.Empty(converted.Data);
        Assert.Empty(converted.Raw);
        Assert.Equal(1, converted.NonFinite);
    }

    [Fact]
    public void Non_finite_half_of_a_pair_drops_only_that_half()
    {
        var converted = _converter.Convert(Rec.Measurement(12, Received, Rec.TempHum(float.NaN, 60f)));

        var measure = Assert.Single(Assert.Single(converted.Data).Measures!);
        Assert.Equal((4, 60.0), ((int)measure.Code, measure.Value));
        Assert.Equal(1, converted.NonFinite);
    }

    [Fact]
    public void Heartbeat_block_state_becomes_a_state_item()
    {
        var heartbeat = new GsanHeartbeat((byte)NodePowerState.On, 0, GsanSensorFlags.Radar | GsanSensorFlags.Camera, 54.25f);
        var record = Rec.Heartbeat(12, Received, heartbeat);

        var converted = _converter.Convert(record);

        var item = Assert.Single(converted.Data);
        Assert.Equal((UsmsValues.State, (ushort)12, "pi"), (item.Kind, item.Node, item.Block));
        Assert.Equal("on", (string)item.State!["pwr"]!);
        Assert.Equal(0, (int)item.State["err"]!);
        Assert.Equal(54.2, (double)item.State["cpu_temp"]!, precision: 1);
        Assert.Equal(["radar", "camera"], item.State["sensors"]!.AsArray().Select(n => (string)n!));
        Assert.Empty(converted.Raw);
    }

    [Fact]
    public void Heartbeat_without_radar_and_camera_reports_the_sensor_fault_bit()
    {
        var heartbeat = new GsanHeartbeat((byte)NodePowerState.On, 0, GsanSensorFlags.None, 40f);

        var item = Assert.Single(_converter.Convert(Rec.Heartbeat(12, Received, heartbeat)).Data);

        Assert.Equal((int)NodeErrorFlags.SensorFault, (int)item.State!["err"]!);
    }

    [Fact]
    public void Block_state_that_is_not_a_heartbeat_becomes_raw_NO_FORMAT()
    {
        var record = new GiRecordUp(12, "pi", RecordKind.BlockState, [new GiValue(0, 0, new byte[] { 1, 2, 3 })], LinkChannel.Lan,
            RecordPriority.Normal, null, false, Received);

        var converted = _converter.Convert(record);

        Assert.Empty(converted.Data);
        Assert.Equal(UsmsValues.ReasonNoFormat, Assert.Single(converted.Raw).Reason);
    }

    [Fact]
    public void Record_kind_without_a_format_yet_becomes_raw_NO_FORMAT_for_every_value()
    {
        var record = new GiRecordUp(12, "ai", RecordKind.EdgeAi, [Rec.Light(1), Rec.Light(2)], LinkChannel.Lan, RecordPriority.Normal, null,
            false, Received);

        var converted = _converter.Convert(record);

        Assert.Equal([UsmsValues.ReasonNoFormat, UsmsValues.ReasonNoFormat], converted.Raw.Select(r => r.Reason));
    }

    [Fact]
    public void Rs485_first_channel_is_reported_as_rs485()
    {
        var record = Rec.Measurement(12, Received, Rec.Light(1)) with { FirstChannel = LinkChannel.Rs485 };

        Assert.Equal("rs485", Assert.Single(_converter.Convert(record).Data).Channel);
    }

    // ---- Chiều xuống: cmd -> GiControlDown ----

    [Theory]
    [InlineData("power.cycle")]
    [InlineData("power.on")]
    [InlineData("power.off")]
    public void Power_command_is_unsupported_at_the_gateway_and_never_forwarded_to_a_node(string op)
    {
        Assert.Equal(UsmsReasons.Unsupported, _converter.TryResolve(Cmd(op, node: 0), Until, out var atGateway));
        Assert.Equal(UsmsReasons.BadCommand, _converter.TryResolve(Cmd(op, node: 3), Until, out var atNode));
        Assert.Null(atGateway);
        Assert.Null(atNode);
    }

    [Fact]
    public void Unknown_op_is_rejected_with_BAD_CMD()
    {
        var reason = _converter.TryResolve(Cmd("siren.set"), Until, out var down);

        Assert.Equal(UsmsReasons.BadCommand, reason);
        Assert.Null(down);
    }

    [Fact]
    public void Node_zero_is_UNSUPPORTED_until_a_gateway_command_exists()
    {
        var reason = _converter.TryResolve(Cmd("node.reset", node: 0), Until, out var down);

        Assert.Equal(UsmsReasons.Unsupported, reason);
        Assert.Null(down);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(300)]
    public void Node_above_254_is_BAD_CMD(ushort node)
    {
        Assert.Equal(UsmsReasons.BadCommand, _converter.TryResolve(Cmd("node.reset", node), Until, out _));
    }

    [Fact]
    public void Node_254_is_still_addressable()
    {
        Assert.Null(_converter.TryResolve(Cmd("node.reset", node: 254), Until, out var down));
        Assert.Equal(254, down!.Node);
    }

    [Fact]
    public void Kind_that_does_not_match_the_code_table_is_BAD_CMD()
    {
        // config.write là cfg trong bảng mã; gửi như cmd thì sai cấu trúc.
        var command = Cmd("config.write", kind: UsmsValues.KindCommand, args: "{\"sample_interval_ms\":1000}");

        Assert.Equal(UsmsReasons.BadCommand, _converter.TryResolve(command, Until, out _));
    }

    [Fact]
    public void Reset_resolves_to_opcode_A5_with_no_args_and_the_table_block()
    {
        var command = Cmd("node.reset");

        Assert.Null(_converter.TryResolve(command, Until, out var down));

        Assert.Equal((command.Id, (ushort)7, "nh", false, (byte)0xA5), (down!.CommandId, down.Node, down.Block, down.IsConfig, down.OpCode));
        Assert.True(down.Args.IsEmpty);
        Assert.Equal(Until, down.Until);
    }

    [Fact]
    public void Block_in_the_command_overrides_the_table_default()
    {
        var command = Cmd("node.reset");
        command.Block = "pi";

        Assert.Null(_converter.TryResolve(command, Until, out var down));
        Assert.Equal("pi", down!.Block);
    }

    [Fact]
    public void Valid_node_control_resolves_to_opcode_A6_with_power_and_actuator_tlvs()
    {
        var command = Cmd("node.control", args: "{\"power\":\"sleep\",\"actuators\":[{\"type\":\"speaker\",\"o\":1,\"on\":true}]}");

        Assert.Null(_converter.TryResolve(command, Until, out var down));

        Assert.Equal((byte)0xA6, down!.OpCode);
        Assert.False(down.IsConfig);
        var entries = SensorTlvCodec.Parse(down.Args.Span);
        Assert.Equal(2, entries.Count);
        Assert.Equal((MetaTlv.TypeByte, MetaTlv.PowerModeOrdinal), (entries[0].TypeByte, entries[0].Seq));
        Assert.Equal(new byte[] { (byte)NodePowerState.Sleep }, entries[0].Value);
        Assert.Equal(((byte)ActuatorTypeByte.Speaker, (byte)1), (entries[1].TypeByte, entries[1].Seq));
        Assert.Equal(new byte[] { 1 }, entries[1].Value);
    }

    [Theory]
    [InlineData(null)]                                                                  // không có args
    [InlineData("{}")]                                                                  // không có gì để điều khiển
    [InlineData("{\"power\":\"hibernate\"}")]                                           // chế độ lạ
    [InlineData("{\"power\":\"2\"}")]                                                   // số trần không được chấp nhận
    [InlineData("{\"actuators\":[{\"type\":\"laser\",\"o\":1,\"on\":true}]}")]          // loại ngoại vi lạ
    [InlineData("{\"actuators\":[{\"type\":\"speaker\",\"o\":0,\"on\":true}]}")]        // chỉ số 0
    [InlineData("{\"actuators\":[{\"type\":\"speaker\",\"o\":1}]}")]                    // thiếu on
    public void Malformed_node_control_args_are_BAD_CMD(string? args)
    {
        Assert.Equal(UsmsReasons.BadCommand, _converter.TryResolve(Cmd("node.control", args: args), Until, out var down));
        Assert.Null(down);
    }

    [Fact]
    public void Config_write_resolves_to_opcode_A3_as_config_with_the_given_version()
    {
        var command = Cmd("config.write", kind: UsmsValues.KindConfig, args: "{\"sample_interval_ms\":1000,\"node_type\":2}");
        command.ConfigVersion = 5;

        Assert.Null(_converter.TryResolve(command, Until, out var down));

        Assert.Equal(((byte)0xA3, true, 5), (down!.OpCode, down.IsConfig, down.ConfigVersion));
        var config = NodeConfig.FromEntries(SensorTlvCodec.Parse(down.Args.Span));
        Assert.Equal((1000u, (byte?)2), (config.SampleIntervalMs, config.NodeType));
    }

    [Theory]
    [InlineData("{\"sample_interval_ms\":99}")]            // dưới min 100
    [InlineData("{\"sample_interval_ms\":3600001}")]       // trên max 3 600 000
    [InlineData("{\"sample_interval_ms\":-1}")]
    [InlineData("{\"sample_interval_ms\":\"fast\"}")]
    [InlineData("{\"node_type\":256}")]                    // vượt kiểu byte
    [InlineData("{}")]
    [InlineData(null)]
    public void Config_write_with_out_of_range_or_missing_values_is_BAD_CMD(string? args)
    {
        var command = Cmd("config.write", kind: UsmsValues.KindConfig, args: args);

        Assert.Equal(UsmsReasons.BadCommand, _converter.TryResolve(command, Until, out var down));
        Assert.Null(down);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(3_600_000)]
    public void Config_write_accepts_the_inclusive_range_bounds(uint interval)
    {
        var command = Cmd("config.write", kind: UsmsValues.KindConfig, args: $"{{\"sample_interval_ms\":{interval}}}");

        Assert.Null(_converter.TryResolve(command, Until, out _));
    }

    [Fact]
    public void Config_read_resolves_to_opcode_A2_with_no_args()
    {
        Assert.Null(_converter.TryResolve(Cmd("config.read"), Until, out var down));

        Assert.Equal(((byte)0xA2, false), (down!.OpCode, down.IsConfig));
        Assert.True(down.Args.IsEmpty);
    }

    // ---- Kết quả lệnh ----

    [Fact]
    public void Config_read_result_is_decoded_into_json()
    {
        var bytes = new NodeConfig(NodeId: 7, SampleIntervalMs: 1000, NodeType: 2, IpAddress: IPAddress.Parse("10.1.1.7")).ToBytes();

        var json = CodeTableConverter.ResultJson((byte)NodeCommand.ReadConfig, bytes);

        Assert.Equal("{\"node_id\":7,\"sample_interval_ms\":1000,\"node_type\":2,\"ip\":\"10.1.1.7\"}", json!.ToJsonString());
    }

    [Fact]
    public void Config_read_result_omits_fields_the_node_did_not_report()
    {
        var bytes = new NodeConfig(SampleIntervalMs: 500).ToBytes();

        var json = CodeTableConverter.ResultJson((byte)NodeCommand.ReadConfig, bytes);

        Assert.Equal("{\"sample_interval_ms\":500}", json!.ToJsonString());
    }

    [Fact]
    public void Only_config_read_carries_a_result()
    {
        var bytes = new NodeConfig(SampleIntervalMs: 500).ToBytes();

        Assert.Null(CodeTableConverter.ResultJson((byte)NodeCommand.Control, bytes));
        Assert.Null(CodeTableConverter.ResultJson((byte)NodeCommand.ReadConfig, null));
    }
}
