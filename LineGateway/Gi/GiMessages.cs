namespace LineGateway.Gi;

public enum LinkChannel { Lan, Rs485 }

public enum LinkState { Up, Down, Unknown }

public enum RecordKind { Measurement, BlockState, Event, EdgeAi }

public enum RecordPriority { Normal, Urgent }

public enum JoinReason { NewDevice = 1, BoardReplaced = 2, RevokedDeviceReturned = 3 }

public enum GiCommandState { Sent, Done, Failed, Rejected, Unreachable, Expired, Interrupted, Timeout }

/// <summary>Chiều lên: truyền thông tuyến giao mỗi bản ghi đúng một lần, đã loại trùng hai kênh.</summary>
public abstract record GiUp(DateTimeOffset ReceivedAt);

/// <summary>Một giá trị thô trong bản ghi: mã loại (loại TLV), chỉ số thiết bị cùng loại, byte giá trị.</summary>
public sealed record GiValue(ushort TypeCode, byte Ordinal, ReadOnlyMemory<byte> Value);

/// <summary>
/// Một lần lấy mẫu của một khối trong một Node. Khác đề xuất Mục 5.1 (mỗi giá trị một bản ghi): ở đây một bản ghi
/// mang mọi giá trị của cùng một lần lấy mẫu, để phần MQTT giữ đúng ngữ nghĩa <c>m</c> của Phụ lục A Mục 5.1
/// mà không phải ghép lại theo mốc thời gian.
/// </summary>
public sealed record GiRecordUp(
    ushort Node,
    string Block,
    RecordKind Kind,
    IReadOnlyList<GiValue> Values,
    LinkChannel FirstChannel,
    RecordPriority Priority,
    DateTimeOffset? SourceTime,
    bool IsBackfill,
    DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

/// <summary>Tiến trình một lệnh đã giao qua <see cref="GiControlDown"/>.</summary>
public sealed record GiCommandResultUp(
    Guid CommandId,
    GiCommandState State,
    int Attempts,
    int? Code,
    string? Reason,
    ReadOnlyMemory<byte>? Result,
    LinkChannel? ReplyChannel,
    bool Late,
    DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

/// <summary>Thiết bị chưa có số hiệu đang chào Gateway.</summary>
public sealed record GiJoinRequestUp(
    string PiUid,
    string? NhUid,
    JoinReason Reason,
    ushort? PreviousNode,
    string? IpAddress,
    DateTimeOffset FirstHello,
    int HelloCount,
    DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

/// <summary>
/// Trả lời thách đố xác thực thiết bị (Kế hoạch Mục 6.2.1: giữ thách đố MAC bằng khoá thiết bị).
/// Cùng <see cref="GiAuthChallengeDown"/>, <see cref="GiAssignNodeDown"/>, <see cref="GiAssignmentResultUp"/> là
/// quy trình gia nhập hiện có; được thay bằng danh sách đã duyệt ở bước B9.
/// </summary>
public sealed record GiAuthResponseUp(string PiUid, uint Mac, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

/// <summary>Node đã nhận (hoặc từ chối) số hiệu được cấp.</summary>
public sealed record GiAssignmentResultUp(string PiUid, ushort Node, bool Accepted, DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

/// <summary>Sự thật kết nối hai kênh của một Node.</summary>
public sealed record GiLinkFactUp(
    ushort Node,
    LinkState Lan,
    LinkState Rs485,
    DateTimeOffset? LanChangedAt,
    DateTimeOffset? Rs485ChangedAt,
    string? IpAddress,
    string? UidSeenOnLan,
    string? UidSeenOnRs485,
    DateTimeOffset ReceivedAt) : GiUp(ReceivedAt);

/// <summary>Chiều xuống: phần MQTT đã kiểm và phân giải theo bảng mã.</summary>
public abstract record GiDown;

/// <summary>Lệnh hoặc cấu hình tới một Node (0 = Gateway); kết quả về qua <see cref="GiCommandResultUp"/>.</summary>
public sealed record GiControlDown(
    Guid CommandId,
    ushort Node,
    string Block,
    bool IsConfig,
    byte OpCode,
    ReadOnlyMemory<byte> Args,
    DateTimeOffset Until,
    int? ConfigVersion) : GiDown;

/// <summary>Lệnh phát cho mọi Node đã gắn của tuyến, không theo dõi kết quả (chỉ dùng cho hợp đồng cũ <c>ts/</c>).</summary>
public sealed record GiBroadcastDown(byte OpCode, ReadOnlyMemory<byte> Args) : GiDown;

public sealed record GiAuthChallengeDown(string PiUid, uint Nonce) : GiDown;

public sealed record GiAssignNodeDown(string PiUid, ushort Node) : GiDown;

/// <summary>Mã phần cứng dạng chuỗi của ID vật lý 32 bit hiện có (một mã, ĐQĐ 10).</summary>
public static class HardwareUid
{
    public static string FromPhysicalId(uint physicalId) => physicalId.ToString("X8");

    public static bool TryParse(string uid, out uint physicalId) =>
        uint.TryParse(uid, System.Globalization.NumberStyles.HexNumber, null, out physicalId) && uid.Length == 8;
}
