using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Timers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI;
using Station.Models;
using Station.Services;
using Station.Services.Recording;

namespace Station.ViewModels
{
    public partial class LiveVideoViewModel : ObservableObject, IDisposable
    {
        // Set when the hosting window closes. WinUI does not raise Unloaded for a closed Window,
        // so the page calls Dispose() explicitly; every deferred callback checks this flag.
        private volatile bool _isDisposed;
        private readonly DispatcherQueue _dispatcherQueue;
        private readonly Timer _blinkTimer;
        private bool _blinkState = true;
        private readonly IDataService _mockData = DataServiceLocator.Current;
        private readonly RecordingService _recordings = RecordingService.Instance;
        private readonly DispatcherQueueTimer _recordingClock;

        // Current layout
        [ObservableProperty]
        private CameraGridLayout _currentLayout = CameraGridLayout.TwoByTwo;

        [ObservableProperty]
        private int _gridColumns = 2;

        [ObservableProperty]
        private int _gridRows = 2;

        // Camera streams
        public ObservableCollection<CameraStreamViewModel> CameraStreams { get; } = new();

        // Fixed display slots (count = GridColumns * GridRows). Cameras are assigned
        // to a slot by dragging them from the sidebar list; a slot with no camera
        // renders as an empty drop target.
        public ObservableCollection<CameraSlotViewModel> Slots { get; } = new();

        private bool _slotsInitialized = false;

        [ObservableProperty]
        private bool _hasEmptySlots = true;

        // Raised after Slots is cleared and rebuilt (layout change) so the view can
        // re-subscribe to the new slot instances and reposition their grid containers.
        public event Action? SlotsRebuilt;

        // Statistics
        [ObservableProperty]
        private int _activeCameras = 0;

        [ObservableProperty]
        private int _totalCameras = 0;

        [ObservableProperty]
        private string _selectedLayoutText = "2×2 (4 cameras)";

        // Alert state
        [ObservableProperty]
        private bool _hasActiveAlerts = false;

        [ObservableProperty]
        private int _activeAlertCount = 0;

        [ObservableProperty]
        private bool _alertBannerHighlight = true;

        // Event for requesting dialog display (raised to View)
        public event Action<CameraStreamViewModel>? AlertDialogRequested;

        public LiveVideoViewModel()
        {
            _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
            LoadCameraStreams();
            ChangeLayout(CameraGridLayout.TwoByTwo);

            // Blink timer: 600ms toggle for alert border animation
            _blinkTimer = new Timer(600);
            _blinkTimer.Elapsed += OnBlinkTick;
            _blinkTimer.AutoReset = true;
            _blinkTimer.Start();

            AlertNotificationService.Instance.PendingChanged += OnPendingAlertsChanged;
            // With DATA_SOURCE=api, the camera list comes from BackendV2 asynchronously —
            // the initial LoadCameraStreams() above runs before that fetch completes, so we
            // must reload once TopologyLoaded fires (same pattern as DevicesViewModel).
            _mockData.TopologyLoaded += OnTopologyLoaded;
            _mockData.DeviceStatusChanged += OnDeviceStatusChanged;
            _mockData.Start();

            // Phiên ghi sống ở RecordingService (không gắn với trang): chỉ theo dõi để hiện trạng thái.
            _recordingClock = _dispatcherQueue.CreateTimer();
            _recordingClock.Interval = TimeSpan.FromSeconds(1);
            _recordingClock.Tick += (_, _) => RefreshRecordingBadges();
            _recordings.StatusChanged += OnRecordingStatusChanged;
            RefreshRecordingBadges();
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            _blinkTimer.Stop();
            _blinkTimer.Elapsed -= OnBlinkTick;
            _blinkTimer.Dispose();

            AlertNotificationService.Instance.PendingChanged -= OnPendingAlertsChanged;
            _mockData.TopologyLoaded -= OnTopologyLoaded;
            _mockData.DeviceStatusChanged -= OnDeviceStatusChanged;

            _recordingClock.Stop();
            _recordings.StatusChanged -= OnRecordingStatusChanged;
        }

        private void OnTopologyLoaded(object? sender, EventArgs e)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isDisposed) return;
                var known = CameraStreams.Select(c => c.CameraId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                LoadCameraStreams();
                ChangeLayout((int)CurrentLayout);
                // Camera mới (vd thiết bị Pi vừa thêm) tự vào ô trống thay vì phải kéo thả. Tải lại topology mà không có
                // camera mới thì giữ nguyên các ô người trực đã bỏ trống.
                if (CameraStreams.Any(c => !known.Contains(c.CameraId))) AutoFillEmptySlots();
                RefreshHasEmptySlots();
                UpdateActiveCameras();
            });
        }

        private void OnDeviceStatusChanged(object? sender, EventArgs e)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isDisposed) return;
                foreach (var stream in CameraStreams)
                {
                    var camera = _mockData.Cameras.FirstOrDefault(c => c.CameraId == stream.CameraId);
                    if (camera != null) stream.IsOnline = camera.IsOnline;
                }

                UpdateActiveCameras();
            });
        }

        private void OnPendingAlertsChanged(object? sender, EventArgs e)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (!_isDisposed) SyncCameraAlerts();
            });
        }

        /// <summary>Mỗi camera nháy theo cảnh báo chờ xác nhận nặng nhất tại node của nó; hết cảnh báo thì tắt.</summary>
        private void SyncCameraAlerts()
        {
            var pending = AlertNotificationService.Instance.Pending; // Mức cao trước.
            foreach (var camera in CameraStreams)
            {
                var alert = pending.FirstOrDefault(a => a.CameraId == camera.CameraId);
                if (alert == null)
                {
                    if (camera.HasAlert) camera.DismissAlert();
                }
                else if (!camera.HasAlert || camera.PendingAlert?.Id != alert.Id || camera.AlertSeverityLevel != alert.Severity)
                {
                    camera.TriggerAlert(alert);
                }
            }

            RefreshAlertStats();
        }

        private void OnBlinkTick(object? sender, ElapsedEventArgs e)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isDisposed || !HasActiveAlerts) return;
                _blinkState = !_blinkState;
                AlertBannerHighlight = _blinkState;
                foreach (var cam in CameraStreams.Where(c => c.HasAlert))
                    cam.AlertBorderOpacity = _blinkState ? 1.0 : 0.15;
            });
        }

        private void RefreshAlertStats()
        {
            ActiveAlertCount = CameraStreams.Count(c => c.HasAlert);
            HasActiveAlerts = ActiveAlertCount > 0;
        }

        private void LoadCameraStreams()
        {
            // A topology reload (e.g. after registering a Pi camera) keeps the existing view model of
            // every camera that is still there, so its alert state survives and its video control
            // does not reconnect; only added/removed cameras change.
            var existing = CameraStreams.ToDictionary(c => c.CameraId, StringComparer.OrdinalIgnoreCase);
            CameraStreams.Clear();

            var apiBaseUrl = Environment.GetEnvironmentVariable("BACKEND_BASE_URL") ?? "http://localhost:5280";
            int camIdx = 0;
            foreach (var simCam in _mockData.Cameras)
            {
                int idx = ++camIdx;
                var name = string.IsNullOrWhiteSpace(simCam.CameraName) ? simCam.NodeName : simCam.CameraName;
                var streamUrl = simCam.StreamUrl ?? $"{apiBaseUrl}/api/cameras/{simCam.CameraId}/stream";

                if (existing.TryGetValue(simCam.CameraId, out var kept))
                {
                    kept.CameraName = name;
                    kept.StreamUrl = streamUrl;
                    kept.IsOnline = simCam.IsOnline;
                    CameraStreams.Add(kept);
                    continue;
                }

                var camera = new CameraStreamViewModel
                {
                    CameraId = simCam.CameraId,
                    CameraName = name,
                    StreamUrl = streamUrl,
                    Resolution = "320×240",
                    IrStatus = "ON",
                    HdrStatus = "AUTO",
                    IsOnline = simCam.IsOnline,
                    Fps = 30,
                    Bitrate = 2.5
                };
                camera.ApplyRecordingStatus(_recordings.GetStatus(camera.CameraId));
                CameraStreams.Add(camera);
            }

            TotalCameras = CameraStreams.Count;
            UpdateActiveCameras();
            SyncCameraAlerts();
        }

        public void UpdateActiveCameras()
        {
            ActiveCameras = CameraStreams.Count(c => c.IsOnline);
        }

        [RelayCommand]
        private void ShowAlertVideo(CameraStreamViewModel? camera)
        {
            if (camera == null || !camera.HasAlert) return;
            AlertDialogRequested?.Invoke(camera);
        }

        [RelayCommand]
        private void ShowMostCriticalAlert()
        {
            var critical = CameraStreams
                .Where(c => c.HasAlert)
                .OrderByDescending(c => (int)c.AlertSeverityLevel)
                .FirstOrDefault();
            if (critical != null)
                AlertDialogRequested?.Invoke(critical);
        }

        [RelayCommand]
        private void ChangeLayout(object? parameter)
        {
            int count = 4;
            if (parameter is int c) count = c;
            else if (parameter is string s && int.TryParse(s, out int parsed)) count = parsed;

            switch (count)
            {
                case 1:
                    CurrentLayout = CameraGridLayout.Single;
                    GridColumns = 1; GridRows = 1;
                    SelectedLayoutText = "1×1 (1 camera)";
                    break;
                case 4:
                    CurrentLayout = CameraGridLayout.TwoByTwo;
                    GridColumns = 2; GridRows = 2;
                    SelectedLayoutText = "2×2 (4 cameras)";
                    break;
                case 9:
                    CurrentLayout = CameraGridLayout.ThreeByThree;
                    GridColumns = 3; GridRows = 3;
                    SelectedLayoutText = "3×3 (9 cameras)";
                    break;
                case 16:
                    CurrentLayout = CameraGridLayout.FourByFour;
                    GridColumns = 4; GridRows = 4;
                    SelectedLayoutText = "4×4 (16 cameras)";
                    break;
                default:
                    CurrentLayout = CameraGridLayout.TwoByTwo;
                    GridColumns = 2; GridRows = 2;
                    SelectedLayoutText = "2×2 (4 cameras)";
                    break;
            }

            RebuildSlots(count);
        }

        private void RebuildSlots(int count)
        {
            var previousAssignments = Slots.Select(s => s.AssignedCamera).ToList();
            Slots.Clear();
            for (int i = 0; i < count; i++)
            {
                // Span state doesn't carry across a layout change — every cell starts
                // as an independent 1x1 slot in its row-major grid position.
                var slot = new CameraSlotViewModel
                {
                    ChannelIndex = i + 1,
                    Row = i / GridColumns,
                    Column = i % GridColumns
                };
                // Map by CameraId: LoadCameraStreams() replaces every CameraStreamViewModel on a
                // topology reload, so the old instance would otherwise linger in the slot.
                if (i < previousAssignments.Count && previousAssignments[i] is { } previous)
                    slot.AssignedCamera = CameraStreams.FirstOrDefault(c => c.CameraId == previous.CameraId);
                Slots.Add(slot);
            }

            if (!_slotsInitialized)
            {
                _slotsInitialized = true;
                AutoFillEmptySlots();
            }

            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
            SlotsRebuilt?.Invoke();
        }

        private void AutoFillEmptySlots()
        {
            var unassigned = CameraStreams.Where(c => !IsCameraAssigned(c)).ToList();
            foreach (var slot in Slots)
            {
                if (slot.IsHiddenBySpan || slot.AssignedCamera != null) continue;
                var next = unassigned.FirstOrDefault();
                if (next == null) break;
                slot.AssignedCamera = next;
                unassigned.Remove(next);
            }
        }

        private bool IsCameraAssigned(CameraStreamViewModel camera) =>
            Slots.Any(s => s.AssignedCamera == camera);

        private void RefreshHasEmptySlots()
        {
            HasEmptySlots = Slots.Any(s => !s.IsHiddenBySpan && s.AssignedCamera == null);
        }

        private CameraSlotViewModel? SlotAt(int row, int col) =>
            Slots.FirstOrDefault(s => s.Row == row && s.Column == col);

        private static bool IsPlainSlot(CameraSlotViewModel? slot) =>
            slot != null && !slot.IsHiddenBySpan && slot.RowSpan == 1 && slot.ColumnSpan == 1;

        public bool CanExpandRight(CameraSlotViewModel slot)
        {
            int newCol = slot.Column + slot.ColumnSpan;
            if (newCol >= GridColumns) return false;
            for (int r = slot.Row; r < slot.Row + slot.RowSpan; r++)
                if (!IsPlainSlot(SlotAt(r, newCol))) return false;
            return true;
        }

        public bool CanExpandDown(CameraSlotViewModel slot)
        {
            int newRow = slot.Row + slot.RowSpan;
            if (newRow >= GridRows) return false;
            for (int c = slot.Column; c < slot.Column + slot.ColumnSpan; c++)
                if (!IsPlainSlot(SlotAt(newRow, c))) return false;
            return true;
        }

        /// Enumerates the slot(s) that would be absorbed if <paramref name="slot"/> grew
        /// one cell further right (isRight) or down (!isRight) — used both to actually
        /// perform the expand and, from the view, to preview which cell(s) a resize drag
        /// is about to absorb before the drag is released.
        public IEnumerable<CameraSlotViewModel> GetExpandNeighbors(CameraSlotViewModel slot, bool isRight)
        {
            if (isRight)
            {
                int newCol = slot.Column + slot.ColumnSpan;
                for (int r = slot.Row; r < slot.Row + slot.RowSpan; r++)
                {
                    var neighbor = SlotAt(r, newCol);
                    if (neighbor != null) yield return neighbor;
                }
            }
            else
            {
                int newRow = slot.Row + slot.RowSpan;
                for (int c = slot.Column; c < slot.Column + slot.ColumnSpan; c++)
                {
                    var neighbor = SlotAt(newRow, c);
                    if (neighbor != null) yield return neighbor;
                }
            }
        }

        /// Grows a slot to cover the column immediately to its right. The camera
        /// occupying that column (if any) is unassigned — "cameras that get occupied
        /// by the span automatically hide".
        public void ExpandColumn(CameraSlotViewModel slot)
        {
            if (!CanExpandRight(slot)) return;
            foreach (var neighbor in GetExpandNeighbors(slot, isRight: true))
            {
                neighbor.IsHiddenBySpan = true;
                neighbor.AssignedCamera = null;
            }
            slot.ColumnSpan++;
            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
        }

        public void CollapseColumn(CameraSlotViewModel slot)
        {
            if (slot.ColumnSpan <= 1) return;
            int removedCol = slot.Column + slot.ColumnSpan - 1;
            for (int r = slot.Row; r < slot.Row + slot.RowSpan; r++)
            {
                var neighbor = SlotAt(r, removedCol);
                if (neighbor != null) neighbor.IsHiddenBySpan = false;
            }
            slot.ColumnSpan--;
            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
        }

        /// Grows a slot to cover the row immediately below it, hiding whatever camera
        /// occupied that row.
        public void ExpandRow(CameraSlotViewModel slot)
        {
            if (!CanExpandDown(slot)) return;
            foreach (var neighbor in GetExpandNeighbors(slot, isRight: false))
            {
                neighbor.IsHiddenBySpan = true;
                neighbor.AssignedCamera = null;
            }
            slot.RowSpan++;
            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
        }

        public void CollapseRow(CameraSlotViewModel slot)
        {
            if (slot.RowSpan <= 1) return;
            int removedRow = slot.Row + slot.RowSpan - 1;
            for (int c = slot.Column; c < slot.Column + slot.ColumnSpan; c++)
            {
                var neighbor = SlotAt(removedRow, c);
                if (neighbor != null) neighbor.IsHiddenBySpan = false;
            }
            slot.RowSpan--;
            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
        }

        /// Updates each slot's resize-grip visibility: a grip only shows when the
        /// slot can actually grow in that direction, or is already expanded (so it
        /// can be dragged back).
        private void RefreshResizeAffordances()
        {
            foreach (var slot in Slots)
            {
                slot.ShowRightGrip = !slot.IsHiddenBySpan && slot.AssignedCamera != null
                    && (slot.ColumnSpan > 1 || CanExpandRight(slot));
                slot.ShowBottomGrip = !slot.IsHiddenBySpan && slot.AssignedCamera != null
                    && (slot.RowSpan > 1 || CanExpandDown(slot));
            }
        }

        /// Called from the view when a camera is dropped onto a slot.
        public void AssignCameraToSlot(int slotIndex, string cameraId)
        {
            if (slotIndex < 0 || slotIndex >= Slots.Count) return;

            var slot = Slots[slotIndex];
            if (slot.IsHiddenBySpan) return;

            var camera = CameraStreams.FirstOrDefault(c => c.CameraId == cameraId);
            if (camera == null) return;

            // A camera can only occupy one slot at a time — moving it clears the old slot.
            var existingSlot = Slots.FirstOrDefault(s => s.AssignedCamera == camera);
            if (existingSlot != null)
                existingSlot.AssignedCamera = null;

            slot.AssignedCamera = camera;
            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
        }

        [RelayCommand]
        private void ClearSlot(CameraSlotViewModel? slot)
        {
            if (slot == null) return;
            slot.AssignedCamera = null;
            RefreshHasEmptySlots();
            RefreshResizeAffordances();
            UpdateActiveCameras();
        }

        // Keyboard/non-drag equivalent of dragging a sidebar camera onto a slot:
        // drops it into the first free slot. Button that invokes this is disabled
        // via HasEmptySlots when the grid is full, so a no-op here just means the
        // user re-clicked before the UI caught up.
        [RelayCommand]
        private void AssignToFirstEmptySlot(CameraStreamViewModel? camera)
        {
            if (camera == null || IsCameraAssigned(camera)) return;

            var slot = Slots.FirstOrDefault(s => !s.IsHiddenBySpan && s.AssignedCamera == null);
            if (slot == null) return;

            AssignCameraToSlot(Slots.IndexOf(slot), camera.CameraId);
        }

        [RelayCommand]
        private void RefreshStreams()
        {
            LoadCameraStreams();
        }

        [RelayCommand]
        private void TakeSnapshot(CameraStreamViewModel? camera)
        {
            if (camera == null) return;
            System.Diagnostics.Debug.WriteLine($"Snapshot taken for {camera.CameraName}");
        }

        // ── Ghi hình ────────────────────────────────────────────────────────

        [ObservableProperty]
        private bool _isRecordingNoticeOpen;

        [ObservableProperty]
        private string _recordingNoticeTitle = string.Empty;

        [ObservableProperty]
        private string _recordingNoticeMessage = string.Empty;

        [ObservableProperty]
        private InfoBarSeverity _recordingNoticeSeverity = InfoBarSeverity.Informational;

        [ObservableProperty]
        private bool _canOpenRecordingFolder;

        private string? _lastRecordingFile;

        [RelayCommand]
        private async Task ToggleRecording(CameraStreamViewModel? camera)
        {
            if (camera == null) return;

            if (_recordings.IsRecording(camera.CameraId))
            {
                var final = await _recordings.StopAsync(camera.CameraId);
                if (final != null) ShowRecordingResult(final);
                return;
            }

            try
            {
                camera.ApplyRecordingStatus(_recordings.Start(camera.CameraId, camera.CameraName, camera.StreamUrl));
                IsRecordingNoticeOpen = false;
                _recordingClock.Start();
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                CrashLog.Write("LiveVideo.StartRecording", ex);
                ShowRecordingNotice(InfoBarSeverity.Error, $"Không ghi hình được {camera.CameraName}", ex.Message, null);
            }
        }

        [RelayCommand]
        private void OpenRecordingFolder()
        {
            try
            {
                var args = _lastRecordingFile != null && File.Exists(_lastRecordingFile)
                    ? $"/select,\"{_lastRecordingFile}\""
                    : $"\"{RecordingPaths.RootFolder}\"";
                Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                CrashLog.Write("LiveVideo.OpenRecordingFolder", ex);
            }
        }

        private void OnRecordingStatusChanged(object? sender, RecordingStatus status)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isDisposed) return;
                CameraStreams.FirstOrDefault(c => string.Equals(c.CameraId, status.CameraId, StringComparison.OrdinalIgnoreCase))
                    ?.ApplyRecordingStatus(status.IsActive ? status : null);
                // Dừng bằng nút thì ToggleRecording đã báo; ở đây chỉ báo phiên tự dừng vì lỗi.
                if (status.State == RecordingState.Failed) ShowRecordingResult(status);
                RefreshRecordingBadges();
            });
        }

        private void RefreshRecordingBadges()
        {
            var anyActive = false;
            foreach (var camera in CameraStreams)
            {
                var status = _recordings.GetStatus(camera.CameraId);
                camera.ApplyRecordingStatus(status);
                anyActive |= status != null;
            }
            if (anyActive) _recordingClock.Start();
            else _recordingClock.Stop();
        }

        private void ShowRecordingResult(RecordingStatus final)
        {
            if (final.State == RecordingState.Failed)
            {
                ShowRecordingNotice(InfoBarSeverity.Error, $"Ghi hình {final.CameraName} đã dừng do lỗi",
                    final.Error ?? "Lỗi không xác định.", final.Files.LastOrDefault());
                return;
            }
            if (final.Files.Count == 0)
            {
                ShowRecordingNotice(InfoBarSeverity.Warning, $"Chưa lưu video nào của {final.CameraName}",
                    "Camera chưa gửi khung hình nào trong lúc ghi.", null);
                return;
            }

            var duration = TimeSpan.FromSeconds(final.FramesWritten / (double)RecordingService.RecordingFps);
            var where = final.Files.Count == 1
                ? Path.GetFileName(final.Files[0])
                : $"{final.Files.Count} file trong {Path.GetDirectoryName(final.Files[0])}";
            ShowRecordingNotice(InfoBarSeverity.Success, $"Đã lưu video {final.CameraName}",
                $"{CameraStreamViewModel.FormatDuration(duration)} - {FormatSize(final.BytesWritten)} - {where}",
                final.Files[^1]);
        }

        private void ShowRecordingNotice(InfoBarSeverity severity, string title, string message, string? file)
        {
            _lastRecordingFile = file;
            RecordingNoticeSeverity = severity;
            RecordingNoticeTitle = title;
            RecordingNoticeMessage = message;
            CanOpenRecordingFolder = file != null;
            IsRecordingNoticeOpen = true;
        }

        private static string FormatSize(long bytes) =>
            bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024.0 * 1024 * 1024):F2} GB" : $"{bytes / (1024.0 * 1024):F1} MB";

        [RelayCommand]
        private void ToggleStream(CameraStreamViewModel? camera)
        {
            if (camera == null) return;
            camera.IsStreamEnabled = !camera.IsStreamEnabled;
            UpdateActiveCameras();
        }

        [RelayCommand]
        private void ShowCameraSettings(CameraStreamViewModel? camera) { }

        [ObservableProperty]
        private CameraStreamViewModel? _focusedCamera;

        [ObservableProperty]
        private bool _isCameraFocused = false;

        [RelayCommand]
        private void FocusCamera(CameraStreamViewModel? camera)
        {
            FocusedCamera = camera;
            IsCameraFocused = camera != null;
        }

        [RelayCommand]
        private void ExitFocus()
        {
            FocusedCamera = null;
            IsCameraFocused = false;
        }
    }

    public partial class CameraStreamViewModel : ObservableObject
    {
        [ObservableProperty]
        private string _cameraId = string.Empty;

        [ObservableProperty]
        private string _cameraName = string.Empty;

        [ObservableProperty]
        private string _streamUrl = string.Empty;

        [ObservableProperty]
        private string _resolution = "1280×720";

        [ObservableProperty]
        private string _irStatus = "AUTO";

        [ObservableProperty]
        private string _hdrStatus = "AUTO";

        [ObservableProperty]
        private bool _isOnline;

        [ObservableProperty]
        private bool _isRecording;

        [ObservableProperty]
        private int _fps;

        [ObservableProperty]
        private double _bitrate;

        // Stream enabled/disabled toggle — when false, no frames are requested from backend.
        [ObservableProperty]
        private bool _isStreamEnabled = true;

        partial void OnIsStreamEnabledChanged(bool value)
        {
            OnPropertyChanged(nameof(StreamToggleIcon));
            OnPropertyChanged(nameof(StreamToggleTooltip));
            OnPropertyChanged(nameof(StreamToggleColor));
        }

        public string StreamToggleIcon => IsStreamEnabled ? "" : "";
        public string StreamToggleTooltip => IsStreamEnabled ? "Tạm dừng nhận stream" : "Bật nhận stream";
        public SolidColorBrush StreamToggleColor => IsStreamEnabled
            ? new SolidColorBrush(Colors.Gray)
            : ResolveBrush("LiveVideoPausedIndicatorBrush", Windows.UI.Color.FromArgb(255, 251, 191, 36));

        // Path to a local video file — set by FileOpenPicker in code-behind.
        // When non-null, CameraVideoControl plays the file instead of the MJPEG stream.
        [ObservableProperty]
        private string? _localVideoPath;

        // Alert state
        [ObservableProperty]
        private bool _hasAlert = false;

        [ObservableProperty]
        private double _alertBorderOpacity = 1.0;

        [ObservableProperty]
        private string _alertTitle = string.Empty;

        [ObservableProperty]
        private string _alertDescription = string.Empty;

        [ObservableProperty]
        private AlertSeverity _alertSeverityLevel = AlertSeverity.Low;

        [ObservableProperty]
        private string _alertLocation = string.Empty;

        [ObservableProperty]
        private DateTimeOffset _alertTime = DateTimeOffset.Now;

        // Computed display helpers

        // Resolves a theme-dictionary brush by key so status/severity colors stay in
        // sync with Colors.xaml (incl. Light/Dark variants) instead of duplicating
        // hex values here — same pattern as ColorConverters.cs / DevicesPage.xaml.cs.
        private static SolidColorBrush ResolveBrush(string key, Windows.UI.Color fallback) =>
            Station.Services.ThemeBrushes.TryGet(key, out var resource) && resource is SolidColorBrush brush
                ? brush
                : new SolidColorBrush(fallback);

        public string StatusText => IsOnline ? "Online" : "Offline";

        public SolidColorBrush StatusColor => ResolveBrush(
            IsOnline ? "MonitoringNodeNormalBrush" : "MonitoringNodeOfflineBrush",
            IsOnline ? Windows.UI.Color.FromArgb(255, 63, 207, 142) : Windows.UI.Color.FromArgb(255, 123, 126, 133));

        // Fill is transparent while offline so the status dot renders as a hollow
        // ring rather than a solid one — a colorblind-safe shape cue alongside the
        // hue, per PRODUCT.md's "not color-alone" accessibility bar.
        public SolidColorBrush StatusFillBrush => IsOnline
            ? StatusColor
            : new SolidColorBrush(Colors.Transparent);

        partial void OnIsOnlineChanged(bool value)
        {
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusColor));
            OnPropertyChanged(nameof(StatusFillBrush));
        }

        // ── Ghi hình: trạng thái lấy từ RecordingService qua ApplyRecordingStatus ──

        [ObservableProperty]
        private string _recordingBadgeText = "REC";

        partial void OnIsRecordingChanged(bool value)
        {
            OnPropertyChanged(nameof(RecordingIcon));
            OnPropertyChanged(nameof(RecordingColor));
            OnPropertyChanged(nameof(RecordingTooltip));
            OnPropertyChanged(nameof(RecordingActionText));
        }

        public void ApplyRecordingStatus(RecordingStatus? status)
        {
            IsRecording = status != null;
            RecordingBadgeText = status?.State switch
            {
                null => "REC",
                RecordingState.Connecting => "REC - chờ hình",
                RecordingState.Reconnecting => "REC - mất hình",
                _ => $"REC {FormatDuration(DateTimeOffset.Now - status.StartedAt)}",
            };
        }

        public static string FormatDuration(TimeSpan t) =>
            t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");

        public string RecordingIcon => IsRecording ? "" : ""; // Stop : Record
        public string RecordingTooltip => IsRecording ? "Dừng ghi hình" : "Ghi hình về máy";
        public string RecordingActionText => IsRecording ? "Dừng ghi" : "Ghi hình";

        public SolidColorBrush RecordingColor => IsRecording
            ? ResolveBrush("DkRedBrush", Windows.UI.Color.FromArgb(255, 220, 38, 38))
            : new SolidColorBrush(Colors.Gray);

        public string BitrateDisplay => $"{Bitrate:F1} Mbps";

        /// Short filename shown in the footer chip when a local video is loaded.
        public string LocalVideoFileName =>
            string.IsNullOrEmpty(LocalVideoPath) ? string.Empty : Path.GetFileName(LocalVideoPath);

        /// True when a local video file is loaded — used to toggle the footer chip visibility.
        public bool HasLocalVideo => !string.IsNullOrEmpty(LocalVideoPath);

        partial void OnLocalVideoPathChanged(string? value)
        {
            OnPropertyChanged(nameof(LocalVideoFileName));
            OnPropertyChanged(nameof(HasLocalVideo));
        }

        public string AlertSeverityText => AlertSeverityLevel switch
        {
            AlertSeverity.Critical => "KHẨN CẤP",
            AlertSeverity.High     => "NGUY HIỂM",
            AlertSeverity.Medium   => "TRUNG BÌNH",
            _                      => "THẤP"
        };

        // Routed through Colors.xaml's SeverityXBrush tokens (same brushes every other
        // severity-graded surface in the app uses) instead of duplicating raw ARGB here —
        // keeps this card's border/dot/icon in lockstep with the app-wide severity grammar,
        // including its Dark-theme hue adjustments.
        public SolidColorBrush AlertSeverityBrush => AlertSeverityLevel switch
        {
            AlertSeverity.Critical => ResolveBrush("SeverityCriticalBrush", Windows.UI.Color.FromArgb(255, 239, 68, 68)),
            AlertSeverity.High     => ResolveBrush("SeverityHighBrush",     Windows.UI.Color.FromArgb(255, 249, 115, 22)),
            AlertSeverity.Medium   => ResolveBrush("SeverityMediumBrush",   Windows.UI.Color.FromArgb(255, 234, 179, 8)),
            _                      => ResolveBrush("SeverityLowBrush",      Windows.UI.Color.FromArgb(255, 34, 197, 94))
        };

        // Color (not Brush) form for binding into SolidColorBrush.Color, e.g. the alert
        // card's pulsing border where Opacity is animated independently of the hue.
        public Windows.UI.Color AlertSeverityColor => AlertSeverityBrush.Color;

        public string AlertTimeDisplay => AlertTime.ToString("HH:mm:ss dd/MM/yyyy");

        /// <summary>Cảnh báo đang làm khung hình này nháy.</summary>
        public Alert? PendingAlert { get; private set; }

        public void TriggerAlert(Alert alert)
        {
            PendingAlert = alert;
            AlertTitle = alert.Title;
            AlertDescription = alert.Description;
            AlertSeverityLevel = alert.Severity;
            AlertLocation = alert.NodeName;
            AlertTime = alert.CreatedAt;
            AlertBorderOpacity = 1.0;
            HasAlert = true;

            OnPropertyChanged(nameof(AlertSeverityText));
            OnPropertyChanged(nameof(AlertSeverityBrush));
            OnPropertyChanged(nameof(AlertSeverityColor));
            OnPropertyChanged(nameof(AlertTimeDisplay));
        }

        public void DismissAlert()
        {
            PendingAlert = null;
            HasAlert = false;
            AlertBorderOpacity = 0.0;
            AlertTitle = string.Empty;
            AlertDescription = string.Empty;
        }

        [RelayCommand]
        private void SetResolution(string? res)
        {
            if (!string.IsNullOrEmpty(res)) Resolution = res;
        }
    }

    /// One cell in the camera display grid — either empty (a drop target) or holding an
    /// assigned camera. Row/Column are its fixed row-major position; RowSpan/ColumnSpan
    /// grow to 2 when the user drags a resize grip, at which point IsHiddenBySpan is set
    /// on the cell(s) it now covers so they stop rendering as independent drop targets.
    public partial class CameraSlotViewModel : ObservableObject
    {
        [ObservableProperty]
        private int _channelIndex;

        [ObservableProperty]
        private CameraStreamViewModel? _assignedCamera;

        [ObservableProperty]
        private int _row;

        [ObservableProperty]
        private int _column;

        [ObservableProperty]
        private int _rowSpan = 1;

        [ObservableProperty]
        private int _columnSpan = 1;

        [ObservableProperty]
        private bool _isHiddenBySpan;

        [ObservableProperty]
        private bool _showRightGrip;

        [ObservableProperty]
        private bool _showBottomGrip;

        // True while a dragged camera is hovering over this (empty) slot — drives the
        // animated highlight on the dashed drop-target border.
        [ObservableProperty]
        private bool _isDragHighlighted;

        // True while a resize-grip drag on a neighboring slot has crossed the expand
        // threshold and would absorb this slot on release — dims the card live, tracking
        // the pointer, so it un-dims immediately if the drag retreats before release.
        [ObservableProperty]
        private bool _isResizePreviewDimmed;

        public bool IsEmpty => AssignedCamera == null;

        public string SlotLabel => $"Trống (Kênh {ChannelIndex:00})";

        public double DragHighlightOpacity => IsDragHighlighted ? 0.4 : 0;

        public double ResizePreviewOpacity => IsResizePreviewDimmed ? 0.35 : 1.0;

        partial void OnAssignedCameraChanged(CameraStreamViewModel? value)
        {
            OnPropertyChanged(nameof(IsEmpty));
        }

        partial void OnIsDragHighlightedChanged(bool value) => OnPropertyChanged(nameof(DragHighlightOpacity));

        partial void OnIsResizePreviewDimmedChanged(bool value) => OnPropertyChanged(nameof(ResizePreviewOpacity));
    }
}
