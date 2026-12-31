using System.Net.WebSockets;
using System.Threading.Channels;
using BackendV2.Clips;
using BackendV2.Services;
using MediaRecording;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace BackendV2.Tests;

internal static class ClipFixtures
{
    public static readonly byte[] Frame64x48 = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "frame-64x48.jpg"));
    public static readonly byte[] Frame32x24 = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "frame-32x24.jpg"));
}

internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "clip-tests-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
    }
}

public sealed class ClipRecorderTests : IDisposable
{
    private const int Fps = 15;
    private static readonly TimeSpan Length = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan FirstFrameTimeout = TimeSpan.FromSeconds(5);

    private readonly TempDir _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 9, 30, 0, TimeSpan.Zero));
    private readonly Channel<CameraFrame> _frames = Channel.CreateUnbounded<CameraFrame>();

    public void Dispose() => _dir.Dispose();

    private string ClipPath => System.IO.Path.Combine(_dir.Path, "CAM-PI-01", "clip.avi");

    /// <summary>Khung đến tại các mốc giây tính từ bây giờ (đồng hồ giả không chạy, nên chỉ timestamp quyết định).</summary>
    private void Send(byte[] jpeg, params double[] atSeconds)
    {
        var start = _time.GetTimestamp();
        foreach (var s in atSeconds)
        {
            _frames.Writer.TryWrite(new CameraFrame(jpeg, start + (long)(s * _time.TimestampFrequency)));
        }
    }

    private static double[] Every(double fps, double fromSeconds, double toSeconds) =>
        Enumerable.Range(0, (int)Math.Round((toSeconds - fromSeconds) * fps)).Select(i => fromSeconds + i / fps).ToArray();

    private Task<ClipCaptureResult> Capture() =>
        new ClipRecorder(_time, Fps).CaptureAsync("CAM-PI-01", _frames.Reader, _ => ClipPath, Length, FirstFrameTimeout, CancellationToken.None);

    private static AviHeader Header(string path)
    {
        Assert.True(AviHeader.TryRead(path, out var header));
        return header;
    }

    [Fact]
    public async Task Steady_stream_gives_a_clip_of_exactly_the_configured_length()
    {
        Send(ClipFixtures.Frame64x48, Every(Fps, 0, 6));

        var result = await Capture();

        Assert.True(result.Saved);
        Assert.Equal(75, result.Frames);
        var header = Header(ClipPath);
        Assert.Equal(75, header.TotalFrames);
        Assert.Equal(TimeSpan.FromSeconds(5), header.Duration);
        Assert.False(File.Exists(ClipPath + ".part"));
    }

    [Fact]
    public async Task Faster_camera_is_thinned_to_the_clip_rate()
    {
        Send(ClipFixtures.Frame64x48, Every(30, 0, 6));

        var result = await Capture();

        Assert.Equal(75, result.Frames);
    }

    [Fact]
    public async Task Camera_that_freezes_mid_clip_is_padded_to_full_length()
    {
        Send(ClipFixtures.Frame64x48, Every(Fps, 0, 2));
        _frames.Writer.Complete();

        var result = await Capture();

        Assert.True(result.Saved);
        Assert.Equal(75, Header(ClipPath).TotalFrames);
    }

    [Fact]
    public async Task Frames_with_another_resolution_are_left_out()
    {
        Send(ClipFixtures.Frame64x48, Every(Fps, 0, 1));
        Send(ClipFixtures.Frame32x24, Every(Fps, 1, 6));

        var result = await Capture();

        Assert.Equal(75, result.Frames);
        Assert.Equal(75, Header(ClipPath).TotalFrames);
    }

    [Fact]
    public async Task Non_jpeg_messages_before_the_first_frame_are_ignored()
    {
        Send([1, 2, 3], 0);
        Send(ClipFixtures.Frame64x48, Every(Fps, 0, 6));

        var result = await Capture();

        Assert.True(result.Saved);
    }

    [Fact]
    public async Task Camera_without_frames_is_skipped_and_leaves_no_file()
    {
        var capture = Capture();
        for (var i = 0; i < 100 && !capture.IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10);
        }

        var result = await capture;

        Assert.False(result.Saved);
        Assert.Contains("Không nhận được hình", result.SkipReason);
        Assert.False(Directory.Exists(System.IO.Path.GetDirectoryName(ClipPath)));
    }
}

public sealed class ClipLibraryTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 6, 9, 30, 0, TimeSpan.Zero);

    private readonly TempDir _dir = new();
    private readonly ClipLibrary _library;

    public ClipLibraryTests() => _library = new ClipLibrary(_dir.Path);

    public void Dispose() => _dir.Dispose();

    private string WriteClip(string cameraId, DateTimeOffset at, int frames = 15)
    {
        var path = _library.NewClipPath(cameraId, at);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var writer = new MjpegAviWriter(path, 64, 48, 15))
        {
            for (var i = 0; i < frames; i++) writer.WriteFrame(ClipFixtures.Frame64x48);
        }
        return path;
    }

    [Fact]
    public void Clip_names_carry_camera_and_utc_time_and_never_collide()
    {
        var first = WriteClip("CAM-PI-01", T0);
        var second = _library.NewClipPath("CAM-PI-01", T0.ToOffset(TimeSpan.FromHours(7)));

        Assert.Equal("CAM-PI-01_20261206T093000Z.avi", Path.GetFileName(first));
        Assert.Equal("CAM-PI-01_20261206T093000Z_2.avi", Path.GetFileName(second));
    }

    [Fact]
    public void List_returns_newest_first_with_duration_and_size()
    {
        WriteClip("CAM-A", T0, frames: 75);
        WriteClip("CAM-B", T0.AddMinutes(15), frames: 30);

        var clips = _library.List(null, 10);

        Assert.Equal(["CAM-B", "CAM-A"], clips.Select(c => c.CameraId));
        Assert.Equal(2, clips[0].DurationSeconds);
        Assert.Equal(5, clips[1].DurationSeconds);
        Assert.Equal(T0, clips[1].CapturedAt);
        Assert.True(clips[1].SizeBytes > 0);
        Assert.Single(_library.List("CAM-A", 10));
        Assert.Empty(_library.List("CAM-NONE", 10));
    }

    [Theory]
    [InlineData("CAM-A", "..\\..\\settings.json")]
    [InlineData("CAM-A", "../CAM-B/CAM-B_20261206T093000Z.avi")]
    [InlineData("CAM-A", "CAM-B_20261206T093000Z.avi")]
    [InlineData("..", "CAM-A_20261206T093000Z.avi")]
    [InlineData("CAM-A", "CAM-A_20261206T093000Z.avi.part")]
    public void Resolve_rejects_anything_but_a_clip_of_that_camera(string cameraId, string fileName)
    {
        WriteClip("CAM-A", T0);
        WriteClip("CAM-B", T0);

        Assert.Null(_library.Resolve(cameraId, fileName));
    }

    [Fact]
    public void Resolve_finds_an_existing_clip()
    {
        var path = WriteClip("CAM-A", T0);

        Assert.Equal(path, _library.Resolve("CAM-A", Path.GetFileName(path)));
    }

    [Fact]
    public void Expired_clips_and_abandoned_partial_files_are_deleted()
    {
        var old = WriteClip("CAM-A", T0.AddDays(-8));
        var recent = WriteClip("CAM-A", T0.AddDays(-1));
        var orphan = Path.Combine(_dir.Path, "CAM-A", "CAM-A_20261201T000000Z.avi.part");
        File.WriteAllText(orphan, "x");
        File.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddHours(-2));

        var deleted = _library.DeleteExpired(T0.AddDays(-7), DateTimeOffset.UtcNow, NullLogger.Instance);

        Assert.Equal(2, deleted);
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(orphan));
        Assert.True(File.Exists(recent));
    }
}

public sealed class ClipSettingsTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string SettingsPath => Path.Combine(_dir.Path, "settings.json");

    [Fact]
    public void Default_settings_are_valid() => Assert.Empty(ClipSettings.Default.Validate());

    [Theory]
    [InlineData(0, 5, 7, "intervalMinutes")]
    [InlineData(1441, 5, 7, "intervalMinutes")]
    [InlineData(15, 0, 7, "clipSeconds")]
    [InlineData(15, 61, 7, "clipSeconds")]
    [InlineData(15, 5, 0, "retentionDays")]
    [InlineData(15, 5, 366, "retentionDays")]
    [InlineData(1, 60, 7, "clipSeconds")]
    public void Out_of_range_values_are_reported_by_field(int interval, int clip, int retention, string field)
    {
        var errors = new ClipSettings(true, interval, clip, retention).Validate();

        Assert.Equal([field], errors.Keys);
    }

    [Fact]
    public async Task Saved_settings_survive_a_restart_and_notify_listeners()
    {
        var store = new ClipSettingsStore(SettingsPath, NullLogger<ClipSettingsStore>.Instance);
        var changed = 0;
        store.Changed += () => changed++;
        var settings = new ClipSettings(false, 30, 10, 14);

        await store.SaveAsync(settings, CancellationToken.None);

        Assert.Equal(1, changed);
        Assert.Equal(settings, new ClipSettingsStore(SettingsPath, NullLogger<ClipSettingsStore>.Instance).Current);
    }

    [Fact]
    public async Task Invalid_settings_are_never_saved()
    {
        var store = new ClipSettingsStore(SettingsPath, NullLogger<ClipSettingsStore>.Instance);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(new ClipSettings(true, 0, 5, 7), CancellationToken.None));
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Corrupt_settings_file_falls_back_to_defaults()
    {
        File.WriteAllText(SettingsPath, "{ not json");

        Assert.Equal(ClipSettings.Default, new ClipSettingsStore(SettingsPath, NullLogger<ClipSettingsStore>.Instance).Current);
    }
}

public sealed class CameraRelayTapTests
{
    [Fact]
    public async Task Tap_receives_binary_frames_with_arrival_time_until_disposed()
    {
        var time = new FakeTimeProvider();
        var registry = new CameraRelayRegistry(time);
        var tap = registry.TapFrames("CAM-A");

        await registry.BroadcastAsync("CAM-A", [0xFF, 0xD8], WebSocketMessageType.Binary, CancellationToken.None);
        await registry.BroadcastAsync("CAM-A", "{}"u8.ToArray(), WebSocketMessageType.Text, CancellationToken.None);
        await registry.BroadcastAsync("CAM-B", [0xFF, 0xD9], WebSocketMessageType.Binary, CancellationToken.None);
        tap.Dispose();
        await registry.BroadcastAsync("CAM-A", [0xFF, 0xDA], WebSocketMessageType.Binary, CancellationToken.None);

        var frames = new List<CameraFrame>();
        await foreach (var frame in tap.Frames.ReadAllAsync()) frames.Add(frame);

        var only = Assert.Single(frames);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, only.Jpeg);
        Assert.Equal(time.GetTimestamp(), only.Timestamp);
    }
}
