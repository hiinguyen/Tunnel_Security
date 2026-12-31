using System.Runtime.CompilerServices;

namespace Station.Recording.Tests;

internal static class Fixtures
{
    public static byte[] Frame64x48 { get; } = Load("frame-64x48.jpg");
    public static byte[] Frame32x24 { get; } = Load("frame-32x24.jpg");

    private static byte[] Load(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}

/// <summary>Đồng hồ điều khiển tay; timer chạy ngay để thời gian chờ kết nối lại không làm test chậm.</summary>
internal sealed class ManualClock : TimeProvider
{
    private long _ticks;
    private readonly DateTimeOffset _origin = new(2026, 12, 6, 9, 30, 0, TimeSpan.FromHours(7));

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref _ticks);
    public override DateTimeOffset GetUtcNow() => _origin.AddTicks(GetTimestamp()).ToUniversalTime();
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "ICT", "ICT");

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        System.CreateTimer(callback, state, TimeSpan.Zero, period);
}

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rec-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
    }
}

/// <summary>Đọc lại file AVI để kiểm tra cấu trúc RIFF do MjpegAviWriter ghi.</summary>
internal sealed class AviFile
{
    public required uint RiffSize { get; init; }
    public required long FileLength { get; init; }
    public required uint TotalFrames { get; init; }
    public required uint StreamLength { get; init; }
    public required uint Rate { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required List<byte[]> Frames { get; init; }

    public static AviFile Read(string path)
    {
        var data = File.ReadAllBytes(path);
        Assert.Equal("RIFF", FourCc(data, 0));
        Assert.Equal("AVI ", FourCc(data, 8));

        var avih = Find(data, "avih");
        var strh = Find(data, "strh");
        var movi = Find(data, "movi");       // vị trí fourcc 'movi'
        var idx1 = Find(data, "idx1");

        var frames = new List<byte[]>();
        var count = U32(data, idx1 + 4) / 16;
        for (var i = 0; i < count; i++)
        {
            var entry = idx1 + 8 + i * 16;
            Assert.Equal("00dc", FourCc(data, entry));
            var chunk = movi + (int)U32(data, entry + 8);
            var length = U32(data, entry + 12);
            Assert.Equal("00dc", FourCc(data, chunk));
            Assert.Equal(length, U32(data, chunk + 4));
            frames.Add(data.AsSpan(chunk + 8, (int)length).ToArray());
        }

        return new AviFile
        {
            RiffSize = U32(data, 4),
            FileLength = data.Length,
            TotalFrames = U32(data, avih + 8 + 16),
            Rate = U32(data, strh + 8 + 24),
            StreamLength = U32(data, strh + 8 + 32),
            Width = (int)U32(data, avih + 8 + 32),
            Height = (int)U32(data, avih + 8 + 36),
            Frames = frames,
        };
    }

    private static int Find(byte[] data, string fourCc)
    {
        var at = data.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(fourCc));
        Assert.True(at >= 0, $"thiếu '{fourCc}'");
        return at;
    }

    private static string FourCc(byte[] d, int at) => System.Text.Encoding.ASCII.GetString(d, at, 4);
    private static uint U32(byte[] d, int at) => BitConverter.ToUInt32(d, at);
}

internal static class FrameSources
{
    /// <summary>Phát lần lượt các khung, tua đồng hồ trước mỗi khung theo khoảng cho trước.</summary>
    public static async IAsyncEnumerable<byte[]> Timed(
        ManualClock clock, IEnumerable<(TimeSpan Gap, byte[] Frame)> frames,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var (gap, frame) in frames)
        {
            ct.ThrowIfCancellationRequested();
            clock.Advance(gap);
            yield return frame;
            await Task.Yield();
        }
    }

    public static IEnumerable<(TimeSpan, byte[])> Steady(byte[] frame, int count, int fps) =>
        Enumerable.Range(0, count).Select(i => (i == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(1.0 / fps), frame));
}
