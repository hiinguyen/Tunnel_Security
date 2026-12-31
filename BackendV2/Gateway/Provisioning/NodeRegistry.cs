using System.Text.RegularExpressions;
using BackendV2.Models;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Provisioning;

/// <summary>Mức của một quyết định (Tệp 00 Mục 5.6).</summary>
public enum DecisionLevel
{
    /// <summary>Đã lưu, chưa có trong bản danh sách nào broker nhận.</summary>
    Saved,

    /// <summary>Đã gửi, còn chờ Gateway xác nhận áp.</summary>
    Sent,

    /// <summary>Gateway báo đang áp bản danh sách có quyết định này.</summary>
    Applied
}

/// <summary>Quy tắc thuần của danh sách đã duyệt (Phụ lục A Mục 6, 7), tách khỏi CSDL và MQTT để kiểm thử.</summary>
public static partial class NodeRegistry
{
    public const int ReasonNewDevice = 1;
    public const int ReasonBoardReplaced = 2;
    public const int ReasonRevokedReturns = 3;

    /// <summary>Số lớn hơn mức này không thể do Station cấp; nhận nó sẽ làm <c>rev</c> kế tiếp tràn số.</summary>
    public const long MaxRevision = 1_000_000_000_000;

    /// <summary>Mã phần cứng do hiện trường gửi lên và được đăng lại trong <c>registry</c>, nên chỉ nhận ký tự an toàn.</summary>
    public static bool IsValidUid(string? uid) => uid is not null && UidPattern().IsMatch(uid);

    /// <summary>
    /// Yêu cầu này có cần người duyệt xét không: thiết bị chưa có quyết định, thiết bị đã duyệt nhưng mạch Nhúng khác mã đã duyệt
    /// (thay mạch), hoặc thiết bị đã thu hồi chào lại. Thiết bị bị từ chối chào lại thì giữ nguyên quyết định.
    /// </summary>
    public static bool NeedsDecision(NodeRegistration current, string? requestedNhUid) => current.Decision switch
    {
        RegistrationDecision.None or RegistrationDecision.Revoked => true,
        RegistrationDecision.Approved => !string.IsNullOrEmpty(requestedNhUid)
                                         && requestedNhUid != current.NhUid && requestedNhUid != current.RejectedNhUid,
        _ => false
    };

    /// <summary><c>rev</c> kế tiếp: lớn hơn mọi <c>rev</c> Station biết, kể cả số đọc được ở hiện trường.</summary>
    public static long NextRevision(LineRegistry line) => Math.Max(line.Rev, line.ReportedRev ?? 0) + 1;

    public static DecisionLevel LevelOf(NodeRegistration registration, LineRegistry? line)
    {
        if (line is null || registration.DecisionRev is not { } rev || line.SentRev < rev)
        {
            return DecisionLevel.Saved;
        }

        return line.ReportedRev >= rev ? DecisionLevel.Applied : DecisionLevel.Sent;
    }

    /// <summary>Toàn bộ quyết định của tuyến; thiết bị chưa ai quyết không có mục, nên Gateway còn gửi lại <c>join</c>.</summary>
    public static UsmsRegistryMessage BuildMessage(long rev, IEnumerable<NodeRegistration> registrations, DateTimeOffset now) => new()
    {
        Ts = UsmsJson.ToMillis(now),
        Revision = rev,
        Items = registrations
            .Where(r => r.Decision != RegistrationDecision.None)
            .OrderBy(r => r.NodeByteId ?? 0).ThenBy(r => r.PiUid, StringComparer.Ordinal)
            .Select(r => new UsmsRegistryItem
            {
                Node = (ushort)(r.NodeByteId ?? 0),
                PiUid = r.PiUid,
                NhUid = r.NhUid,
                State = r.Decision switch
                {
                    RegistrationDecision.Approved => UsmsRegistryStates.Approved,
                    RegistrationDecision.Rejected => UsmsRegistryStates.Rejected,
                    _ => UsmsRegistryStates.Revoked
                }
            })
            .ToList()
    };

    [GeneratedRegex(@"^[A-Za-z0-9_.:\-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UidPattern();
}
