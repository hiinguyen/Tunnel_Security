using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Station.Models;
using Station.Services;

namespace Station.ServicesV2
{
    /// <summary>
    /// IDataService implementation kết nối BackendV2 (REST /api/Node,/api/Sensor,/api/Camera
    /// + SignalR /hubs/sensors). Thay thế hoàn toàn RealDataService (Backend v1) theo quyết
    /// định kiến trúc — xem DataServiceLocator.
    ///
    /// Ghi chú giới hạn đã biết:
    /// - Node không có mã tuyến của bản đồ và không thuộc tuyến nào trên backend được gom vào
    ///   1 TunnelLine mặc định (<see cref="DefaultLineId"/>).
    /// - BackendV2 chưa có luồng device-join (JOIN_REQUEST) như Backend v1 — các API
    ///   GetPendingJoinRequestsAsync/ApproveJoinRequestAsync/RejectJoinRequestAsync luôn
    ///   trả về rỗng/false, event NewJoinRequest không bao giờ raise.
    /// </summary>
    public partial class DataService : IDataService, IClipCaptureClient, IAsyncDisposable
    {
        private const string DefaultLineId = "LINE-DEFAULT";
        private const string DefaultLineName = "Tất cả node";
        private static readonly TimeSpan LoginRejectedCooldown = TimeSpan.FromMinutes(15);

        private readonly string _baseUrl;
        private readonly ApiClient _apiClient;
        private readonly HubClient _hubClient;
        private readonly DispatcherQueue? _dispatcherQueue;

        // Replaced as a whole (never mutated in place) because the hub callback thread reads it
        // while the topology load runs on another thread-pool thread.
        private volatile Dictionary<string, SimulatedSensor> _sensorMap = new();

        // Start() is reachable from several places (App launch, every Live Video page); the
        // initialization must run only once or hub handlers and topology loads pile up.
        private int _started;
        private DateTimeOffset _loginBlockedUntil;

        // Startup load (thread pool, with retries) and the reload after registering a device can
        // overlap; serialize them so an older snapshot never overwrites a newer one.
        private readonly SemaphoreSlim _topologyLock = new(1, 1);

        private List<SimulatedSensor> _sensors = new();
        private List<SimulatedCamera> _cameras = new();
        private List<TunnelNode> _nodes = new();
        private List<TunnelLine> _lines = new();

        public IReadOnlyList<SimulatedSensor> Sensors => _sensors;
        public IReadOnlyList<SimulatedCamera> Cameras => _cameras;
        public IReadOnlyList<TunnelNode> Nodes => _nodes;
        public IReadOnlyList<TunnelLine> Lines => _lines;
        public ObservableCollection<Alert> ActiveAlerts { get; } = new();
        public ObservableCollection<Alert> AlertHistory { get; } = new();

        public event EventHandler<SensorTickEventArgs>? SensorTick;
        public event EventHandler<AlertGeneratedEventArgs>? AlertGenerated;
        public event EventHandler? TopologyLoaded;
#pragma warning disable CS0067 // BackendV2 chưa hỗ trợ device-join flow — event không bao giờ raise.
        public event EventHandler<JoinRequestNotification>? NewJoinRequest;
#pragma warning restore CS0067

        public DataService()
        {
            _baseUrl = Environment.GetEnvironmentVariable("BACKENDV2_BASE_URL") ?? "http://localhost:5080";
            _apiClient = new ApiClient(_baseUrl) { ReauthenticateAsync = AuthenticateAsync };
            Station.Controls.CameraVideoControl.StreamTokenProvider = GetStreamTokenAsync;
            _hubClient = new HubClient(_baseUrl, _apiClient.GetValidAccessTokenAsync);
            _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        }

        public void Start()
        {
            if (System.Threading.Interlocked.Exchange(ref _started, 1) != 0) return;
            _ = Task.Run(ConnectHubAsync);
        }

        public void Stop()
        {
            _ = _hubClient.DisposeAsync().AsTask();
            System.Threading.Interlocked.Exchange(ref _started, 0);
        }

        // TODO: chuyển sang màn hình đăng nhập thực sự khi có UI — tạm thời đọc credential
        // từ biến môi trường, mặc định khớp tài khoản admin BackendV2 seed sẵn lúc khởi động
        // (xem BackendV2/Data/AuthSeeder.cs + appsettings "Auth:BootstrapAdminPassword").
        private async Task AuthenticateAsync()
        {
            var username = Environment.GetEnvironmentVariable("BACKENDV2_USERNAME") ?? "admin";
            var password = Environment.GetEnvironmentVariable("BACKENDV2_PASSWORD") ?? "ChangeMe123!";

            // Backend khoá tài khoản sau vài lần sai mật khẩu; hub thử nối lại liên tục nên phải tự ngừng đăng nhập.
            if (DateTimeOffset.UtcNow < _loginBlockedUntil)
                throw new InvalidOperationException("BackendV2 đã từ chối tài khoản cấu hình; tạm ngừng đăng nhập lại.");

            try
            {
                await _apiClient.LoginAsync(username, password);
            }
            catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode is { } code && (int)code is >= 400 and < 500)
            {
                _loginBlockedUntil = DateTimeOffset.UtcNow + LoginRejectedCooldown;
                throw;
            }
        }

        private async Task LoadTopologyAsync()
        {
            await _topologyLock.WaitAsync();
            try
            {
                await LoadTopologyCoreAsync();
            }
            finally
            {
                _topologyLock.Release();
            }
        }

        private async Task LoadTopologyCoreAsync()
        {
            var nodeDtos = await _apiClient.GetNodesAsync();
            var sensorDtos = await _apiClient.GetSensorsAsync();
            var cameraDtos = await _apiClient.GetCamerasAsync();
            var lineNames = await LoadDeviceStatusesAsync(nodeDtos);

            // Trạm hub không có cảm biến/camera nên không đưa vào danh sách node giám sát (giống mock).
            var nodes = nodeDtos.Where(n => !n.IsHub).Select(n =>
            {
                var (lineId, lineName) = ResolveLine(n.Code, n.LineId, lineNames);
                return new TunnelNode
                {
                    NodeId = n.Id,
                    NodeName = n.Name,
                    LineId = lineId,
                    LineName = lineName
                };
            }).ToList();

            var nodeIndex = nodes.ToDictionary(n => n.NodeId, StringComparer.OrdinalIgnoreCase);

            var sensors = sensorDtos.Select(s => MapSensor(s, nodeIndex)).ToList();
            var cameras = cameraDtos.Select(c => MapCamera(c, nodeIndex)).ToList();

            _nodes = nodes;
            _lines = nodes
                .GroupBy(n => (n.LineId, n.LineName))
                .Select(g => new TunnelLine
                {
                    LineId = g.Key.LineId,
                    LineName = g.Key.LineName,
                    Nodes = g.ToList()
                })
                .ToList();
            _sensors = sensors;
            _cameras = cameras;
            _lineNames = lineNames;
            _disabledSensorIds = sensorDtos.Where(s => !s.IsEnabled).Select(s => s.Id).ToHashSet();

            var sensorMap = new Dictionary<string, SimulatedSensor>();
            foreach (var sensor in sensors)
            {
                // Tải lại topology không được làm mất số đo mới nhất đang hiển thị.
                if (_sensorMap.TryGetValue(sensor.SensorId, out var known)) sensor.CurrentValue = known.CurrentValue;
                sensorMap[sensor.SensorId] = sensor;
            }
            _sensorMap = sensorMap;
            ApplyDeviceStatuses();

            System.Diagnostics.Debug.WriteLine(
                $"[DataService] Loaded {nodes.Count} nodes, {sensors.Count} sensors, {cameras.Count} cameras from BackendV2");
        }

        // Tuyến suy ra từ tiền tố mã node (DC-01, KM-03...) theo cùng bảng tuyến với bản đồ dashboard (nodes.json)
        // và MockDataService; node không mang mã bản đồ thì dùng tuyến của backend.
        private static readonly Dictionary<string, (string Id, string Name)> LinesByCodePrefix =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["DC"]  = ("LINE-DC",  "Tuyến Đội Cấn"),
                ["KM"]  = ("LINE-KM",  "Tuyến Kim Mã"),
                ["HHT"] = ("LINE-HHT", "Tuyến Hoàng Hoa Thám"),
                ["PDP"] = ("LINE-PDP", "Tuyến Phan Đình Phùng")
            };

        private static (string Id, string Name) ResolveLine(
            string? nodeCode, int? backendLineId, IReadOnlyDictionary<int, string> lineNames)
        {
            var prefix = nodeCode?.Split('-')[0];
            if (prefix != null && LinesByCodePrefix.TryGetValue(prefix, out var line)) return line;

            return backendLineId is { } id ? BackendLine(id, lineNames) : (DefaultLineId, DefaultLineName);
        }

        private static (string Id, string Name) BackendLine(int lineId, IReadOnlyDictionary<int, string> lineNames) =>
            ($"L{lineId}", lineNames.TryGetValue(lineId, out var name) ? name : $"Tuyến {lineId}");

        private static SimulatedSensor MapSensor(SensorDto s, Dictionary<string, TunnelNode> nodeIndex)
        {
            nodeIndex.TryGetValue(s.NodeId, out var node);
            var warn = s.WarningThreshold ?? 30.0;
            var crit = s.CriticalThreshold ?? 50.0;

            return new SimulatedSensor
            {
                SensorId = s.Id,
                SensorName = s.Name,
                Unit = s.Unit,
                NodeId = s.NodeId,
                NodeName = node?.NodeName ?? s.NodeId,
                LineId = node?.LineId ?? DefaultLineId,
                LineName = node?.LineName ?? DefaultLineName,
                Location = node?.NodeName ?? s.NodeId,
                Category = MapCategory(s.Type),
                CurrentValue = s.CurrentValue ?? warn * 0.5,
                NominalValue = warn * 0.5,
                WarnThreshold = warn,
                CriticalThreshold = crit,
                DriftSpeed = (crit - warn) * 0.1,
                AbsoluteMin = 0,
                AbsoluteMax = crit * 1.5,
                MinNormal = 0,
                MaxNormal = warn,
                IsOnline = false // ApplyDeviceStatuses đặt theo trạng thái node.
            };
        }

        // BackendV2.Models.SensorType: 0=Radar,1=Vibration,2=SmokeFire,3=Temperature,
        // 4=Humidity,5=Gas,6=Pressure,7=WaterLevel,8=Motion,9=Light — không có tương ứng 1-1 cho
        // SmokeFire/Gas/Pressure trong AlertCategory nên gộp vào Other.
        private static AlertCategory MapCategory(int sensorType) => sensorType switch
        {
            0 => AlertCategory.Radar,
            1 => AlertCategory.Accelerometer,
            3 => AlertCategory.Temperature,
            4 => AlertCategory.Humidity,
            7 => AlertCategory.WaterLevel,
            8 => AlertCategory.Infrared,
            9 => AlertCategory.Light,
            _ => AlertCategory.Other
        };

        private SimulatedCamera MapCamera(CameraDto c, Dictionary<string, TunnelNode> nodeIndex)
        {
            nodeIndex.TryGetValue(c.NodeId, out var node);

            return new SimulatedCamera
            {
                CameraId = c.Id,
                CameraName = c.CameraName,
                Location = node?.NodeName ?? c.NodeId,
                NodeId = c.NodeId,
                NodeName = node?.NodeName ?? c.NodeId,
                LineId = node?.LineId ?? DefaultLineId,
                LineName = node?.LineName ?? DefaultLineName,
                StreamUrl = ToAbsoluteStreamUrl(c.StreamUrl),
                Description = c.Description,
                Resolution = c.Resolution,
                Fps = c.Fps,
                Codec = c.Codec,
                IrEnabled = c.IrEnabled,
                HdrEnabled = c.HdrEnabled,
                IsRecording = c.IsRecording,
                LastFrameTime = c.LastFrameTime,
                // Backend không cập nhật Camera.Status theo thực tế nên camera theo trạng thái node chứa nó.
                IsOnline = _statusBoard.IsOnline(c.NodeId)
            };
        }

        /// <summary>
        /// Token chỉ được gửi tới luồng camera của chính BackendV2 đang dùng, cùng mức mã hóa, không bao giờ tới địa chỉ khác trong CSDL.
        /// </summary>
        private async Task<string?> GetStreamTokenAsync(Uri stream)
        {
            var backend = new Uri(_baseUrl);
            var isOwnStream = stream.Scheme == (backend.Scheme == Uri.UriSchemeHttps ? "wss" : "ws")
                              && string.Equals(stream.Authority, backend.Authority, StringComparison.OrdinalIgnoreCase)
                              && stream.AbsolutePath.StartsWith("/ws/camera/", StringComparison.Ordinal);
            return isOwnStream ? await _apiClient.GetValidAccessTokenAsync() : null;
        }

        /// <summary>BackendV2 lưu đường dẫn WS tương đối để không phụ thuộc địa chỉ PC; ghép với địa chỉ API đang dùng.</summary>
        private string? ToAbsoluteStreamUrl(string? streamUrl)
        {
            if (string.IsNullOrWhiteSpace(streamUrl)) return null;
            if (!streamUrl.StartsWith('/')) return streamUrl;
            var api = new Uri(_baseUrl);
            var scheme = api.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
            return $"{scheme}://{api.Authority}{streamUrl}";
        }

        private async Task ConnectHubAsync()
        {
            // Unsubscribe first so a reconnect (Stop then Start) never leaves duplicate handlers.
            UnsubscribeHub();
            _hubClient.ReadingReceived += OnReadingReceived;
            _hubClient.ConnectionChanged += OnConnectionChanged;
            _hubClient.AlertChanged += OnBackendAlertChanged;
            _hubClient.NodeChanged += OnNodeChanged;
            _hubClient.NodeJoined += OnNodeJoined;

            try
            {
                await _hubClient.ConnectAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DataService] Hub connect failed: {ex.Message}");
            }
        }

        private void UnsubscribeHub()
        {
            _hubClient.ReadingReceived -= OnReadingReceived;
            _hubClient.ConnectionChanged -= OnConnectionChanged;
            _hubClient.AlertChanged -= OnBackendAlertChanged;
            _hubClient.NodeChanged -= OnNodeChanged;
            _hubClient.NodeJoined -= OnNodeJoined;
        }

        private void OnReadingReceived(object? sender, ReadingDto reading)
        {
            if (!_sensorMap.TryGetValue(reading.SensorId, out var sensor))
            {
                OnUnknownSensor(reading.SensorId);
                return;
            }

            sensor.CurrentValue = reading.Value;

            var isAnomaly = sensor.CurrentLevel is SensorAlertLevel.Warning or SensorAlertLevel.Critical;
            var args = new SensorTickEventArgs
            {
                Sensor = sensor,
                NewValue = reading.Value,
                Timestamp = new DateTimeOffset(reading.Timestamp, TimeSpan.Zero),
                IsAnomaly = isAnomaly
            };

            RunOnUi(() => SensorTick?.Invoke(this, args));
        }

        public Task<IReadOnlyList<JoinRequestNotification>> GetPendingJoinRequestsAsync()
            => Task.FromResult<IReadOnlyList<JoinRequestNotification>>(Array.Empty<JoinRequestNotification>());

        public Task<bool> ApproveJoinRequestAsync(int requestId, byte nodeByteId)
        {
            System.Diagnostics.Debug.WriteLine(
                "[DataService] ApproveJoinRequestAsync: BackendV2 chưa hỗ trợ device-join flow.");
            return Task.FromResult(false);
        }

        public Task<bool> RejectJoinRequestAsync(int requestId, string? reason = null)
        {
            System.Diagnostics.Debug.WriteLine(
                "[DataService] RejectJoinRequestAsync: BackendV2 chưa hỗ trợ device-join flow.");
            return Task.FromResult(false);
        }

        public IClipCaptureClient ClipCapture => this;

        public Task<ClipOverviewDto> GetClipOverviewAsync(CancellationToken cancellationToken = default)
            => _apiClient.GetClipOverviewAsync(cancellationToken);

        public Task<ClipOverviewDto> SaveClipSettingsAsync(ClipSettingsDto settings, CancellationToken cancellationToken = default)
            => _apiClient.SaveClipSettingsAsync(settings, cancellationToken);

        public Task RunClipCaptureNowAsync(CancellationToken cancellationToken = default)
            => _apiClient.RunClipCaptureNowAsync(cancellationToken);

        public async Task<PiCameraRegistrationResult> RegisterPiCameraAsync(
            PiCameraRegistration registration, CancellationToken cancellationToken = default)
        {
            var node = new NodeCreateRequest(
                Id: registration.NodeId,
                Code: registration.NodeId,
                Name: registration.DeviceName,
                Description: "Raspberry Pi camera",
                IpAddress: registration.IpAddress,
                CameraId: registration.CameraId,
                Status: 0); // NodeStatus.Online

            var camera = new CameraCreateRequest(
                Id: registration.CameraId,
                Name: PiCameraSetup.CameraNameFor(registration.DeviceName),
                Description: $"Raspberry Pi {registration.IpAddress}",
                NodeId: registration.NodeId,
                StreamUrl: $"/ws/camera/{registration.CameraId}/view",
                Protocol: 2, // CameraProtocol.WebSocket
                Status: 0,   // CameraStatus.Online
                Resolution: PiCameraSetup.Resolution,
                Fps: PiCameraSetup.Fps,
                Codec: "MJPEG");

            await _apiClient.CreateNodeAsync(node, cancellationToken);
            try
            {
                await _apiClient.CreateCameraAsync(camera, cancellationToken);
            }
            catch
            {
                // Không để lại node không có camera trong DB.
                try { await _apiClient.DeleteNodeAsync(node.Id, CancellationToken.None); }
                catch (Exception cleanupEx)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[DataService] Không xoá được node {node.Id} sau khi tạo camera lỗi: {cleanupEx.Message}");
                }
                throw;
            }

            // Node + camera are committed from here on: a failed reload must not report the
            // registration as failed (a retry would hit duplicate keys).
            try
            {
                await LoadTopologyAsync();
                RunOnUi(() => TopologyLoaded?.Invoke(this, EventArgs.Empty));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[DataService] Đã tạo {registration.CameraId} nhưng tải lại topology lỗi: {ex.Message}");
            }

            var registered = _cameras.FirstOrDefault(c => c.CameraId == registration.CameraId)
                ?? MapCamera(new CameraDto
                {
                    Id = camera.Id,
                    CameraName = camera.Name,
                    NodeId = camera.NodeId,
                    StreamUrl = camera.StreamUrl,
                    Description = camera.Description,
                    Resolution = camera.Resolution ?? string.Empty,
                    Fps = camera.Fps,
                    Codec = camera.Codec ?? string.Empty
                }, new Dictionary<string, TunnelNode>());

            var ingestBase = PiCameraSetup.BackendWebSocketBaseFor(new Uri(_baseUrl), registration.IpAddress);
            return new PiCameraRegistrationResult(
                registered, PiCameraSetup.PublishCommand(ingestBase, registration.CameraId));
        }

        public async ValueTask DisposeAsync()
        {
            Stop();
            await _hubClient.DisposeAsync();
        }
    }
}
