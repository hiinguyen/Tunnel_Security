using System;
using System.Buffers.Binary;
using System.IO;

namespace MediaRecording;

/// <summary>Số khung và tốc độ khung đọc từ header 'avih' của một file AVI.</summary>
public readonly record struct AviHeader(int TotalFrames, double FramesPerSecond)
{
    // RIFF(12) + LIST hdrl(12) + 'avih' và kích thước chunk (8): dữ liệu avih (56 byte) bắt đầu ở byte 32,
    // tiếp theo là LIST strl (12) rồi 'strh' (8): dữ liệu strh bắt đầu ở byte 108.
    private const int AvihDataOffset = 32;
    private const int StrlListOffset = AvihDataOffset + 56;
    private const int StrhDataOffset = StrlListOffset + 20;
    private const int HeaderBytes = StrhDataOffset + 28;

    public TimeSpan Duration => FramesPerSecond > 0
        ? TimeSpan.FromSeconds(TotalFrames / FramesPerSecond)
        : TimeSpan.Zero;

    /// <summary>Đọc header của file do <see cref="MjpegAviWriter"/> (hay AVI 1.0 cùng bố cục) ghi; false nếu không phải AVI hợp lệ.</summary>
    public static bool TryRead(string path, out AviHeader header)
    {
        header = default;
        Span<byte> buf = stackalloc byte[HeaderBytes];
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (file.ReadAtLeast(buf, HeaderBytes, throwOnEndOfStream: false) < HeaderBytes) return false;
        }

        if (!buf[..4].SequenceEqual("RIFF"u8) || !buf[8..12].SequenceEqual("AVI "u8)
            || !buf[20..24].SequenceEqual("hdrl"u8) || !buf[24..28].SequenceEqual("avih"u8)
            || !buf[(StrlListOffset + 8)..(StrlListOffset + 12)].SequenceEqual("strl"u8)
            || !buf[(StrlListOffset + 12)..(StrlListOffset + 16)].SequenceEqual("strh"u8))
        {
            return false;
        }

        // Tốc độ chính xác là dwRate / dwScale của strh; dwMicroSecPerFrame của avih bị làm tròn xuống micro giây.
        var totalFrames = BinaryPrimitives.ReadUInt32LittleEndian(buf[(AvihDataOffset + 16)..]);
        var scale = BinaryPrimitives.ReadUInt32LittleEndian(buf[(StrhDataOffset + 20)..]);
        var rate = BinaryPrimitives.ReadUInt32LittleEndian(buf[(StrhDataOffset + 24)..]);
        if (scale == 0 || rate == 0 || totalFrames > int.MaxValue) return false;

        header = new AviHeader((int)totalFrames, (double)rate / scale);
        return true;
    }
}
