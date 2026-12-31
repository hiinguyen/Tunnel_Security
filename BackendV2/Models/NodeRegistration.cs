namespace BackendV2.Models;

/// <summary>Quyết định của người vận hành về một thiết bị xin gia nhập.</summary>
public enum RegistrationDecision
{
    None,
    Approved,
    Rejected,
    Revoked
}

/// <summary>
/// Một thiết bị (theo mã phần cứng <c>pi_uid</c>) trên một tuyến: yêu cầu gia nhập gần nhất và quyết định đang có hiệu lực.
/// Hai việc tách riêng vì thiết bị đã thu hồi hoặc vừa thay mạch vẫn giữ quyết định cũ trong lúc chờ người duyệt xét lại.
/// </summary>
public class NodeRegistration
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int LineId { get; set; }
    public string PiUid { get; set; } = string.Empty;

    /// <summary>Mã mạch Nhúng đi cùng quyết định đang có hiệu lực (giá trị nằm trong <c>registry</c>).</summary>
    public string? NhUid { get; set; }

    /// <summary>Mã mạch Nhúng trong yêu cầu gần nhất; thành <see cref="NhUid"/> khi được duyệt.</summary>
    public string? RequestedNhUid { get; set; }

    /// <summary>Mã mạch Nhúng mà người duyệt đã từ chối cho thiết bị đang được duyệt; xin lại đúng mã này thì không hỏi nữa.</summary>
    public string? RejectedNhUid { get; set; }

    /// <summary>1 thiết bị mới, 2 thay mạch, 3 thiết bị đã thu hồi chào lại.</summary>
    public int JoinReason { get; set; }

    public int? PreviousNode { get; set; }

    /// <summary>IP lúc chào, chỉ để người duyệt tham khảo; không phải định danh.</summary>
    public string? Ip { get; set; }

    public DateTimeOffset FirstHelloAt { get; set; }
    public DateTimeOffset LastRequestAt { get; set; }
    public int HelloCount { get; set; }

    public bool IsAwaitingDecision { get; set; }
    public RegistrationDecision Decision { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecidedBy { get; set; }

    /// <summary><c>rev</c> của lần đăng đầu tiên chứa quyết định; null = quyết định mới chỉ được lưu.</summary>
    public long? DecisionRev { get; set; }

    public short? NodeByteId { get; set; }
    public string? NodeId { get; set; }
}

/// <summary>Trạng thái danh sách đã duyệt của một tuyến.</summary>
public class LineRegistry
{
    public int LineId { get; set; }

    /// <summary><c>rev</c> gần nhất đã cấp; chỉ tăng.</summary>
    public long Rev { get; set; }

    /// <summary><c>rev</c> gần nhất broker đã nhận.</summary>
    public long SentRev { get; set; }

    /// <summary><c>reg_rev</c> gần nhất Gateway báo đang áp; null khi Gateway chưa hỗ trợ báo.</summary>
    public long? ReportedRev { get; set; }

    public DateTimeOffset? ReportedAt { get; set; }

    /// <summary>
    /// Hiện trường đang áp <c>rev</c> lớn hơn mọi <c>rev</c> Station từng cấp (CSDL vừa được phục hồi từ bản cũ):
    /// không đăng gì cho tới khi quản trị viên xác nhận danh sách trong CSDL.
    /// </summary>
    public bool NeedsReconcile { get; set; }
}
