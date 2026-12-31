using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LineGateway.Gi;
using WireProtocol;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>Một bản ghi GI đã đổi: mục cho <c>data</c>, mục cho <c>event</c>, các gói <c>raw</c> và số giá trị hỏng bị bỏ.</summary>
public sealed record ConvertedRecord(IReadOnlyList<UsmsItem> Data, IReadOnlyList<UsmsItem> Events, IReadOnlyList<UsmsRawMessage> Raw, int NonFinite);

/// <summary>
/// Chuyển đổi theo bảng mã (Tệp 06 Mục 1.1): đóng gói bản ghi chiều lên và phân giải lệnh chiều xuống bằng cùng một
/// <see cref="CodeTable"/> có số phiên bản. Không đổi được thì đưa ra <c>raw</c> kèm lý do (chiều lên) hoặc từ chối kèm lý do
/// (chiều xuống), không vứt im lặng. Thuần, không I/O.
/// </summary>
public sealed class CodeTableConverter(CodeTable table)
{
    public const string RadarInZone = "radar.in_zone";
    private const string RadarCount = "radar.count";
    private const string HeartbeatDecode = "gsan.heartbeat";

    public CodeTable Table => table;

    public ConvertedRecord Convert(GiRecordUp record) => record.Kind switch
    {
        RecordKind.Measurement => ConvertMeasurement(record),
        RecordKind.BlockState => ConvertState(record),
        _ => new ConvertedRecord([], [], [.. record.Values.Select(v => Raw(record, v, UsmsValues.ReasonNoFormat))], 0)
    };

    private ConvertedRecord ConvertMeasurement(GiRecordUp record)
    {
        var measures = new List<UsmsMeasure>();
        var events = new List<UsmsItem>();
        var raw = new List<UsmsRawMessage>();
        var nonFinite = 0;
        var urgent = record.Priority == RecordPriority.Urgent;

        foreach (var value in record.Values)
        {
            IReadOnlyList<DecodedValue>? decoded = null;
            var outcome = value.TypeCode <= byte.MaxValue
                ? table.TryDecode((byte)value.TypeCode, value.Ordinal, value.Value.Span, out decoded)
                : DecodeOutcome.UnknownType;
            if (outcome != DecodeOutcome.Ok)
            {
                raw.Add(Raw(record, value, Reason(outcome)));
                continue;
            }

            foreach (var d in decoded!)
            {
                // JSON không chở được NaN/vô cực; giá trị như vậy là cảm biến hỏng, bỏ và đếm.
                if (!double.IsFinite(d.Value))
                {
                    nonFinite++;
                    continue;
                }

                measures.Add(new UsmsMeasure { Code = d.Quantity.Code, Ordinal = d.Ordinal, Value = d.Value, Detail = d.Detail });
                urgent |= d.Quantity.Priority == CodeTable.Urgent;
                if (RadarEvent(record, value, d) is { } evt)
                {
                    events.Add(evt);
                }
            }
        }

        if (measures.Count == 0)
        {
            return new ConvertedRecord([], events, raw, nonFinite);
        }

        var item = Item(record, UsmsValues.Measurement);
        item.Measures = measures;
        return urgent
            ? new ConvertedRecord([], [item, .. events], raw, nonFinite)
            : new ConvertedRecord([item], events, raw, nonFinite);
    }

    /// <summary>
    /// Tạm thời (chờ chốt C2): radar có đối tượng trong vùng cảnh giới là sự kiện xâm nhập, đi ngay trên <c>event</c>;
    /// số đếm radar vẫn đi trong <c>data</c> để luật cảnh báo hiện có ở Station không đổi.
    /// </summary>
    private UsmsItem? RadarEvent(GiRecordUp record, GiValue value, DecodedValue decoded)
    {
        if (decoded.Quantity.Decode != RadarCount || decoded.Value <= 0 || table.EventFrom(RadarInZone) is not { } code)
        {
            return null;
        }

        var objects = RadarValue.FromBytes(value.Value.Span).Objects;
        var item = Item(record, UsmsValues.Event);
        item.Code = code.Code;
        item.Args = new JsonObject
        {
            ["o"] = value.Ordinal,
            ["objects"] = objects.Count,
            ["nearest_m"] = objects.Count > 0 ? Math.Round(objects.Min(o => o.DistanceM), 2) : null
        };
        return item;
    }

    private ConvertedRecord ConvertState(GiRecordUp record)
    {
        var value = record.Values.FirstOrDefault();
        var stateCode = value is null ? null : table.States.FirstOrDefault(s => s.Block == record.Block && s.Tlv == value.TypeCode);
        if (value is null || stateCode?.Decode != HeartbeatDecode || !GsanHeartbeat.TryParse(value.Value.Span, out var heartbeat))
        {
            return new ConvertedRecord([], [], [.. record.Values.Select(v => Raw(record, v, UsmsValues.ReasonNoFormat))], 0);
        }

        var keepAlive = heartbeat.ToKeepAlive();
        var item = Item(record, UsmsValues.State);
        item.State = new JsonObject
        {
            ["pwr"] = keepAlive.State.ToString().ToLowerInvariant(),
            ["err"] = (int)keepAlive.Errors,
            ["cpu_temp"] = float.IsFinite(heartbeat.CpuTempC) ? Math.Round(heartbeat.CpuTempC, 1) : null,
            ["sensors"] = new JsonArray([.. Enum.GetValues<GsanSensorFlags>()
                .Where(f => f != GsanSensorFlags.None && heartbeat.Sensors.HasFlag(f))
                .Select(f => (JsonNode)f.ToString().ToLowerInvariant())])
        };
        return new ConvertedRecord([item], [], [], 0);
    }

    /// <summary>
    /// Phân giải <c>cmd</c> thành lệnh GI. Trả về lý do (<see cref="UsmsReasons"/>) khi không đổi được; khi đó Gateway báo REJECTED.
    /// </summary>
    public string? TryResolve(UsmsCommandMessage command, DateTimeOffset until, out GiControlDown? down)
    {
        down = null;
        if (!table.TryGetCommand(command.Op, out var code))
        {
            return UsmsReasons.BadCommand;
        }

        if (command.Node == 0)
        {
            return UsmsReasons.Unsupported;   // Gateway chưa có kênh nguồn điều khiển được (ĐQĐ 12)
        }

        if (code.IsForGateway)
        {
            return UsmsReasons.BadCommand;   // lệnh của Gateway không bao giờ được chuyển xuống Node
        }

        if (command.Node > 254 || command.Kind != code.Kind)
        {
            return UsmsReasons.BadCommand;
        }

        byte[]? args;
        try
        {
            args = command.Op switch
            {
                "node.control" => EncodeControl(command.Args),
                "config.write" => EncodeConfig(command.Args),
                _ => []
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or JsonException or OverflowException)
        {
            args = null;
        }

        if (args is null)
        {
            return UsmsReasons.BadCommand;
        }

        down = new GiControlDown(command.Id, command.Node, string.IsNullOrEmpty(command.Block) ? code.Block : command.Block,
            code.Kind == UsmsValues.KindConfig, code.Gsan, args, until, command.ConfigVersion);
        return null;
    }

    /// <summary>Kết quả mang dữ liệu của lệnh (hiện chỉ <c>config.read</c>), dạng JSON trong <c>cmd/state</c>.</summary>
    public static JsonNode? ResultJson(byte opCode, ReadOnlyMemory<byte>? result)
    {
        if (opCode != (byte)NodeCommand.ReadConfig || result is not { } bytes)
        {
            return null;
        }

        var config = NodeConfig.FromEntries(SensorTlvCodec.Parse(bytes.Span));
        var json = new JsonObject();
        if (config.NodeId is { } id) json["node_id"] = id;
        if (config.SampleIntervalMs is { } interval) json["sample_interval_ms"] = interval;
        if (config.NodeType is { } type) json["node_type"] = type;
        if (config.IpAddress is IPAddress ip) json["ip"] = ip.ToString();
        return json;
    }

    private static byte[]? EncodeControl(JsonObject? args)
    {
        var entries = new List<SensorTlvEntry>();
        if (args?["power"] is { } power)
        {
            if (!Enum.TryParse<NodePowerState>(power.GetValue<string>(), ignoreCase: true, out var mode) || !Enum.IsDefined(mode)
                || int.TryParse(power.GetValue<string>(), out _))
            {
                return null;
            }

            entries.Add(ControlPayload.PowerMode(mode));
        }

        foreach (var node in args?["actuators"]?.AsArray() ?? [])
        {
            var type = ActuatorType(node?["type"]?.GetValue<string>());
            var ordinal = node?["o"]?.GetValue<int>() ?? 0;
            if (type is null || ordinal is < 1 or > 255 || node?["on"] is not { } on)
            {
                return null;
            }

            entries.Add(ControlPayload.Actuator(type.Value, (byte)ordinal, on.GetValue<bool>()));
        }

        return entries.Count == 0 ? null : SensorTlvCodec.Encode(entries);
    }

    private byte[]? EncodeConfig(JsonObject? args)
    {
        uint? interval = args?["sample_interval_ms"]?.GetValue<uint>();
        byte? type = args?["node_type"]?.GetValue<byte>();
        if ((interval is null && type is null) || !InRange("sample_interval_ms", interval) || !InRange("node_type", type))
        {
            return null;
        }

        return new NodeConfig(SampleIntervalMs: interval, NodeType: type).ToBytes();
    }

    private bool InRange(string name, long? value) =>
        value is null || table.Params.FirstOrDefault(p => p.Name == name) is not { } p || (p.Writable && value >= p.Min && value <= p.Max);

    private static ActuatorTypeByte? ActuatorType(string? name) => name?.ToLowerInvariant() switch
    {
        "speaker" => ActuatorTypeByte.Speaker,
        "light" => ActuatorTypeByte.Light,
        "door_lock" => ActuatorTypeByte.DoorLock,
        "pump" => ActuatorTypeByte.Pump,
        _ => null
    };

    private static UsmsItem Item(GiRecordUp record, string kind) => new()
    {
        Kind = kind,
        Node = record.Node,
        Block = record.Block,
        ReceivedAt = record.ReceivedAt.ToUnixTimeMilliseconds(),
        Channel = record.FirstChannel == LinkChannel.Lan ? UsmsValues.Lan : UsmsValues.Rs485,
        SourceTs = record.SourceTime?.ToUnixTimeMilliseconds()
    };

    private UsmsRawMessage Raw(GiRecordUp record, GiValue value, string reason) => new()
    {
        Node = record.Node,
        CodeTable = table.Version,
        Reason = reason,
        Bytes = SensorTlvCodec.Encode([new SensorTlvEntry((byte)Math.Min(value.TypeCode, (ushort)byte.MaxValue), value.Ordinal, value.Value.ToArray())])
    };

    private static string Reason(DecodeOutcome outcome) => outcome switch
    {
        DecodeOutcome.UnknownType => UsmsValues.ReasonUnknownType,
        DecodeOutcome.BadFormat => UsmsValues.ReasonBadFormat,
        _ => UsmsValues.ReasonNoFormat
    };
}
