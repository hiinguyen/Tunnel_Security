using System.Collections.Generic;
using System.Linq;
using Station.Models;

namespace Station.ServicesV2
{
    /// <summary>
    /// Hàng đợi cảnh báo chờ người trực xác nhận, suy ra từ danh sách cảnh báo đang mở. Cảnh báo đã xác nhận chỉ quay lại
    /// khi tăng mức (vd Cao lên Khẩn cấp). Không an toàn đa luồng: chỉ gọi từ UI thread.
    /// </summary>
    public sealed class AlertInbox
    {
        // id cảnh báo -> mức độ tại lúc nó được xác nhận.
        private readonly Dictionary<string, AlertSeverity> _acknowledgedAt = new();
        private IReadOnlyList<Alert> _pending = new List<Alert>();

        /// <summary>Mức nghiêm trọng cao trước, cùng mức thì cũ trước.</summary>
        public IReadOnlyList<Alert> Pending => _pending;

        /// <summary>Cập nhật theo danh sách đang mở; trả về các cảnh báo cần báo động (mới vào hàng đợi hoặc vừa tăng mức).</summary>
        public IReadOnlyList<Alert> Sync(IEnumerable<Alert> active)
        {
            var open = active.Where(a => a.State is not (AlertState.Resolved or AlertState.Closed)).ToList();

            foreach (var id in _acknowledgedAt.Keys.Except(open.Select(a => a.Id)).ToList()) _acknowledgedAt.Remove(id);
            foreach (var alert in open.Where(a => a.State != AlertState.Unprocessed)) _acknowledgedAt.TryAdd(alert.Id, alert.Severity);

            var before = _pending.ToDictionary(a => a.Id, a => a.Severity);
            _pending = open.Where(NeedsAttention).OrderByDescending(a => a.Severity).ThenBy(a => a.CreatedAt).ToList();
            return _pending.Where(a => !before.TryGetValue(a.Id, out var known) || a.Severity > known).ToList();
        }

        /// <summary>
        /// Người trực vừa xác nhận: ẩn ngay, không chờ server trả lời. Trả về mức đã xác nhận trước đó (null nếu chưa từng)
        /// để đưa lại cho <see cref="Restore"/> khi server không nhận.
        /// </summary>
        public AlertSeverity? Dismiss(Alert alert)
        {
            AlertSeverity? previous = _acknowledgedAt.TryGetValue(alert.Id, out var known) ? known : null;
            _acknowledgedAt[alert.Id] = alert.Severity;
            _pending = _pending.Where(a => a.Id != alert.Id).ToList();
            return previous;
        }

        /// <summary>Server không nhận xác nhận: lần <see cref="Sync"/> kế tiếp đưa cảnh báo trở lại hàng đợi.</summary>
        public void Restore(string alertId, AlertSeverity? previous)
        {
            if (previous is { } severity) _acknowledgedAt[alertId] = severity;
            else _acknowledgedAt.Remove(alertId);
        }

        private bool NeedsAttention(Alert alert) =>
            alert.Severity > AlertSeverity.Low
            && (!_acknowledgedAt.TryGetValue(alert.Id, out var acknowledged) || alert.Severity > acknowledged);
    }
}
