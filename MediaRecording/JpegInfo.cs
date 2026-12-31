using System;

namespace MediaRecording;

/// <summary>Đọc kích thước ảnh từ header JPEG mà không giải mã ảnh.</summary>
public static class JpegInfo
{
    private const byte MarkerPrefix = 0xFF;
    private const byte StartOfImage = 0xD8;
    private const byte StartOfScan = 0xDA;
    private const byte EndOfImage = 0xD9;

    public static bool IsJpeg(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[0] == MarkerPrefix && data[1] == StartOfImage;

    /// <summary>
    /// Duyệt các đoạn header theo trường độ dài của chúng tới marker SOFn (C0..CF trừ C4, C8, CC),
    /// nơi chứa chiều cao và chiều rộng. Trả false nếu gặp SOS/EOI trước, hoặc dữ liệu bị cắt.
    /// </summary>
    public static bool TryGetSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        if (!IsJpeg(data)) return false;

        var i = 2;
        while (i + 1 < data.Length)
        {
            if (data[i] != MarkerPrefix) return false;
            while (i + 1 < data.Length && data[i + 1] == MarkerPrefix) i++; // byte FF đệm
            if (i + 1 >= data.Length) return false;

            var marker = data[i + 1];
            i += 2;
            if (marker == StartOfScan || marker == EndOfImage) return false;
            if (IsStandalone(marker)) continue;
            if (i + 2 > data.Length) return false;

            var segmentLength = ReadUInt16BigEndian(data, i);
            if (segmentLength < 2) return false;

            if (IsStartOfFrame(marker))
            {
                if (i + 7 > data.Length) return false;
                height = ReadUInt16BigEndian(data, i + 3);
                width = ReadUInt16BigEndian(data, i + 5);
                return width > 0 && height > 0;
            }
            i += segmentLength;
        }
        return false;
    }

    private static bool IsStandalone(byte marker) => marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7);

    private static bool IsStartOfFrame(byte marker) =>
        marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;

    private static int ReadUInt16BigEndian(ReadOnlySpan<byte> data, int offset) => (data[offset] << 8) | data[offset + 1];
}
