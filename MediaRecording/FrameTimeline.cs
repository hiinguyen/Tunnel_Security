using System;

namespace MediaRecording;

/// <summary>
/// Đặt khung đến không đều lên trục thời gian cố định <c>fps</c> của file AVI, để thời lượng video
/// bằng thời gian thực: khung đến sớm hơn lịch thì bỏ, đến trễ (mạng chậm) thì lặp lại cho đủ chỗ trống.
/// Làm tròn tới khung gần nhất nên lệch nhịp dưới nửa khung không gây bỏ hay lặp.
/// </summary>
public sealed class FrameTimeline
{
    private readonly int _fps;
    private long _written;

    public FrameTimeline(int fps)
    {
        if (fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));
        _fps = fps;
    }

    /// <summary>Số lần cần ghi khung đến tại <paramref name="elapsed"/> tính từ khung đầu; 0 là bỏ khung.</summary>
    public int Next(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        var due = (long)Math.Round(elapsed.TotalSeconds * _fps, MidpointRounding.AwayFromZero) + 1;
        if (due <= _written) return 0;

        var count = (int)Math.Min(int.MaxValue, due - _written);
        _written = due;
        return count;
    }
}
