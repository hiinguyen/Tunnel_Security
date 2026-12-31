using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Station.Models;

namespace Station.ServicesV2
{
    /// <summary>
    /// Phần "sống" của DataService: cảnh báo và trạng thái thiết bị do BackendV2 quyết định. Mỗi lần nối được hub thì tải
    /// ảnh chụp qua REST, sau đó áp từng sự kiện SignalR lên trên.
    /// </summary>
    public partial class DataService
    {
        private const int NodeStatusOnline = 0; // BackendV2.Models.NodeStatus.Online
        private static readonly TimeSpan NewDeviceSyncDelay = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan FailedSyncRetryDelay = TimeSpan.FromSeconds(10);

        private readonly AlertBook _alertBook = new();
        private readonly DeviceStatusBoard _statusBoard = new();

        // Cảm biến gửi số đo nhưng chưa có trong topology: mỗi id chỉ gây tải lại một lần cho mỗi lần kết nối.
        private readonly ConcurrentDictionary<string, bool> _unknownSensorIds = new();

        private volatile IReadOnlyDictionary<int, string> _lineNames = new Dictionary<int, string>();
        private volatile HashSet<string> _disabledSensorIds = new();
        private int _syncQueued;

        public event EventHandler? AlertsUpdated;
        public event EventHandler? DeviceStatusChanged;

        public bool IsConnected => _hubClient.IsConnected;

        public async Task AcknowledgeAlertAsync(string alertId, CancellationToken cancellationToken = default) =>
            await ApplyAlertActionAsync(await _apiClient.AcknowledgeAlertAsync(Guid.Parse(alertId), cancellationToken));

        public async Task ResolveAlertAsync(string alertId, CancellationToken cancellationToken = default) =>
            await ApplyAlertActionAsync(await _apiClient.ResolveAlertAsync(Guid.Parse(alertId), cancellationToken));

        public Task RefreshAlertsAsync(CancellationToken cancellationToken = default) => LoadAlertsAsync();

        // null: cảnh báo đã kết thúc trên backend trước khi thao tác tới nơi, chỉ cần lấy lại danh sách đúng.
        private Task ApplyAlertActionAsync(BackendAlertDto? updated)
        {
            if (updated == null) return LoadAlertsAsync();

            PublishAlerts(_alertBook.Apply(updated));
            return Task.CompletedTask;
        }

        private void OnConnectionChanged(object? sender, bool connected)
        {
            System.Diagnostics.Debug.WriteLine($"[DataService] Hub connected: {connected}");
            var changed = _statusBoard.SetConnected(connected);
            if (connected)
            {
                _unknownSensorIds.Clear();
                RequestSync(TimeSpan.Zero);
            }
            else if (changed)
            {
                PublishDeviceStatuses();
            }
        }

        private void OnBackendAlertChanged(object? sender, BackendAlertDto alert) => PublishAlerts(_alertBook.Apply(alert));

        private void OnNodeChanged(object? sender, NodeChangedDto change)
        {
            if (_statusBoard.Apply(change.NodeId, change.State)) PublishDeviceStatuses();
        }

        private void OnNodeJoined(object? sender, EventArgs e) => RequestSync(NewDeviceSyncDelay);

        private void OnUnknownSensor(string sensorId)
        {
            if (_unknownSensorIds.TryAdd(sensorId, true)) RequestSync(NewDeviceSyncDelay);
        }

        /// <summary>Tải lại topology, trạng thái và cảnh báo. Các yêu cầu đến trong lúc chờ được gộp làm một.</summary>
        private void RequestSync(TimeSpan delay)
        {
            if (Interlocked.Exchange(ref _syncQueued, 1) != 0) return;

            _ = Task.Run(async () =>
            {
                await Task.Delay(delay);
                Interlocked.Exchange(ref _syncQueued, 0);
                await SyncAsync();
            });
        }

        private async Task SyncAsync()
        {
            var hasTopology = await TryLoadAsync("topology", async () =>
            {
                await LoadTopologyAsync();
                RunOnUi(() => TopologyLoaded?.Invoke(this, EventArgs.Empty));
            });
            // Topology lỗi không được che cảnh báo đang mở (chỉ thiếu tên thiết bị).
            var hasAlerts = await TryLoadAsync("alerts", LoadAlertsAsync);

            if (!(hasTopology && hasAlerts) && _hubClient.IsConnected) RequestSync(FailedSyncRetryDelay);
        }

        private static async Task<bool> TryLoadAsync(string what, Func<Task> load)
        {
            try
            {
                await load();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DataService] Loading {what} failed: {ex.Message}");
                return false;
            }
        }

        private async Task LoadAlertsAsync()
        {
            var marker = _alertBook.Mark();
            // Lấy danh sách gần đây trước: cảnh báo kết thúc giữa hai lần gọi chỉ thiếu ở lần sau và vẫn được bỏ đúng.
            var recent = await _apiClient.GetRecentAlertsAsync();
            var active = await _apiClient.GetActiveAlertsAsync();
            var activeIds = active.Select(a => a.Id).ToHashSet();
            var ended = recent.Where(a => a.State == BackendAlertDto.StateResolved && !activeIds.Contains(a.Id));

            var change = _alertBook.Resync(marker, active.Concat(ended).ToList());
            // Luôn phát lại: topology vừa tải có thể đổi tên thiết bị trong những cảnh báo không đổi.
            PublishAlerts(change with { HasChanges = true });
        }

        private void PublishAlerts(AlertBookChange change)
        {
            if (!change.HasChanges) return;

            RunOnUi(() =>
            {
                ReplaceAll(ActiveAlerts, _alertBook.Active().Select(ToStationAlert));
                ReplaceAll(AlertHistory, _alertBook.History().Select(ToStationAlert));
                foreach (var raised in change.Raised)
                {
                    AlertGenerated?.Invoke(this, new Station.Services.AlertGeneratedEventArgs { Alert = ToStationAlert(raised) });
                }

                AlertsUpdated?.Invoke(this, EventArgs.Empty);
            });
        }

        private Alert ToStationAlert(BackendAlertDto dto)
        {
            var node = _nodes.FirstOrDefault(n => string.Equals(n.NodeId, dto.NodeId, StringComparison.OrdinalIgnoreCase));
            var sensor = dto.SensorId != null && _sensorMap.TryGetValue(dto.SensorId, out var known) ? known : null;
            var camera = dto.NodeId == null
                ? null
                : _cameras.FirstOrDefault(c => string.Equals(c.NodeId, dto.NodeId, StringComparison.OrdinalIgnoreCase));
            var (lineId, lineName) = node != null
                ? (node.LineId, node.LineName)
                : dto.LineId is { } id ? BackendLine(id, _lineNames) : (DefaultLineId, DefaultLineName);

            return AlertMapper.ToStation(
                dto, new AlertNames(lineId, lineName, node?.NodeName, sensor?.SensorName, sensor?.Unit, camera?.CameraId));
        }

        /// <summary>Nạp trạng thái node vào <see cref="_statusBoard"/>; trả về tên các tuyến.</summary>
        private async Task<IReadOnlyDictionary<int, string>> LoadDeviceStatusesAsync(IReadOnlyCollection<NodeDto> nodes)
        {
            var marker = _statusBoard.Mark();
            var lines = await _apiClient.GetLinesAsync();

            // Node không thuộc Gateway nào (vd camera Pi đăng ký tay) không có tín hiệu sống/chết, dùng trạng thái lưu trong CSDL.
            var statuses = nodes
                .Where(n => n.LineId == null)
                .Select(n => new NodeStatusEntry(n.Id, n.Status == NodeStatusOnline ? Liveness.Online : Liveness.Offline))
                .ToList();
            foreach (var line in lines)
            {
                var lineNodes = await _apiClient.GetLineNodesAsync(line.Id);
                statuses.AddRange(lineNodes.Select(n => new NodeStatusEntry(n.Id, n.State)));
            }

            _statusBoard.Resync(marker, statuses);
            return lines.ToDictionary(l => l.Id, l => l.Name);
        }

        private void PublishDeviceStatuses()
        {
            ApplyDeviceStatuses();
            RunOnUi(() => DeviceStatusChanged?.Invoke(this, EventArgs.Empty));
        }

        private void ApplyDeviceStatuses()
        {
            var disabled = _disabledSensorIds;
            foreach (var node in _nodes) node.IsOnline = _statusBoard.IsOnline(node.NodeId);
            foreach (var camera in _cameras) camera.IsOnline = _statusBoard.IsOnline(camera.NodeId);
            foreach (var sensor in _sensors)
            {
                sensor.IsOnline = !disabled.Contains(sensor.SensorId) && _statusBoard.IsOnline(sensor.NodeId);
            }
        }

        private void RunOnUi(Action action)
        {
            if (_dispatcherQueue == null) action();
            else _dispatcherQueue.TryEnqueue(() => action());
        }

        private static void ReplaceAll(ObservableCollection<Alert> target, IEnumerable<Alert> items)
        {
            target.Clear();
            foreach (var item in items) target.Add(item);
        }
    }
}
