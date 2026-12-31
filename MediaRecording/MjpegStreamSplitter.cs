using System;
using System.Collections.Generic;

namespace MediaRecording;

/// <summary>
/// Tách luồng byte MJPEG (HTTP multipart, pipe...) thành từng ảnh theo marker SOI <c>FF D8</c> và
/// EOI <c>FF D9</c>. Trong dữ liệu ảnh nén, byte FF luôn được đệm thành <c>FF 00</c> nên EOI không xuất
/// hiện giữa ảnh. Không dùng cho JPEG có thumbnail EXIF lồng bên trong.
/// </summary>
public sealed class MjpegStreamSplitter
{
    /// <summary>Bộ đệm vượt ngưỡng này nghĩa là luồng hỏng (không thấy EOI): bỏ để không phình RAM.</summary>
    public const int MaxPendingBytes = 8 * 1024 * 1024;

    private byte[] _buffer = new byte[256 * 1024];
    private int _count;

    public IReadOnlyList<byte[]> Append(ReadOnlySpan<byte> chunk)
    {
        EnsureCapacity(chunk.Length);
        chunk.CopyTo(_buffer.AsSpan(_count));
        _count += chunk.Length;

        var frames = new List<byte[]>();
        var consumed = ExtractFrames(frames);
        Compact(consumed);
        if (_count > MaxPendingBytes) _count = 0;
        return frames;
    }

    private int ExtractFrames(List<byte[]> frames)
    {
        var data = _buffer.AsSpan(0, _count);
        var pos = 0;
        while (true)
        {
            var start = IndexOfMarker(data, pos, 0xD8);
            if (start < 0) return LastPossibleMarkerStart(data, pos);

            var end = IndexOfMarker(data, start + 2, 0xD9);
            if (end < 0) return start;

            frames.Add(data.Slice(start, end + 2 - start).ToArray());
            pos = end + 2;
        }
    }

    // Không có SOI: giữ lại byte FF cuối (có thể là nửa đầu của marker bị cắt giữa hai lần đọc).
    private static int LastPossibleMarkerStart(ReadOnlySpan<byte> data, int pos) =>
        data.Length > pos && data[^1] == 0xFF ? data.Length - 1 : data.Length;

    private static int IndexOfMarker(ReadOnlySpan<byte> data, int from, byte marker)
    {
        for (var i = from; i + 1 < data.Length; i++)
        {
            if (data[i] == 0xFF && data[i + 1] == marker) return i;
        }
        return -1;
    }

    private void Compact(int consumed)
    {
        if (consumed <= 0) return;
        _count -= consumed;
        Buffer.BlockCopy(_buffer, consumed, _buffer, 0, _count);
    }

    private void EnsureCapacity(int extra)
    {
        var needed = _count + extra;
        if (needed <= _buffer.Length) return;
        Array.Resize(ref _buffer, Math.Max(needed, _buffer.Length * 2));
    }
}
