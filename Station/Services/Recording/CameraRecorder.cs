using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MediaRecording;

namespace Station.Services.Recording;

/// <summary>
/// Một phiên ghi hình của một camera: đọc khung từ nguồn, ghi vào file AVI MJPEG theo trục thời gian
/// cố định, tự kết nối lại khi mất luồng. Chia sang file mới khi gần giới hạn AVI 1.0, khi đổi độ phân
/// giải, hoặc khi mất hình quá <see cref="MaxGap"/> (để tên file luôn khớp thời điểm thực của hình).
/// Chạy trên thread pool; mọi trạng thái đọc ra qua <see cref="Snapshot"/> là bản sao bất biến.
/// </summary>
public sealed class CameraRecorder
{
    public static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(2);
    private const int ChunkOverheadBytes = 8 + 16; // header chunk + mục idx1

    private readonly string _cameraId;
    private readonly string _cameraName;
    private readonly string _folder;
    private readonly int _fps;
    private readonly long _maxFileBytes;
    private readonly Func<CancellationToken, IAsyncEnumerable<byte[]>> _source;
    private readonly TimeProvider _clock;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private readonly List<string> _files = new();

    private Task? _run;
    private MjpegAviWriter? _writer;
    private FrameTimeline? _timeline;
    private long _segmentStart;
    private long _lastFrame;
    private long _closedBytes;

    private RecordingState _state = RecordingState.Connecting;
    private DateTimeOffset _startedAt;
    private long _frames;
    private string? _error;

    public CameraRecorder(
        string cameraId,
        string cameraName,
        string folder,
        int fps,
        Func<CancellationToken, IAsyncEnumerable<byte[]>> source,
        TimeProvider? clock = null,
        long maxFileBytes = MjpegAviWriter.MaxFileBytes)
    {
        _cameraId = cameraId;
        _cameraName = cameraName;
        _folder = folder;
        _fps = fps;
        _source = source;
        _clock = clock ?? TimeProvider.System;
        _maxFileBytes = maxFileBytes;
    }

    /// <summary>Phát khi trạng thái đổi (không phát theo từng khung). Gọi trên luồng nền.</summary>
    public event Action<RecordingStatus>? StatusChanged;

    public RecordingStatus Snapshot()
    {
        lock (_gate)
        {
            var bytes = _closedBytes + (_writer?.ProjectedLength ?? 0);
            return new RecordingStatus(_cameraId, _cameraName, _state, _startedAt, _frames, bytes,
                _writer?.FilePath, _files.ToArray(), _error);
        }
    }

    public void Start()
    {
        if (_run != null) throw new InvalidOperationException("Phiên ghi đã chạy.");
        _startedAt = _clock.GetLocalNow();
        _run = Task.Run(() => RunAsync(_cts.Token));
    }

    /// <summary>Dừng, chờ file cuối được đóng hoàn chỉnh rồi trả trạng thái cuối.</summary>
    public async Task<RecordingStatus> StopAsync()
    {
        _cts.Cancel();
        if (_run != null) await _run.ConfigureAwait(false);
        return Snapshot();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (!await ReadUntilDisconnectedAsync(ct).ConfigureAwait(false)) return;
                if (ct.IsCancellationRequested) break;
                SetState(RecordingState.Reconnecting);
                try { await Task.Delay(ReconnectDelay, _clock, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            Finish(RecordingState.Stopped, null);
        }
        catch (Exception ex)
        {
            Finish(RecordingState.Failed, ex.Message);
        }
    }

    /// <returns>false khi phiên đã kết thúc vì lỗi ghi đĩa (không thử lại).</returns>
    private async Task<bool> ReadUntilDisconnectedAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var frame in _source(ct).WithCancellation(ct).ConfigureAwait(false))
                OnFrame(frame);
            SetError("Nguồn hình đã đóng kết nối.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (RecordingStorageException ex)
        {
            Finish(RecordingState.Failed, ex.Message);
            return false;
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
        }
        return true;
    }

    private void OnFrame(byte[] jpeg)
    {
        if (!JpegInfo.TryGetSize(jpeg, out var width, out var height)) return;
        var now = _clock.GetTimestamp();
        int written;
        try
        {
            if (_writer != null && MustRollOver(width, height, now)) CloseSegment();
            written = WriteOnTimeline(jpeg, width, height, now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RecordingStorageException($"Không ghi được file video: {ex.Message}", ex);
        }

        _lastFrame = now;
        lock (_gate) { _frames += written; }
        SetState(RecordingState.Recording, clearError: true);
    }

    private int WriteOnTimeline(byte[] jpeg, int width, int height, long now)
    {
        if (_writer == null) OpenSegment(width, height, now);
        var copies = _timeline!.Next(_clock.GetElapsedTime(_segmentStart, now));
        for (var i = 0; i < copies; i++)
        {
            if (_writer!.ProjectedLength + jpeg.Length + ChunkOverheadBytes > _maxFileBytes)
            {
                CloseSegment();
                OpenSegment(width, height, now);
                _timeline!.Next(TimeSpan.Zero);
                _writer!.WriteFrame(jpeg);
                return i + 1; // phần lặp còn lại thuộc khoảng trống trước, bỏ để file mới bắt đầu đúng giờ
            }
            _writer.WriteFrame(jpeg);
        }
        return copies;
    }

    private bool MustRollOver(int width, int height, long now) =>
        _writer!.Width != width
        || _writer.Height != height
        || _clock.GetElapsedTime(_lastFrame, now) > MaxGap;

    private void OpenSegment(int width, int height, long now)
    {
        Directory.CreateDirectory(_folder);
        var writer = new MjpegAviWriter(NextFilePath(), width, height, _fps);
        lock (_gate)
        {
            _writer = writer;
            _files.Add(writer.FilePath);
        }
        _timeline = new FrameTimeline(_fps);
        _segmentStart = now;
    }

    private void CloseSegment()
    {
        var writer = _writer;
        if (writer == null) return;
        try
        {
            writer.Dispose();
        }
        finally
        {
            lock (_gate)
            {
                _closedBytes += new FileInfo(writer.FilePath).Length;
                _writer = null;
            }
        }
    }

    private string NextFilePath()
    {
        var stamp = _clock.GetLocalNow().ToString("yyyyMMdd_HHmmss");
        var baseName = $"{RecordingPaths.SafeFileName(_cameraId)}_{stamp}";
        var path = Path.Combine(_folder, baseName + ".avi");
        for (var n = 2; File.Exists(path); n++)
            path = Path.Combine(_folder, $"{baseName}_{n}.avi");
        return path;
    }

    private void Finish(RecordingState state, string? error)
    {
        try
        {
            CloseSegment();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state = RecordingState.Failed;
            error ??= $"Không đóng được file video: {ex.Message}";
        }
        lock (_gate) { if (error != null) _error = error; }
        SetState(state);
    }

    private void SetError(string message)
    {
        lock (_gate) { _error = message; }
    }

    private void SetState(RecordingState state, bool clearError = false)
    {
        lock (_gate)
        {
            if (_state == state && !(clearError && _error != null)) return;
            _state = state;
            if (clearError) _error = null;
        }
        StatusChanged?.Invoke(Snapshot());
    }
}

/// <summary>Lỗi ghi ổ đĩa: thử lại không giúp được nên phiên ghi dừng hẳn.</summary>
public sealed class RecordingStorageException : Exception
{
    public RecordingStorageException(string message, Exception inner) : base(message, inner) { }
}
