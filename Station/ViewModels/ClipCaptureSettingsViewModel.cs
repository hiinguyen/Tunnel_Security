using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Station.Services;
using Station.ServicesV2;

namespace Station.ViewModels;

/// <summary>
/// Thẻ "Clip tự động" trong trang Cấu hình: chỉnh lịch ghi clip ngắn cho mọi camera trên BackendV2,
/// xem lượt ghi gần nhất và chạy thử một lượt. Trạng thái được làm mới định kỳ khi trang đang hiển thị.
/// </summary>
public sealed partial class ClipCaptureSettingsViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private readonly IClipCaptureClient? _client;
    private readonly DispatcherQueueTimer _poll;
    private ClipSettingsDto? _saved;
    private bool _isRefreshing;

    public ClipCaptureSettingsViewModel(IClipCaptureClient? client)
    {
        _client = client;
        _poll = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _poll.Interval = PollInterval;
        _poll.Tick += async (_, _) => await RefreshStatusAsync();
        _scheduleText = client is null ? "Cần kết nối BackendV2 (DATA_SOURCE=api)." : "Đang tải cấu hình...";
    }

    public bool IsAvailable => _client is not null;

    // ── Cấu hình người dùng chỉnh ────────────────────────────────────────

    private bool _enabled;
    public bool Enabled
    {
        get => _enabled;
        set { if (SetProperty(ref _enabled, value)) OnEditChanged(); }
    }

    private double _intervalMinutes = double.NaN;
    public double IntervalMinutes
    {
        get => _intervalMinutes;
        set { if (SetProperty(ref _intervalMinutes, value)) OnEditChanged(); }
    }

    private double _clipSeconds = double.NaN;
    public double ClipSeconds
    {
        get => _clipSeconds;
        set { if (SetProperty(ref _clipSeconds, value)) OnEditChanged(); }
    }

    private double _retentionDays = double.NaN;
    public double RetentionDays
    {
        get => _retentionDays;
        set { if (SetProperty(ref _retentionDays, value)) OnEditChanged(); }
    }

    // Giới hạn lấy từ backend (nguồn duy nhất); giá trị khởi tạo chỉ dùng tới khi tải xong.
    private ClipLimitsDto _limits = new(1, 1440, 1, 60, 1, 365);
    public double MinIntervalMinutes => _limits.MinIntervalMinutes;
    public double MaxIntervalMinutes => _limits.MaxIntervalMinutes;
    public double MinClipSeconds => _limits.MinClipSeconds;
    public double MaxClipSeconds => _limits.MaxClipSeconds;
    public double MinRetentionDays => _limits.MinRetentionDays;
    public double MaxRetentionDays => _limits.MaxRetentionDays;

    public string ValidationMessage => Validate() ?? string.Empty;
    public bool HasValidationMessage => Validate() is not null && IsLoaded;
    public bool HasUnsavedChanges => _saved is not null && ToDto() is { } edited && edited != _saved;

    // ── Trạng thái ───────────────────────────────────────────────────────

    private bool _isLoaded;
    public bool IsLoaded
    {
        get => _isLoaded;
        private set
        {
            if (SetProperty(ref _isLoaded, value))
            {
                OnPropertyChanged(nameof(HasValidationMessage));
                NotifyCommands();
            }
        }
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (SetProperty(ref _isBusy, value)) NotifyCommands(); }
    }

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set { if (SetProperty(ref _isRunning, value)) NotifyCommands(); }
    }

    private string _scheduleText;
    public string ScheduleText
    {
        get => _scheduleText;
        private set => SetProperty(ref _scheduleText, value);
    }

    private string _lastRunText = "Chưa có lượt ghi nào từ khi backend khởi động.";
    public string LastRunText
    {
        get => _lastRunText;
        private set => SetProperty(ref _lastRunText, value);
    }

    private string _lastRunDetail = string.Empty;
    public string LastRunDetail
    {
        get => _lastRunDetail;
        private set
        {
            if (SetProperty(ref _lastRunDetail, value)) OnPropertyChanged(nameof(HasLastRunDetail));
        }
    }

    public bool HasLastRunDetail => LastRunDetail.Length > 0;

    // ── Thông báo ────────────────────────────────────────────────────────

    private bool _isNoticeOpen;
    public bool IsNoticeOpen
    {
        get => _isNoticeOpen;
        set => SetProperty(ref _isNoticeOpen, value);
    }

    private string _noticeTitle = string.Empty;
    public string NoticeTitle
    {
        get => _noticeTitle;
        private set => SetProperty(ref _noticeTitle, value);
    }

    private string _noticeMessage = string.Empty;
    public string NoticeMessage
    {
        get => _noticeMessage;
        private set => SetProperty(ref _noticeMessage, value);
    }

    private InfoBarSeverity _noticeSeverity = InfoBarSeverity.Informational;
    public InfoBarSeverity NoticeSeverity
    {
        get => _noticeSeverity;
        private set => SetProperty(ref _noticeSeverity, value);
    }

    // ── Vòng đời (gọi từ Loaded/Unloaded của trang) ──────────────────────

    public async Task ActivateAsync()
    {
        if (_client is null) return;
        await LoadAsync();
        _poll.Start();
    }

    public void Deactivate() => _poll.Stop();

    public void Dispose() => _poll.Stop();

    // ── Lệnh ─────────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (_client is null || ToDto() is not { } settings) return;

        IsBusy = true;
        try
        {
            var overview = await _client.SaveClipSettingsAsync(settings);
            Apply(overview, replaceEdits: true);
            ShowNotice(InfoBarSeverity.Success, "Đã lưu cấu hình clip",
                settings.Enabled
                    ? $"Mỗi {settings.IntervalMinutes} phút ghi clip {settings.ClipSeconds} giây cho mọi camera, giữ {settings.RetentionDays} ngày."
                    : "Đã tắt ghi clip theo lịch. Vẫn có thể bấm \"Ghi thử ngay\".");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            ReportFailure("Không lưu được cấu hình clip", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSave() => IsLoaded && !IsBusy && HasUnsavedChanges && Validate() is null;

    [RelayCommand(CanExecute = nameof(CanRunNow))]
    private async Task RunNowAsync()
    {
        if (_client is null) return;

        IsBusy = true;
        try
        {
            await _client.RunClipCaptureNowAsync();
            IsRunning = true;
            ScheduleText = "Đang ghi clip cho mọi camera...";
            ShowNotice(InfoBarSeverity.Informational, "Đã bắt đầu ghi thử",
                "Backend đang ghi một clip cho mỗi camera. Kết quả hiện ở mục \"Lượt gần nhất\" khi ghi xong.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            ReportFailure("Không chạy được lượt ghi", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRunNow() => IsLoaded && !IsBusy && !IsRunning;

    // ── Nội bộ ───────────────────────────────────────────────────────────

    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            Apply(await _client!.GetClipOverviewAsync(), replaceEdits: true);
            IsLoaded = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            ScheduleText = "Không đọc được cấu hình clip từ BackendV2.";
            ReportFailure("Không tải được cấu hình clip", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Làm mới trạng thái lượt ghi; không đụng vào các ô người dùng đang sửa.</summary>
    private async Task RefreshStatusAsync()
    {
        if (_client is null || _isRefreshing || IsBusy) return;

        _isRefreshing = true;
        try
        {
            var overview = await _client.GetClipOverviewAsync();
            Apply(overview, replaceEdits: !IsLoaded);
            IsLoaded = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            // Mất kết nối tạm thời: giữ trạng thái cũ, lượt làm mới sau sẽ thử lại.
            System.Diagnostics.Debug.WriteLine($"[ClipCapture] Refresh failed: {ex.Message}");
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void Apply(ClipOverviewDto overview, bool replaceEdits)
    {
        _limits = overview.Limits;
        _saved = overview.Settings;
        if (replaceEdits)
        {
            _enabled = overview.Settings.Enabled;
            _intervalMinutes = overview.Settings.IntervalMinutes;
            _clipSeconds = overview.Settings.ClipSeconds;
            _retentionDays = overview.Settings.RetentionDays;
        }

        ApplyStatus(overview.Status, overview.Settings.Enabled);
        OnPropertyChanged(string.Empty); // giới hạn, các ô vừa nạp và mọi thuộc tính phụ thuộc
        NotifyCommands();
    }

    private void ApplyStatus(ClipStatusDto status, bool enabled)
    {
        IsRunning = status.IsRunning;
        ScheduleText = status.IsRunning
            ? "Đang ghi clip cho mọi camera..."
            : enabled && status.NextRunAt is { } next
                ? $"Lượt tiếp theo: {FormatTime(next)}"
                : enabled ? "Đang chờ lượt đầu tiên." : "Đang tắt - chỉ ghi khi bấm \"Ghi thử ngay\".";

        if (status.LastRun is not { } run) return;

        var kind = run.Manual ? "ghi thử" : "theo lịch";
        if (run.Error is not null)
        {
            LastRunText = $"Lượt {kind} lúc {FormatTime(run.StartedAt)} thất bại.";
            LastRunDetail = run.Error;
            return;
        }

        LastRunText = run.CameraCount == 0
            ? $"Lượt {kind} lúc {FormatTime(run.StartedAt)}: chưa có camera nào được đăng ký."
            : $"Lượt {kind} lúc {FormatTime(run.StartedAt)}: đã lưu {run.SavedCount}/{run.CameraCount} camera.";
        LastRunDetail = string.Join(Environment.NewLine, run.Skipped.Select(s => $"{s.CameraId}: {s.Reason}"));
    }

    private void OnEditChanged()
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(HasValidationMessage));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        SaveCommand.NotifyCanExecuteChanged();
        RunNowCommand.NotifyCanExecuteChanged();
    }

    private string? Validate()
    {
        if (!InRange(IntervalMinutes, _limits.MinIntervalMinutes, _limits.MaxIntervalMinutes))
            return $"Chu kỳ ghi phải từ {_limits.MinIntervalMinutes} đến {_limits.MaxIntervalMinutes} phút.";
        if (!InRange(ClipSeconds, _limits.MinClipSeconds, _limits.MaxClipSeconds))
            return $"Độ dài clip phải từ {_limits.MinClipSeconds} đến {_limits.MaxClipSeconds} giây.";
        if (!InRange(RetentionDays, _limits.MinRetentionDays, _limits.MaxRetentionDays))
            return $"Thời gian lưu phải từ {_limits.MinRetentionDays} đến {_limits.MaxRetentionDays} ngày.";
        if (ClipSeconds >= IntervalMinutes * 60)
            return "Độ dài clip phải ngắn hơn chu kỳ ghi.";
        return null;
    }

    private static bool InRange(double value, int min, int max) =>
        !double.IsNaN(value) && value == Math.Floor(value) && value >= min && value <= max;

    private ClipSettingsDto? ToDto() => Validate() is null
        ? new ClipSettingsDto(Enabled, (int)IntervalMinutes, (int)ClipSeconds, (int)RetentionDays)
        : null;

    private void ShowNotice(InfoBarSeverity severity, string title, string message)
    {
        NoticeSeverity = severity;
        NoticeTitle = title;
        NoticeMessage = message;
        IsNoticeOpen = true;
    }

    private void ReportFailure(string title, Exception ex)
    {
        CrashLog.Write($"ClipCapture: {title}", ex);
        var message = ex is HttpRequestException { StatusCode: HttpStatusCode.Forbidden }
            ? "Tài khoản đang đăng nhập không có quyền Quản trị hệ thống."
            : ex is TaskCanceledException
                ? "BackendV2 không phản hồi. Kiểm tra backend đang chạy."
                : ex.Message;
        ShowNotice(InfoBarSeverity.Error, title, message);
    }

    private static string FormatTime(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.Date == DateTime.Today
            ? local.ToString("HH:mm:ss", Vi)
            : local.ToString("HH:mm dd/MM", Vi);
    }
}
