using System.Runtime.CompilerServices;
using MediaRecording;
using Station.Services.Recording;

namespace Station.Recording.Tests;

public sealed class CameraRecorderTests : IDisposable
{
    private const int Fps = 15;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly TempFolder _temp = new();
    private readonly ManualClock _clock = new();

    public void Dispose() => _temp.Dispose();

    private CameraRecorder Recorder(Func<int, CancellationToken, IAsyncEnumerable<byte[]>> sourceByAttempt, long maxFileBytes = MjpegAviWriter.MaxFileBytes)
    {
        var attempt = 0;
        return new CameraRecorder("CAM-PI-01", "Pi", _temp.Path, Fps,
            ct => sourceByAttempt(Interlocked.Increment(ref attempt), ct), _clock, maxFileBytes);
    }

    /// <summary>Lần kết nối đầu phát các khung đã cho; các lần sau treo tới khi bị hủy (camera im lặng).</summary>
    private Func<int, CancellationToken, IAsyncEnumerable<byte[]>> Once(IEnumerable<(TimeSpan, byte[])> frames) =>
        (attempt, ct) => attempt == 1 ? FrameSources.Timed(_clock, frames, ct) : Silent(ct);

    private static async IAsyncEnumerable<byte[]> Silent([EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        yield break;
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Điều kiện chờ không xảy ra.");
            await Task.Delay(10);
        }
    }

    private static async Task<RecordingStatus> RecordUntil(CameraRecorder recorder, long frames)
    {
        recorder.Start();
        await WaitUntil(() => recorder.Snapshot().FramesWritten >= frames);
        return await recorder.StopAsync();
    }

    [Fact]
    public async Task Steady_stream_is_saved_as_one_playable_file()
    {
        var recorder = Recorder(Once(FrameSources.Steady(Fixtures.Frame64x48, 30, Fps)));

        var final = await RecordUntil(recorder, 30);

        Assert.Equal(RecordingState.Stopped, final.State);
        var file = Assert.Single(final.Files);
        Assert.Matches(@"CAM-PI-01_20261206_093000\.avi$", file);
        Assert.Equal(30u, AviFile.Read(file).TotalFrames);
        Assert.Equal(new FileInfo(file).Length, final.BytesWritten);
    }

    [Fact]
    public async Task Short_stall_is_filled_with_repeated_frames_to_keep_real_time_duration()
    {
        var frames = FrameSources.Steady(Fixtures.Frame64x48, 10, Fps)
            .Append((TimeSpan.FromSeconds(1), Fixtures.Frame64x48));
        var recorder = Recorder(Once(frames));

        var final = await RecordUntil(recorder, 25);

        Assert.Equal(25u, AviFile.Read(Assert.Single(final.Files)).TotalFrames);
    }

    [Fact]
    public async Task Long_outage_starts_a_new_file_named_after_the_resume_time()
    {
        var frames = FrameSources.Steady(Fixtures.Frame64x48, 5, Fps)
            .Append((TimeSpan.FromSeconds(30), Fixtures.Frame64x48));
        var recorder = Recorder(Once(frames));

        var final = await RecordUntil(recorder, 6);

        Assert.Equal(2, final.Files.Count);
        Assert.Equal(5u, AviFile.Read(final.Files[0]).TotalFrames);
        Assert.Equal(1u, AviFile.Read(final.Files[1]).TotalFrames);
        Assert.Matches(@"_20261206_093030\.avi$", final.Files[1]);
    }

    [Fact]
    public async Task Resolution_change_starts_a_new_file_with_the_new_size()
    {
        var frames = FrameSources.Steady(Fixtures.Frame64x48, 3, Fps)
            .Concat(Enumerable.Repeat((TimeSpan.FromSeconds(1.0 / Fps), Fixtures.Frame32x24), 3));
        var recorder = Recorder(Once(frames));

        var final = await RecordUntil(recorder, 6);

        Assert.Equal(2, final.Files.Count);
        var second = AviFile.Read(final.Files[1]);
        Assert.Equal((32, 24), (second.Width, second.Height));
        Assert.Matches(@"_093000_2\.avi$", final.Files[1]);
    }

    [Fact]
    public async Task Files_are_split_before_reaching_the_size_limit()
    {
        const long limit = 6_000; // khoảng 4 khung 1 KB mỗi file
        var recorder = Recorder(Once(FrameSources.Steady(Fixtures.Frame64x48, 12, Fps)), limit);

        var final = await RecordUntil(recorder, 12);

        Assert.True(final.Files.Count >= 3);
        Assert.All(final.Files, f => Assert.True(new FileInfo(f).Length <= limit));
        Assert.Equal(12u, (uint)final.Files.Sum(f => AviFile.Read(f).TotalFrames));
    }

    [Fact]
    public async Task Reconnects_after_a_network_error_and_keeps_recording()
    {
        var states = new List<RecordingState>();
        var recorder = Recorder((attempt, ct) => attempt switch
        {
            1 => Failing(ct),
            2 => FrameSources.Timed(_clock, FrameSources.Steady(Fixtures.Frame64x48, 3, Fps), ct),
            _ => Silent(ct),
        });
        recorder.StatusChanged += s => { lock (states) states.Add(s.State); };

        var final = await RecordUntil(recorder, 3);

        Assert.Equal(RecordingState.Stopped, final.State);
        Assert.Contains(RecordingState.Reconnecting, states);
        Assert.Contains(RecordingState.Recording, states);
        Assert.Equal(3u, AviFile.Read(Assert.Single(final.Files)).TotalFrames);
    }

    [Fact]
    public async Task Unwritable_folder_fails_the_session_instead_of_retrying()
    {
        File.WriteAllText(_temp.Path, "a file where the folder should be");
        try
        {
            var recorder = Recorder(Once(FrameSources.Steady(Fixtures.Frame64x48, 3, Fps)));
            recorder.Start();
            await WaitUntil(() => recorder.Snapshot().State == RecordingState.Failed);

            var status = recorder.Snapshot();
            Assert.Contains("Không ghi được file video", status.Error);
            Assert.Empty(status.Files);
        }
        finally
        {
            File.Delete(_temp.Path);
        }
    }

    private static async IAsyncEnumerable<byte[]> Failing([EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        throw new System.Net.WebSockets.WebSocketException("mất kết nối");
#pragma warning disable CS0162 // iterator cần ít nhất một yield
        yield break;
#pragma warning restore CS0162
    }
}
