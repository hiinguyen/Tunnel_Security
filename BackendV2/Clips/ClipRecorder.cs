using System.Threading.Channels;
using BackendV2.Services;
using MediaRecording;

namespace BackendV2.Clips;

/// <summary>Kết quả ghi clip của một camera: file đã lưu, hoặc lý do bỏ qua.</summary>
public sealed record ClipCaptureResult(string CameraId, string? FilePath, int Frames, string? SkipReason)
{
    public bool Saved => FilePath is not null;

    public static ClipCaptureResult Skipped(string cameraId, string reason) => new(cameraId, null, 0, reason);
}

/// <summary>
/// Ghi một clip AVI MJPEG dài đúng <c>length</c> từ luồng khung của một camera.
/// Thời gian lấy theo timestamp lúc khung tới backend, đặt lên trục <c>fps</c> cố định bằng <see cref="FrameTimeline"/>:
/// khung dày hơn fps bị bỏ, mạng chậm thì lặp khung, camera đứng hình ở cuối thì lặp khung cuối cho đủ thời lượng.
/// File được ghi với đuôi .part và chỉ đổi tên thành .avi khi đã hoàn chỉnh.
/// </summary>
public sealed class ClipRecorder
{
    private readonly TimeProvider _time;
    private readonly int _fps;

    public ClipRecorder(TimeProvider time, int fps)
    {
        if (fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));
        _time = time;
        _fps = fps;
    }

    /// <param name="pathFor">Đường dẫn file .avi cho clip bắt đầu ở thời điểm truyền vào.</param>
    public async Task<ClipCaptureResult> CaptureAsync(
        string cameraId,
        ChannelReader<CameraFrame> frames,
        Func<DateTimeOffset, string> pathFor,
        TimeSpan length,
        TimeSpan firstFrameTimeout,
        CancellationToken ct)
    {
        var first = await WaitForFirstFrameAsync(frames, firstFrameTimeout, ct);
        if (first is null)
        {
            return ClipCaptureResult.Skipped(cameraId, $"Không nhận được hình trong {firstFrameTimeout.TotalSeconds:0} giây.");
        }

        var (frame, width, height) = first.Value;
        var path = pathFor(_time.GetUtcNow());
        var partial = path + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        try
        {
            int written;
            using (var writer = new MjpegAviWriter(partial, width, height, _fps))
            {
                await WriteClipAsync(writer, frames, frame, length, ct);
                written = writer.FrameCount;
            }

            File.Move(partial, path);
            return new ClipCaptureResult(cameraId, path, written, null);
        }
        catch
        {
            TryDelete(partial);
            throw;
        }
    }

    private async Task WriteClipAsync(MjpegAviWriter writer, ChannelReader<CameraFrame> frames, CameraFrame first, TimeSpan length, CancellationToken ct)
    {
        var target = Math.Max(1, (int)Math.Round(length.TotalSeconds * _fps, MidpointRounding.AwayFromZero));
        var timeline = new FrameTimeline(_fps);
        var last = first.Jpeg;
        Write(writer, last, timeline.Next(TimeSpan.Zero), target);

        while (writer.FrameCount < target)
        {
            var remaining = length - _time.GetElapsedTime(first.Timestamp);
            if (remaining <= TimeSpan.Zero) break;

            var next = await ReadAsync(frames, remaining, ct);
            if (next is null) break;

            var at = _time.GetElapsedTime(first.Timestamp, next.Timestamp);
            if (at >= length) break;

            // Khung đổi độ phân giải giữa clip không ghi được vào cùng một stream AVI: bỏ qua.
            if (!JpegInfo.TryGetSize(next.Jpeg, out var w, out var h) || w != writer.Width || h != writer.Height) continue;

            last = next.Jpeg;
            Write(writer, last, timeline.Next(at), target);
        }

        Write(writer, last, target - writer.FrameCount, target);
    }

    private static void Write(MjpegAviWriter writer, byte[] jpeg, int copies, int target)
    {
        for (var i = 0; i < copies && writer.FrameCount < target; i++)
        {
            writer.WriteFrame(jpeg);
        }
    }

    private async Task<(CameraFrame Frame, int Width, int Height)?> WaitForFirstFrameAsync(
        ChannelReader<CameraFrame> frames, TimeSpan timeout, CancellationToken ct)
    {
        using var deadline = new CancellationTokenSource(timeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            while (true)
            {
                var frame = await frames.ReadAsync(linked.Token);
                if (JpegInfo.TryGetSize(frame.Jpeg, out var width, out var height)) return (frame, width, height);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    /// <summary>Khung kế tiếp, hoặc null nếu hết <paramref name="timeout"/> hay luồng đã đóng.</summary>
    private async Task<CameraFrame?> ReadAsync(ChannelReader<CameraFrame> frames, TimeSpan timeout, CancellationToken ct)
    {
        using var deadline = new CancellationTokenSource(timeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            return await frames.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // File ghi dở còn sót sẽ được ClipLibrary.DeleteExpired dọn sau một giờ.
        }
    }
}
