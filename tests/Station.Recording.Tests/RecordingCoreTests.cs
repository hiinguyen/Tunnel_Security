using MediaRecording;

namespace Station.Recording.Tests;

public sealed class JpegInfoTests
{
    [Fact]
    public void TryGetSize_reads_dimensions_from_the_frame_header()
    {
        Assert.True(JpegInfo.TryGetSize(Fixtures.Frame64x48, out var w, out var h));
        Assert.Equal((64, 48), (w, h));
    }

    [Fact]
    public void TryGetSize_rejects_non_jpeg_and_truncated_data()
    {
        Assert.False(JpegInfo.TryGetSize(new byte[] { 1, 2, 3, 4, 5 }, out _, out _));
        Assert.False(JpegInfo.TryGetSize(Fixtures.Frame64x48.AsSpan(0, 20), out _, out _));
    }
}

public sealed class FrameTimelineTests
{
    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Jittery_frames_at_the_target_rate_are_each_written_once()
    {
        var timeline = new FrameTimeline(15);
        var arrivals = new[] { 0, 60, 140, 195, 270, 330 }; // ~66.7 ms nhịp, lệch ±10 ms
        Assert.All(arrivals, ms => Assert.Equal(1, timeline.Next(Ms(ms))));
    }

    [Fact]
    public void Frames_arriving_faster_than_the_rate_are_dropped()
    {
        var timeline = new FrameTimeline(15);
        Assert.Equal(1, timeline.Next(Ms(0)));
        Assert.Equal(0, timeline.Next(Ms(20)));
        Assert.Equal(1, timeline.Next(Ms(67)));
    }

    [Fact]
    public void A_late_frame_is_repeated_to_fill_the_gap_so_duration_stays_real_time()
    {
        var timeline = new FrameTimeline(15);
        Assert.Equal(1, timeline.Next(Ms(0)));
        Assert.Equal(15, timeline.Next(TimeSpan.FromSeconds(1)));
    }
}

public sealed class MjpegStreamSplitterTests
{
    [Fact]
    public void Splits_frames_from_multipart_bytes_cut_at_arbitrary_points()
    {
        var a = Fixtures.Frame64x48;
        var b = Fixtures.Frame32x24;
        var stream = Concat(
            "--frame\r\nContent-Type: image/jpeg\r\n\r\n"u8.ToArray(), a,
            "\r\n--frame\r\nContent-Type: image/jpeg\r\n\r\n"u8.ToArray(), b, "\r\n"u8.ToArray());

        foreach (var chunkSize in new[] { 1, 2, 7, 64, stream.Length })
        {
            var splitter = new MjpegStreamSplitter();
            var frames = stream.Chunk(chunkSize).SelectMany(c => splitter.Append(c)).ToList();
            Assert.Equal(2, frames.Count);
            Assert.Equal(a, frames[0]);
            Assert.Equal(b, frames[1]);
        }
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
}

public sealed class MjpegAviWriterTests
{
    [Fact]
    public void Writes_a_complete_avi_with_index_and_patched_totals()
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(temp.Path);
        var path = Path.Combine(temp.Path, "out.avi");
        var odd = Fixtures.Frame64x48.Length % 2 == 1 ? Fixtures.Frame64x48 : Fixtures.Frame64x48.Append((byte)0).ToArray();

        long projected;
        using (var writer = new MjpegAviWriter(path, 64, 48, 15))
        {
            writer.WriteFrame(Fixtures.Frame64x48);
            writer.WriteFrame(odd); // khung lẻ byte phải được căn chẵn mà index vẫn đúng
            writer.WriteFrame(Fixtures.Frame64x48);
            projected = writer.ProjectedLength;
        }

        Assert.Equal(new FileInfo(path).Length, projected);
        var avi = AviFile.Read(path);
        Assert.Equal(avi.FileLength - 8, avi.RiffSize);
        Assert.Equal(3u, avi.TotalFrames);
        Assert.Equal(3u, avi.StreamLength);
        Assert.Equal(15u, avi.Rate);
        Assert.Equal((64, 48), (avi.Width, avi.Height));
        Assert.Equal(new[] { Fixtures.Frame64x48, odd, Fixtures.Frame64x48 }, avi.Frames);

        Assert.True(AviHeader.TryRead(path, out var header));
        Assert.Equal(new AviHeader(3, 15), header);
        Assert.Equal(TimeSpan.FromSeconds(0.2), header.Duration);
    }

    [Fact]
    public void AviHeader_rejects_files_that_are_not_avi()
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(temp.Path);
        var path = Path.Combine(temp.Path, "not.avi");
        File.WriteAllBytes(path, Fixtures.Frame64x48);

        Assert.False(AviHeader.TryRead(path, out _));
    }

    [Fact]
    public void Never_overwrites_an_existing_file()
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(temp.Path);
        var path = Path.Combine(temp.Path, "out.avi");
        File.WriteAllText(path, "keep");

        Assert.Throws<IOException>(() => new MjpegAviWriter(path, 64, 48, 15));
        Assert.Equal("keep", File.ReadAllText(path));
    }
}
