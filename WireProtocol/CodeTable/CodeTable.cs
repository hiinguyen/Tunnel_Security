using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace WireProtocol.Codes
{
    /// <summary>Một đại lượng đo: mã <c>c</c> trên dây, loại TLV gốc và cách giải giá trị từ byte của TLV đó.</summary>
    public sealed record QuantityCode(
        [property: JsonPropertyName("c")] ushort Code,
        [property: JsonPropertyName("tlv")] byte Tlv,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("unit")] string Unit,
        [property: JsonPropertyName("decode")] string Decode,
        [property: JsonPropertyName("prio")] string Priority);

    public sealed record StateCode(
        [property: JsonPropertyName("tlv")] byte Tlv,
        [property: JsonPropertyName("blk")] string Block,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("decode")] string Decode);

    public sealed record EventCode(
        [property: JsonPropertyName("code")] int Code,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("prio")] string Priority);

    /// <summary>Thao tác lệnh trên dây (<c>op</c>) và mã lệnh GSAN mà truyền thông tuyến giao cho Node.
    /// Khối <see cref="GatewayBlock"/> là lệnh cho chính Gateway (kênh nguồn), không có mã GSAN nên <c>gsan</c> = 0.</summary>
    public sealed record CommandCode(
        [property: JsonPropertyName("op")] string Op,
        [property: JsonPropertyName("blk")] string Block,
        [property: JsonPropertyName("kind")] string Kind,
        [property: JsonPropertyName("gsan")] byte Gsan)
    {
        public const string GatewayBlock = "gw";

        [JsonIgnore] public bool IsForGateway => Block == GatewayBlock;
    }

    public sealed record ParamCode(
        [property: JsonPropertyName("code")] ushort Code,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("blk")] string Block,
        [property: JsonPropertyName("min")] long Min,
        [property: JsonPropertyName("max")] long Max,
        [property: JsonPropertyName("rw")] bool Writable);

    /// <summary>Kết quả giải một TLV theo bảng mã.</summary>
    public enum DecodeOutcome
    {
        Ok,

        /// <summary>Loại TLV không có trong bảng mã.</summary>
        UnknownType,

        /// <summary>Có trong bảng nhưng byte không đúng định dạng (ngắn, hỏng).</summary>
        BadFormat,

        /// <summary>Có trong bảng nhưng cách giải chưa được cài ở bên đọc.</summary>
        NoFormat
    }

    public sealed record DecodedValue(QuantityCode Quantity, byte Ordinal, double Value, JsonNode? Detail);

    /// <summary>
    /// Bảng mã có số phiên bản (Kế hoạch refactor Mục 5.3), nạp được ở cả Gateway và Station.
    /// Gateway dùng để đổi bản ghi thô của truyền thông tuyến thành mục có loại, mã, giá trị; Station dùng để
    /// tra tên và đơn vị của mã. Cùng một bảng cho cả hai đầu nên đóng gói và đọc không thể lệch nhau.
    /// </summary>
    public sealed class CodeTable
    {
        public const string Urgent = "urgent";
        private const string DefaultResource = "WireProtocol.code-table.v1.json";

        private readonly Dictionary<byte, List<QuantityCode>> _byTlv;
        private readonly Dictionary<ushort, QuantityCode> _byCode;
        private readonly Dictionary<string, CommandCode> _byOp;

        [JsonConstructor]
        public CodeTable(int version, string published, IReadOnlyList<QuantityCode> quantities, IReadOnlyList<StateCode>? states,
            IReadOnlyList<EventCode>? events, IReadOnlyList<CommandCode>? commands, IReadOnlyList<ParamCode>? @params)
        {
            Version = version;
            Published = published;
            Quantities = quantities;
            States = states ?? [];
            Events = events ?? [];
            Commands = commands ?? [];
            Params = @params ?? [];
            _byTlv = Quantities.GroupBy(q => q.Tlv).ToDictionary(g => g.Key, g => g.ToList());
            _byCode = Quantities.ToDictionary(q => q.Code);
            _byOp = Commands.ToDictionary(c => c.Op, StringComparer.Ordinal);
        }

        [JsonPropertyName("ct")] public int Version { get; }
        [JsonPropertyName("published")] public string Published { get; }
        [JsonPropertyName("quantities")] public IReadOnlyList<QuantityCode> Quantities { get; }
        [JsonPropertyName("states")] public IReadOnlyList<StateCode> States { get; }
        [JsonPropertyName("events")] public IReadOnlyList<EventCode> Events { get; }
        [JsonPropertyName("commands")] public IReadOnlyList<CommandCode> Commands { get; }
        [JsonPropertyName("params")] public IReadOnlyList<ParamCode> Params { get; }

        /// <summary>Bảng mã đóng kèm WireProtocol.</summary>
        public static CodeTable Default { get; } = LoadDefault();

        public static CodeTable Load(Stream json) =>
            JsonSerializer.Deserialize<CodeTable>(json) ?? throw new InvalidDataException("empty code table");

        public bool TryGetQuantity(ushort code, out QuantityCode quantity) => _byCode.TryGetValue(code, out quantity!);

        public bool TryGetCommand(string op, out CommandCode command) => _byOp.TryGetValue(op, out command!);

        public EventCode? EventFrom(string source) => Events.FirstOrDefault(e => e.From == source);

        /// <summary>Giải một TLV cảm biến thành các giá trị (TLV nhiệt-ẩm sinh hai giá trị).</summary>
        public DecodeOutcome TryDecode(byte tlv, byte ordinal, ReadOnlySpan<byte> value, out IReadOnlyList<DecodedValue> values)
        {
            values = [];
            if (!_byTlv.TryGetValue(tlv, out var quantities))
            {
                return DecodeOutcome.UnknownType;
            }

            var decoded = new List<DecodedValue>(quantities.Count);
            foreach (var q in quantities)
            {
                var outcome = TryDecodeOne(q, value, out var number, out var detail);
                if (outcome != DecodeOutcome.Ok)
                {
                    return outcome;
                }

                decoded.Add(new DecodedValue(q, ordinal, number, detail));
            }

            values = decoded;
            return DecodeOutcome.Ok;
        }

        private static DecodeOutcome TryDecodeOne(QuantityCode q, ReadOnlySpan<byte> value, out double number, out JsonNode? detail)
        {
            number = 0;
            detail = null;
            if (q.Decode.StartsWith("f32le@", StringComparison.Ordinal))
            {
                if (!int.TryParse(q.Decode.AsSpan(6), out var offset) || offset < 0)
                {
                    return DecodeOutcome.NoFormat;
                }

                if (value.Length < offset + 4)
                {
                    return DecodeOutcome.BadFormat;
                }

                number = BinaryPrimitives.ReadSingleLittleEndian(value[offset..]);
                return DecodeOutcome.Ok;
            }

            if (q.Decode == "radar.count")
            {
                if (value.Length < 1)
                {
                    return DecodeOutcome.BadFormat;
                }

                var radar = RadarValue.FromBytes(value);
                if (radar.Objects.Any(o => !float.IsFinite(o.X) || !float.IsFinite(o.Y) || !float.IsFinite(o.Z)
                                           || !float.IsFinite(o.VelocityMps) || !float.IsFinite(o.DistanceM)
                                           || !float.IsFinite(o.FalseAlarmProbabilityPercent)))
                {
                    return DecodeOutcome.BadFormat;   // JSON không chở được NaN/vô cực: giữ nguyên byte trong raw để truy vết
                }

                number = radar.Objects.Count;
                detail = JsonSerializer.SerializeToNode(radar.Objects);
                return DecodeOutcome.Ok;
            }

            return DecodeOutcome.NoFormat;
        }

        private static CodeTable LoadDefault()
        {
            using var stream = typeof(CodeTable).Assembly.GetManifestResourceStream(DefaultResource)
                               ?? throw new InvalidOperationException($"missing embedded resource {DefaultResource}");
            return Load(stream);
        }
    }
}
