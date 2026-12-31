using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MediaRecording;

/// <summary>
/// Ghi chuỗi ảnh JPEG thành file AVI 1.0 codec MJPG, không nén lại.
/// Mỗi khung là một chunk '00dc' trong LIST 'movi'; bảng chỉ mục 'idx1' và các trường tổng
/// (số khung, kích thước bộ đệm) được ghi khi Dispose. AVI 1.0 dùng offset 32 bit nên bên gọi
/// phải chia file trước khi vượt <see cref="MaxFileBytes"/>.
/// </summary>
public sealed class MjpegAviWriter : IDisposable
{
    /// <summary>Giới hạn an toàn cho AVI 1.0 (nhiều trình phát coi kích thước RIFF là số có dấu).</summary>
    public const long MaxFileBytes = 1L << 30;

    private const int IndexEntryBytes = 16;
    private const uint AvifHasIndex = 0x10;
    private const uint AviifKeyframe = 0x10;
    private const int BitsPerPixel = 24;

    private readonly FileStream _file;
    private readonly BinaryWriter _w;
    private readonly int _fps;
    private readonly List<(uint Offset, uint Length)> _index = new();

    private long _riffSizePos;
    private long _avihMaxBytesPerSecPos;
    private long _avihTotalFramesPos;
    private long _avihBufferSizePos;
    private long _strhLengthPos;
    private long _strhBufferSizePos;
    private long _moviSizePos;
    private long _moviTypePos;
    private uint _largestFrame;
    private bool _finished;

    public MjpegAviWriter(string path, int width, int height, int fps)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Kích thước khung không hợp lệ.");
        if (fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));

        FilePath = path;
        Width = width;
        Height = height;
        _fps = fps;
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        _w = new BinaryWriter(_file, Encoding.ASCII, leaveOpen: true);
        WriteHeaders();
    }

    public string FilePath { get; }
    public int Width { get; }
    public int Height { get; }
    public int FrameCount => _index.Count;

    /// <summary>Kích thước file nếu đóng ngay bây giờ (gồm cả bảng chỉ mục).</summary>
    public long ProjectedLength => _file.Position + 8 + (long)_index.Count * IndexEntryBytes;

    public void WriteFrame(ReadOnlySpan<byte> jpeg)
    {
        if (_finished) throw new ObjectDisposedException(nameof(MjpegAviWriter));
        if (jpeg.IsEmpty) throw new ArgumentException("Khung rỗng.", nameof(jpeg));

        var offset = checked((uint)(_file.Position - _moviTypePos));
        var length = (uint)jpeg.Length;
        WriteFourCc("00dc");
        _w.Write(length);
        _w.Write(jpeg);
        if ((length & 1) == 1) _w.Write((byte)0); // chunk RIFF luôn căn chẵn

        _index.Add((offset, length));
        if (length > _largestFrame) _largestFrame = length;
    }

    public void Dispose()
    {
        if (_finished) return;
        _finished = true;
        try
        {
            EndList(_moviSizePos);
            WriteIndex();
            PatchTotals();
            _w.Flush();
        }
        finally
        {
            _w.Dispose();
            _file.Dispose();
        }
    }

    private void WriteHeaders()
    {
        WriteFourCc("RIFF");
        _riffSizePos = Placeholder();
        WriteFourCc("AVI ");

        var hdrl = BeginList("hdrl");
        WriteMainHeader();
        var strl = BeginList("strl");
        WriteStreamHeader();
        WriteStreamFormat();
        EndList(strl);
        EndList(hdrl);

        _moviSizePos = BeginList("movi");
        _moviTypePos = _file.Position - 4; // offset trong idx1 tính từ fourcc 'movi'
    }

    private void WriteMainHeader()
    {
        WriteFourCc("avih");
        _w.Write(56u);
        _w.Write((uint)(1_000_000 / _fps)); // dwMicroSecPerFrame
        _avihMaxBytesPerSecPos = Placeholder();
        _w.Write(0u);                       // dwPaddingGranularity
        _w.Write(AvifHasIndex);             // dwFlags
        _avihTotalFramesPos = Placeholder();
        _w.Write(0u);                       // dwInitialFrames
        _w.Write(1u);                       // dwStreams
        _avihBufferSizePos = Placeholder();
        _w.Write((uint)Width);
        _w.Write((uint)Height);
        for (var i = 0; i < 4; i++) _w.Write(0u); // dwReserved
    }

    private void WriteStreamHeader()
    {
        WriteFourCc("strh");
        _w.Write(56u);
        WriteFourCc("vids");
        WriteFourCc("MJPG");
        _w.Write(0u);         // dwFlags
        _w.Write((ushort)0);  // wPriority
        _w.Write((ushort)0);  // wLanguage
        _w.Write(0u);         // dwInitialFrames
        _w.Write(1u);         // dwScale
        _w.Write((uint)_fps); // dwRate: fps = dwRate / dwScale
        _w.Write(0u);         // dwStart
        _strhLengthPos = Placeholder();
        _strhBufferSizePos = Placeholder();
        _w.Write(uint.MaxValue); // dwQuality: mặc định
        _w.Write(0u);            // dwSampleSize: khung có kích thước thay đổi
        _w.Write((short)0);
        _w.Write((short)0);
        _w.Write((short)Width);
        _w.Write((short)Height);
    }

    private void WriteStreamFormat()
    {
        WriteFourCc("strf");
        _w.Write(40u);          // BITMAPINFOHEADER
        _w.Write(40u);          // biSize
        _w.Write(Width);
        _w.Write(Height);
        _w.Write((ushort)1);    // biPlanes
        _w.Write((ushort)BitsPerPixel);
        WriteFourCc("MJPG");    // biCompression
        _w.Write((uint)(Width * Height * BitsPerPixel / 8));
        _w.Write(0);            // biXPelsPerMeter
        _w.Write(0);            // biYPelsPerMeter
        _w.Write(0u);           // biClrUsed
        _w.Write(0u);           // biClrImportant
    }

    private void WriteIndex()
    {
        WriteFourCc("idx1");
        _w.Write((uint)(_index.Count * IndexEntryBytes));
        foreach (var (offset, length) in _index)
        {
            WriteFourCc("00dc");
            _w.Write(AviifKeyframe); // MJPEG: khung nào cũng là khung khóa
            _w.Write(offset);
            _w.Write(length);
        }
    }

    private void PatchTotals()
    {
        var end = _file.Position;
        var frames = (uint)_index.Count;
        var buffer = _largestFrame + 8;
        Patch(_riffSizePos, (uint)(end - _riffSizePos - 4));
        Patch(_avihMaxBytesPerSecPos, (uint)Math.Min(uint.MaxValue, (ulong)_largestFrame * (ulong)_fps));
        Patch(_avihTotalFramesPos, frames);
        Patch(_avihBufferSizePos, buffer);
        Patch(_strhLengthPos, frames);
        Patch(_strhBufferSizePos, buffer);
        _file.Position = end;
    }

    private long BeginList(string type)
    {
        WriteFourCc("LIST");
        var sizePos = Placeholder();
        WriteFourCc(type);
        return sizePos;
    }

    private void EndList(long sizePos)
    {
        var end = _file.Position;
        Patch(sizePos, (uint)(end - sizePos - 4));
        _file.Position = end;
    }

    private long Placeholder()
    {
        var pos = _file.Position;
        _w.Write(0u);
        return pos;
    }

    private void Patch(long pos, uint value)
    {
        _file.Position = pos;
        _w.Write(value);
    }

    private void WriteFourCc(string fourCc) => _w.Write(Encoding.ASCII.GetBytes(fourCc));
}
