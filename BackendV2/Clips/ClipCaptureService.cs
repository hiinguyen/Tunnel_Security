using System.Threading.Channels;
using BackendV2.Data;
using BackendV2.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BackendV2.Clips;

public sealed record ClipSkip(string CameraId, string Reason);

/// <summary>Tóm tắt một lượt ghi: bao nhiêu camera, bao nhiêu clip đã lưu, camera nào bị bỏ qua và vì sao.</summary>
public sealed record ClipRunSummary(
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    bool Manual,
    int CameraCount,
    int SavedCount,
    IReadOnlyList<ClipSkip> Skipped,
    int ExpiredDeleted,
    string? Error);

public sealed record ClipCaptureStatus(bool IsRunning, DateTimeOffset? NextRunAt, ClipRunSummary? LastRun);

/// <summary>
/// Cứ mỗi chu kỳ trong <see cref="ClipSettings"/> ghi đồng thời một clip ngắn cho mọi camera trong bảng Cameras,
/// lấy hình từ <see cref="CameraRelayRegistry"/> (cùng luồng mà Station đang xem), rồi xóa clip quá hạn lưu.
/// Đổi cấu hình có hiệu lực ngay, không cần khởi động lại; <see cref="RequestRunNow"/> chạy một lượt ngoài lịch.
/// </summary>
public sealed class ClipCaptureService : BackgroundService
{
    private readonly ClipSettingsStore _settings;
    private readonly ClipLibrary _library;
    private readonly CameraRelayRegistry _relay;
    private readonly IServiceScopeFactory _scopes;
    private readonly ClipRecorder _recorder;
    private readonly ClipOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ClipCaptureService> _logger;
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    private volatile bool _runRequested;
    private volatile ClipCaptureStatus _status = new(false, null, null);

    public ClipCaptureService(
        ClipSettingsStore settings,
        ClipLibrary library,
        CameraRelayRegistry relay,
        IServiceScopeFactory scopes,
        IOptions<ClipOptions> options,
        TimeProvider time,
        ILogger<ClipCaptureService> logger)
    {
        _settings = settings;
        _library = library;
        _relay = relay;
        _scopes = scopes;
        _options = options.Value;
        _time = time;
        _logger = logger;
        _recorder = new ClipRecorder(time, _options.Fps);
        _settings.Changed += Wake;
    }

    public ClipCaptureStatus Status => _status;

    /// <summary>Chạy một lượt ghi ngay khi lượt đang chạy (nếu có) xong; không làm lệch lịch định kỳ.</summary>
    public void RequestRunNow()
    {
        _runRequested = true;
        Wake();
    }

    public override void Dispose()
    {
        _settings.Changed -= Wake;
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var startupAt = _time.GetUtcNow() + TimeSpan.FromSeconds(_options.StartupDelaySeconds);
        DateTimeOffset? lastScheduledRun = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            var settings = _settings.Current;
            var dueAt = lastScheduledRun is { } last ? last + settings.Interval : startupAt;
            var now = _time.GetUtcNow();
            var scheduled = settings.Enabled && now >= dueAt;

            if (scheduled || _runRequested)
            {
                var manual = !scheduled;
                _runRequested = false;
                if (scheduled) lastScheduledRun = now;
                await RunCycleAsync(settings, manual, stoppingToken);
                continue; // tính lại lịch với cấu hình có thể vừa đổi trong lúc ghi
            }

            _status = _status with { NextRunAt = settings.Enabled ? dueAt : null };
            await WaitAsync(settings.Enabled ? dueAt - now : Timeout.InfiniteTimeSpan, stoppingToken);
        }
    }

    private void Wake() => _wake.Writer.TryWrite(true);

    private async Task WaitAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        using var timer = delay == Timeout.InfiniteTimeSpan ? new CancellationTokenSource() : new CancellationTokenSource(delay, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timer.Token);
        try
        {
            await _wake.Reader.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // Hết giờ chờ: tới lượt ghi định kỳ.
        }
    }

    private async Task RunCycleAsync(ClipSettings settings, bool manual, CancellationToken stoppingToken)
    {
        var startedAt = _time.GetUtcNow();
        _status = _status with { IsRunning = true, NextRunAt = null };
        ClipRunSummary summary;

        try
        {
            var cameraIds = await LoadCameraIdsAsync(stoppingToken);
            var results = await Task.WhenAll(cameraIds.Select(id => CaptureOneAsync(id, settings, stoppingToken)));
            var finishedAt = _time.GetUtcNow();
            var expired = _library.DeleteExpired(finishedAt - settings.Retention, finishedAt, _logger);

            summary = new ClipRunSummary(
                startedAt, finishedAt, manual, cameraIds.Count,
                results.Count(r => r.Saved),
                results.Where(r => !r.Saved).Select(r => new ClipSkip(r.CameraId, r.SkipReason!)).ToList(),
                expired, null);

            _logger.LogInformation(
                "[Clips] Run finished: {Saved}/{Total} cameras saved, {Skipped} skipped, {Expired} expired clips deleted",
                summary.SavedCount, summary.CameraCount, summary.Skipped.Count, expired);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Clips] Run failed");
            summary = new ClipRunSummary(startedAt, _time.GetUtcNow(), manual, 0, 0, [], 0, $"Lượt ghi thất bại: {ex.Message}");
        }

        _status = new ClipCaptureStatus(false, null, summary);
    }

    private async Task<IReadOnlyList<string>> LoadCameraIdsAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Cameras.AsNoTracking().Where(c => db.Nodes.Any(n => n.Id == c.NodeId)).OrderBy(c => c.Id).Select(c => c.Id).ToListAsync(ct);
    }

    private async Task<ClipCaptureResult> CaptureOneAsync(string cameraId, ClipSettings settings, CancellationToken ct)
    {
        if (!ClipLibrary.IsValidCameraId(cameraId))
        {
            return ClipCaptureResult.Skipped(cameraId, "Mã camera chứa ký tự không dùng được làm tên thư mục.");
        }

        using var tap = _relay.TapFrames(cameraId);
        try
        {
            return await _recorder.CaptureAsync(
                cameraId, tap.Frames, startedAt => _library.NewClipPath(cameraId, startedAt),
                settings.ClipLength, TimeSpan.FromSeconds(_options.FirstFrameTimeoutSeconds), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "[Clips] Could not write clip for {CameraId}", cameraId);
            return ClipCaptureResult.Skipped(cameraId, $"Không ghi được file: {ex.Message}");
        }
    }
}
