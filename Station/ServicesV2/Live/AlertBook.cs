using System;
using System.Collections.Generic;
using System.Linq;

namespace Station.ServicesV2
{
    /// <summary>Kết quả một lần cập nhật: có gì đổi không, và cảnh báo nào mới xuất hiện (chưa xử lý xong).</summary>
    public sealed record AlertBookChange(bool HasChanges, IReadOnlyList<BackendAlertDto> Raised);

    /// <summary>
    /// Bản sao cục bộ các cảnh báo của BackendV2, ghép từ hai nguồn đến không theo thứ tự: ảnh chụp REST và sự kiện SignalR.
    /// Trên backend, trạng thái (Open, Acknowledged, Resolved) và mức độ của một cảnh báo chỉ tăng, nên bản tin có
    /// một trong hai thấp hơn bản đang giữ là bản tin cũ. Không so UpdatedAt vì nó trộn đồng hồ thiết bị và đồng hồ server.
    /// </summary>
    public sealed class AlertBook
    {
        private const int DefaultHistoryLimit = 500;

        private sealed record Entry(BackendAlertDto Alert, long Version);

        private readonly object _gate = new();
        private readonly Dictionary<Guid, Entry> _entries = new();
        private readonly int _historyLimit;
        private long _version;

        public AlertBook(int historyLimit = DefaultHistoryLimit) => _historyLimit = historyLimit;

        /// <summary>Lấy trước khi tải ảnh chụp, đưa lại cho <see cref="Resync"/> để biết cảnh báo nào đến trong lúc tải.</summary>
        public long Mark()
        {
            lock (_gate) return _version;
        }

        public AlertBookChange Apply(BackendAlertDto alert)
        {
            lock (_gate)
            {
                var raised = new List<BackendAlertDto>();
                var changed = Merge(alert, raised);
                Trim();
                return new AlertBookChange(changed, raised);
            }
        }

        /// <summary>
        /// Ghép ảnh chụp chứa mọi cảnh báo chưa xong và các cảnh báo gần đây. Cảnh báo đang mở mà ảnh chụp không có
        /// (và không đến sau <paramref name="marker"/>) đã kết thúc trong lúc mất kết nối nên bị bỏ.
        /// </summary>
        public AlertBookChange Resync(long marker, IReadOnlyCollection<BackendAlertDto> snapshot)
        {
            lock (_gate)
            {
                var raised = new List<BackendAlertDto>();
                var changed = false;
                foreach (var alert in snapshot) changed |= Merge(alert, raised);

                var present = snapshot.Select(a => a.Id).ToHashSet();
                var ended = _entries.Values
                    .Where(e => IsActive(e.Alert) && e.Version <= marker && !present.Contains(e.Alert.Id))
                    .Select(e => e.Alert.Id)
                    .ToList();
                foreach (var id in ended) _entries.Remove(id);

                Trim();
                return new AlertBookChange(changed || ended.Count > 0, raised);
            }
        }

        /// <summary>Cảnh báo chưa Resolved, mới nhất trước.</summary>
        public IReadOnlyList<BackendAlertDto> Active() => Sorted(IsActive);

        /// <summary>Mọi cảnh báo đang giữ (kể cả đã Resolved), mới nhất trước.</summary>
        public IReadOnlyList<BackendAlertDto> History() => Sorted(_ => true);

        private bool Merge(BackendAlertDto incoming, List<BackendAlertDto> raised)
        {
            _entries.TryGetValue(incoming.Id, out var known);
            if (known != null)
            {
                var isStale = incoming.State < known.Alert.State || incoming.Severity < known.Alert.Severity;
                if (isStale || incoming == known.Alert) return false;
            }

            _entries[incoming.Id] = new Entry(incoming, ++_version);
            if (known == null && IsActive(incoming)) raised.Add(incoming);
            return true;
        }

        private void Trim()
        {
            var expired = _entries.Values
                .Where(e => !IsActive(e.Alert))
                .OrderByDescending(e => e.Alert.CreatedAt)
                .Skip(_historyLimit)
                .Select(e => e.Alert.Id)
                .ToList();
            foreach (var id in expired) _entries.Remove(id);
        }

        private IReadOnlyList<BackendAlertDto> Sorted(Func<BackendAlertDto, bool> filter)
        {
            lock (_gate)
            {
                return _entries.Values.Select(e => e.Alert).Where(filter).OrderByDescending(a => a.CreatedAt).ToList();
            }
        }

        private static bool IsActive(BackendAlertDto alert) => alert.State != BackendAlertDto.StateResolved;
    }
}
