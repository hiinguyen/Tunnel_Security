using System.Collections.Concurrent;
using System.Text;

namespace BackendV2.Gateway.Ingress;

/// <summary>
/// Tên kết cục của một bản tin hoặc một mục khi qua cửa vào Phần 1 (Phụ lục A Mục 5.5, Tệp 00 Mục 5.1 "không vứt im lặng").
/// <c>accepted</c> tính theo bản tin (đã qua phong bì, kiểm trùng, kiểm Gateway); <c>unapproved_node</c>,
/// <c>unknown_kind</c>, <c>unknown_code</c>, <c>event</c> tính theo mục.
/// </summary>
public static class IngressOutcome
{
    public const string Accepted = "accepted";
    public const string Duplicate = "duplicate";
    public const string VersionMismatch = "version_mismatch";
    public const string MissingKey = "missing_key";
    public const string UnknownKind = "unknown_kind";
    public const string UnapprovedNode = "unapproved_node";

    /// <summary>Dành riêng: Node gắn với IP khác với IP đã duyệt (chưa có dữ kiện IP ở Station nên chưa phát).</summary>
    public const string IpMismatch = "ip_mismatch";

    public const string Undecodable = "undecodable";
    public const string UnknownGateway = "unknown_gateway";
    public const string GatewayMismatch = "gw_mismatch";
    public const string WrongStation = "wrong_station";
    public const string UnknownCode = "unknown_code";
    public const string BadValue = "bad_value";
    public const string Event = "event";
    public const string Join = "join";

    public const string RawOther = "raw:other";

    /// <summary>
    /// <c>raw:{reason}</c>. Lý do do Gateway gửi, nên chỉ ba lý do đã định nghĩa mới có bộ đếm riêng,
    /// còn lại gộp vào <c>raw:other</c> để không ai làm phình số bộ đếm.
    /// </summary>
    public static string Raw(string? reason) => reason switch
    {
        "UNKNOWN_TYPE" or "BAD_FORMAT" or "NO_FORMAT" => $"raw:{reason}",
        _ => RawOther
    };
}

/// <summary>
/// Bộ đếm theo kết cục, an toàn đa luồng, công bố qua API và log mỗi phút khi có thay đổi.
/// Số tên khác nhau bị chặn (<see cref="MaxNames"/>), phần vượt gộp vào <c>other</c>.
/// </summary>
public sealed class IngressCounters
{
    public const int MaxNames = 64;
    private const string Overflow = "other";

    private readonly ConcurrentDictionary<string, long[]> _counters = new();
    private readonly object _summaryGate = new();
    private IReadOnlyDictionary<string, long> _lastSummary = new Dictionary<string, long>();

    public void Increment(string outcome, long by = 1)
    {
        if (!_counters.TryGetValue(outcome, out var cell))
        {
            var name = _counters.Count >= MaxNames ? Overflow : outcome;
            cell = _counters.GetOrAdd(name, _ => new long[1]);
        }

        Interlocked.Add(ref cell[0], by);
    }

    public long Get(string outcome) => _counters.TryGetValue(outcome, out var cell) ? Interlocked.Read(ref cell[0]) : 0;

    public IReadOnlyDictionary<string, long> Snapshot() =>
        _counters.OrderBy(c => c.Key, StringComparer.Ordinal)
            .ToDictionary(c => c.Key, c => Interlocked.Read(ref c.Value[0]));

    /// <summary>Một dòng tóm tắt nếu có bộ đếm đổi từ lần lấy trước, ngược lại null. Mỗi lần gọi coi như đã báo.</summary>
    public string? TakeSummaryIfChanged()
    {
        var now = Snapshot();
        lock (_summaryGate)
        {
            if (now.Count == _lastSummary.Count && now.All(p => _lastSummary.TryGetValue(p.Key, out var v) && v == p.Value))
            {
                return null;
            }

            _lastSummary = now;
        }

        var text = new StringBuilder();
        foreach (var (name, value) in now)
        {
            text.Append(text.Length == 0 ? "" : " ").Append(name).Append('=').Append(value);
        }

        return text.ToString();
    }
}
