using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace WireProtocol.Usms
{
    /// <summary>Chế độ hợp đồng MQTT ở cả hai đầu (Kế hoạch refactor Mục 4, chiến lược tương thích).</summary>
    public enum ContractMode
    {
        /// <summary>Chỉ cây <c>ts/</c> cũ.</summary>
        Legacy,

        /// <summary>Gateway đăng cả hai cây; Station đọc một cây do cờ chọn.</summary>
        Dual,

        /// <summary>Chỉ cây <c>usms/</c> v1.0 (riêng gia nhập Node vẫn ở cây cũ cho tới bước B9).</summary>
        V1
    }

    /// <summary>Phiên bản hợp đồng "chính.phụ" (Phụ lục A Mục 10): khác chính thì bỏ, khoá lạ bỏ qua.</summary>
    public static class UsmsVersion
    {
        public const int Major = 1;
        public const int Minor = 0;
        public const string Current = "1.0";

        public static bool TryParse(string? value, out int major, out int minor)
        {
            major = minor = 0;
            var dot = value?.IndexOf('.') ?? -1;
            return dot > 0
                   && int.TryParse(value.AsSpan(0, dot), out major)
                   && int.TryParse(value.AsSpan(dot + 1), out minor)
                   && major >= 0 && minor >= 0;
        }

        public static bool IsCompatible(string? value) => TryParse(value, out var major, out _) && major == Major;
    }

    /// <summary>Các giá trị chuỗi cố định trên dây.</summary>
    public static class UsmsValues
    {
        public const string Measurement = "meas";
        public const string State = "state";
        public const string Event = "evt";
        public const string EdgeAi = "ai";

        public const string Online = "online";
        public const string Offline = "offline";

        public const string Lan = "lan";
        public const string Rs485 = "rs485";

        public const string Up = "up";
        public const string Down = "down";
        public const string Unknown = "unknown";
        public const string Ok = "ok";

        public const string KindCommand = "cmd";
        public const string KindConfig = "cfg";

        public const string ReasonUnknownType = "UNKNOWN_TYPE";
        public const string ReasonBadFormat = "BAD_FORMAT";
        public const string ReasonNoFormat = "NO_FORMAT";
    }

    /// <summary>Trạng thái lệnh trong <c>cmd/state</c> (Phụ lục A Mục 8).</summary>
    public static class UsmsCommandStates
    {
        public const string Sent = "SENT";
        public const string Done = "DONE";
        public const string Failed = "FAILED";
        public const string Rejected = "REJECTED";
        public const string Unreachable = "UNREACHABLE";
        public const string Expired = "EXPIRED";
        public const string Interrupted = "INTERRUPTED";
        public const string Timeout = "TIMEOUT";

        /// <summary>Trạng thái cuối: sau nó Gateway không đăng gì thêm cho cùng <c>id</c> (trừ bản <c>late</c>).</summary>
        public static bool IsFinal(string? state) => state is not (null or Sent);
    }

    /// <summary>Mã lý do trong <c>cmd/state</c> (Phụ lục A Mục 8): chỉ cho REJECTED và UNREACHABLE.</summary>
    public static class UsmsReasons
    {
        /// <summary>Sai cấu trúc, lệnh không có trong bảng mã, hoặc tham số ngoài miền.</summary>
        public const string BadCommand = "BAD_CMD";
        public const string NotApproved = "NOT_APPROVED";
        public const string Unsupported = "UNSUPPORTED";
        public const string NoPath = "NO_PATH";
        public const string TooBig = "TOO_BIG";
    }

    /// <summary>Mã phản hồi của khối đích trong <c>cmd/state</c> (Phụ lục A Mục 8); số khác do khối đích định nghĩa.</summary>
    public static class UsmsResultCodes
    {
        public const int Ok = 0;
        public const int ExecutionError = 1;
        public const int Interrupted = 2;
        public const int BadArgs = 3;
    }

    /// <summary>Khoá chung mọi bản tin chiều lên trừ LWT (Phụ lục A Mục 4).</summary>
    public abstract class UsmsUpMessage
    {
        [JsonPropertyName("v"), JsonPropertyOrder(-10)] public string? Version { get; set; } = UsmsVersion.Current;
        [JsonPropertyName("gw"), JsonPropertyOrder(-9)] public int Gateway { get; set; }
        [JsonPropertyName("boot"), JsonPropertyOrder(-8)] public long Boot { get; set; }
        [JsonPropertyName("seq"), JsonPropertyOrder(-7)] public long Seq { get; set; }
        [JsonPropertyName("ts"), JsonPropertyOrder(-6)] public long Ts { get; set; }
    }

    /// <summary>Khoá chung chiều xuống: chỉ <c>v</c> và <c>ts</c>.</summary>
    public abstract class UsmsDownMessage
    {
        [JsonPropertyName("v"), JsonPropertyOrder(-10)] public string? Version { get; set; } = UsmsVersion.Current;
        [JsonPropertyName("ts"), JsonPropertyOrder(-6)] public long Ts { get; set; }
    }

    /// <summary>Một giá trị đo: mã đại lượng <c>c</c> trong bảng mã, chỉ số thiết bị <c>o</c>, giá trị đã đổi đơn vị.</summary>
    public sealed class UsmsMeasure
    {
        [JsonPropertyName("c")] public ushort Code { get; set; }
        [JsonPropertyName("o")] public byte Ordinal { get; set; }
        [JsonPropertyName("val")] public double Value { get; set; }

        /// <summary>Chi tiết tuỳ chọn (ví dụ danh sách đối tượng radar).</summary>
        [JsonPropertyName("d")] public JsonNode? Detail { get; set; }
    }

    /// <summary>
    /// Một mục trong <c>data</c> hoặc <c>event</c>. Dạng phẳng, phân biệt bằng <c>k</c>
    /// (<c>meas</c>, <c>state</c>, <c>evt</c>, <c>ai</c>) để bên viết bằng ngôn ngữ khác dễ dựng.
    /// </summary>
    public sealed class UsmsItem
    {
        [JsonPropertyName("k")] public string Kind { get; set; } = string.Empty;
        [JsonPropertyName("node")] public ushort Node { get; set; }
        [JsonPropertyName("blk")] public string Block { get; set; } = string.Empty;

        /// <summary>Lúc truyền thông tuyến nhận mục (ms UTC, đồng hồ Gateway).</summary>
        [JsonPropertyName("t")] public long ReceivedAt { get; set; }

        [JsonPropertyName("ch")] public string? Channel { get; set; }

        /// <summary>Mốc nguồn do Node gắn, null khi hạ tầng không cấp.</summary>
        [JsonPropertyName("ts_src")] public long? SourceTs { get; set; }

        [JsonPropertyName("m")] public List<UsmsMeasure>? Measures { get; set; }
        [JsonPropertyName("st")] public JsonObject? State { get; set; }
        [JsonPropertyName("code")] public int? Code { get; set; }
        [JsonPropertyName("args")] public JsonObject? Args { get; set; }
        [JsonPropertyName("ai")] public JsonObject? Ai { get; set; }
    }

    /// <summary><c>data</c> (QoS 0) và <c>event</c> (QoS 1): gói nhiều mục của mọi Node trong tuyến.</summary>
    public sealed class UsmsItemsMessage : UsmsUpMessage
    {
        /// <summary>Phiên bản bảng mã dùng để đóng gói.</summary>
        [JsonPropertyName("ct")] public int? CodeTable { get; set; }

        [JsonPropertyName("items")] public List<UsmsItem> Items { get; set; } = [];
    }

    /// <summary><c>status</c> giữ lại. LWT là <c>{"state":"offline"}</c> không có khoá chung.</summary>
    public sealed class UsmsStatusMessage : UsmsUpMessage
    {
        [JsonPropertyName("state")] public string State { get; set; } = UsmsValues.Online;
        [JsonPropertyName("sw")] public string? Software { get; set; }
        [JsonPropertyName("ct")] public int? CodeTable { get; set; }
        [JsonPropertyName("up_s")] public long? UptimeSeconds { get; set; }
        [JsonPropertyName("gi")] public string? Gi { get; set; }
        [JsonPropertyName("m2")] public string? M2 { get; set; }
        [JsonPropertyName("nodes")] public int? Nodes { get; set; }
        [JsonPropertyName("join_pending")] public int? JoinPending { get; set; }
        [JsonPropertyName("clock")] public string? Clock { get; set; }
        [JsonPropertyName("reg_rev")] public long? RegistryRevision { get; set; }
        [JsonPropertyName("pwr")] public Dictionary<string, string>? Power { get; set; }

        /// <summary>Bộ đếm bản bị bỏ theo nhánh, cộng dồn từ lúc khởi động (<c>boot</c>).</summary>
        [JsonPropertyName("drop")] public Dictionary<string, long>? Drops { get; set; }
    }

    /// <summary><c>node/{node}/link</c> giữ lại: sự thật kết nối hai kênh của một Node.</summary>
    public sealed class UsmsLinkMessage : UsmsUpMessage
    {
        [JsonPropertyName("lan")] public string Lan { get; set; } = UsmsValues.Unknown;
        [JsonPropertyName("lan_at")] public long? LanChangedAt { get; set; }
        [JsonPropertyName("rs485")] public string Rs485 { get; set; } = UsmsValues.Unknown;
        [JsonPropertyName("rs485_at")] public long? Rs485ChangedAt { get; set; }
        [JsonPropertyName("ip")] public string? Ip { get; set; }
        [JsonPropertyName("uid_lan")] public string? UidLan { get; set; }
        [JsonPropertyName("uid_rs485")] public string? UidRs485 { get; set; }
    }

    public sealed class UsmsNodeLinkStats
    {
        [JsonPropertyName("node")] public ushort Node { get; set; }
        [JsonPropertyName("rec")] public int Records { get; set; }
        [JsonPropertyName("both")] public double BothChannels { get; set; }
        [JsonPropertyName("single_other_up")] public double SingleWhileOtherUp { get; set; }
        [JsonPropertyName("gap_ms")] public double MeanGapMs { get; set; }
        [JsonPropertyName("lan_up")] public double LanUp { get; set; }
        [JsonPropertyName("rs485_up")] public double Rs485Up { get; set; }
        [JsonPropertyName("lan_drop")] public int LanDrops { get; set; }
        [JsonPropertyName("rs485_drop")] public int Rs485Drops { get; set; }
        [JsonPropertyName("bad")] public int BadFrames { get; set; }
        [JsonPropertyName("cmd_reply")] public double CommandReply { get; set; }
        [JsonPropertyName("cmd_ms")] public double CommandMs { get; set; }
    }

    /// <summary><c>linkstats</c> mỗi 60 s.</summary>
    public sealed class UsmsLinkStatsMessage : UsmsUpMessage
    {
        [JsonPropertyName("win_s")] public int WindowSeconds { get; set; }
        [JsonPropertyName("nodes")] public List<UsmsNodeLinkStats> Nodes { get; set; } = [];
    }

    /// <summary><c>raw</c>: byte gốc không đổi được theo bảng mã, kèm lý do.</summary>
    public sealed class UsmsRawMessage : UsmsUpMessage
    {
        [JsonPropertyName("node")] public ushort Node { get; set; }
        [JsonPropertyName("ct")] public int? CodeTable { get; set; }
        [JsonPropertyName("reason")] public string Reason { get; set; } = UsmsValues.ReasonUnknownType;
        [JsonPropertyName("bytes")] public byte[] Bytes { get; set; } = [];
    }

    /// <summary><c>join</c>: thiết bị chưa có trong danh sách đã duyệt đang chào Gateway.</summary>
    public sealed class UsmsJoinMessage : UsmsUpMessage
    {
        [JsonPropertyName("pi_uid")] public string PiUid { get; set; } = string.Empty;
        [JsonPropertyName("nh_uid")] public string? NhUid { get; set; }
        [JsonPropertyName("reason")] public int Reason { get; set; } = 1;
        [JsonPropertyName("prev_node")] public ushort? PreviousNode { get; set; }
        [JsonPropertyName("ip")] public string? Ip { get; set; }
        [JsonPropertyName("first")] public long FirstHello { get; set; }
        [JsonPropertyName("hello")] public int HelloCount { get; set; }
    }

    /// <summary>Quyết định của Station về một thiết bị trong <c>registry</c> (Phụ lục A Mục 7).</summary>
    public static class UsmsRegistryStates
    {
        public const string Approved = "approved";
        public const string Rejected = "rejected";
        public const string Revoked = "revoked";
    }

    public sealed class UsmsRegistryItem
    {
        /// <summary>Số hiệu Node; 0 khi thiết bị bị từ chối và chưa từng có số hiệu.</summary>
        [JsonPropertyName("node")] public ushort Node { get; set; }
        [JsonPropertyName("pi_uid")] public string PiUid { get; set; } = string.Empty;
        [JsonPropertyName("nh_uid")] public string? NhUid { get; set; }
        [JsonPropertyName("st")] public string State { get; set; } = UsmsRegistryStates.Approved;
    }

    /// <summary><c>registry</c> chiều xuống, giữ lại: luôn là toàn bộ danh sách của tuyến, <c>rev</c> chỉ tăng.</summary>
    public sealed class UsmsRegistryMessage : UsmsDownMessage
    {
        [JsonPropertyName("rev")] public long Revision { get; set; }
        [JsonPropertyName("items")] public List<UsmsRegistryItem> Items { get; set; } = [];
    }

    /// <summary><c>cmd</c> chiều xuống: Station cấp <c>id</c>, Gateway nhớ 120 s và không giao lại.</summary>
    public sealed class UsmsCommandMessage : UsmsDownMessage
    {
        [JsonPropertyName("id")] public Guid Id { get; set; }

        /// <summary>0 = chính Gateway.</summary>
        [JsonPropertyName("node")] public ushort Node { get; set; }

        [JsonPropertyName("blk")] public string Block { get; set; } = string.Empty;
        [JsonPropertyName("kind")] public string Kind { get; set; } = UsmsValues.KindCommand;
        [JsonPropertyName("op")] public string Op { get; set; } = string.Empty;
        [JsonPropertyName("args")] public JsonObject? Args { get; set; }
        [JsonPropertyName("cfg_ver")] public int? ConfigVersion { get; set; }

        /// <summary>Hạn chót (ms UTC); quá hạn mà chưa giao thì Gateway báo EXPIRED.</summary>
        [JsonPropertyName("until")] public long Until { get; set; }
    }

    /// <summary><c>cmd/state</c>: tiến trình một lệnh tới một trong các trạng thái cuối.</summary>
    public sealed class UsmsCommandStateMessage : UsmsUpMessage
    {
        [JsonPropertyName("id")] public Guid Id { get; set; }
        [JsonPropertyName("st")] public string State { get; set; } = UsmsCommandStates.Sent;
        /// <summary>Số lần đã giao xuống khối đích; null khi bên gửi không báo (với EXPIRED nghĩa là "chưa rõ").</summary>
        [JsonPropertyName("att")] public int? Attempts { get; set; }
        [JsonPropertyName("code")] public int? Code { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
        [JsonPropertyName("result")] public JsonNode? Result { get; set; }
        [JsonPropertyName("cfg_ver")] public int? ConfigVersion { get; set; }
        [JsonPropertyName("lat_ms")] public long? LatencyMs { get; set; }
        [JsonPropertyName("ch")] public string? Channel { get; set; }

        /// <summary>Phản hồi tới sau khi đã báo TIMEOUT; không đổi kết cục.</summary>
        [JsonPropertyName("late")] public bool Late { get; set; }
    }

    /// <summary>Cấu hình JSON dùng chung: khoá ngắn tường minh, bỏ khoá null, bỏ qua khoá lạ.</summary>
    public static class UsmsJson
    {
        /// <summary>Giá trị User Property <c>ct</c> của MQTT v5, để sau này phân biệt mã hoá (Mục 5.3).</summary>
        public const string ContentTypeProperty = "ct";
        public const string ContentTypeJson = "json";

        public static readonly JsonSerializerOptions Options = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
        };

        public static byte[] Serialize<T>(T message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

        public static bool TryDeserialize<T>(ReadOnlySpan<byte> payload, out T? message, out string? error) where T : class
        {
            try
            {
                message = JsonSerializer.Deserialize<T>(payload, Options);
                error = message is null ? "empty payload" : null;
                return message is not null;
            }
            catch (JsonException ex)
            {
                message = null;
                error = ex.Message;
                return false;
            }
        }

        public static long ToMillis(DateTimeOffset at) => at.ToUnixTimeMilliseconds();

        public static DateTimeOffset FromMillis(long millis) => DateTimeOffset.FromUnixTimeMilliseconds(millis);
    }
}
