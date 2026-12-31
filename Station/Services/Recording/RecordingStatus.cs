using System;
using System.Collections.Generic;

namespace Station.Services.Recording;

public enum RecordingState
{
    /// <summary>Đang kết nối tới luồng, chưa có khung nào.</summary>
    Connecting,
    /// <summary>Đang ghi khung vào file.</summary>
    Recording,
    /// <summary>Mất luồng, đang chờ kết nối lại; file hiện tại vẫn mở.</summary>
    Reconnecting,
    /// <summary>Người dùng dừng, mọi file đã đóng hoàn chỉnh.</summary>
    Stopped,
    /// <summary>Dừng vì lỗi không tự phục hồi được (ví dụ không ghi được ổ đĩa).</summary>
    Failed,
}

/// <summary>Ảnh chụp trạng thái một phiên ghi hình (bất biến, an toàn khi chuyển giữa các luồng).</summary>
public sealed record RecordingStatus(
    string CameraId,
    string CameraName,
    RecordingState State,
    DateTimeOffset StartedAt,
    long FramesWritten,
    long BytesWritten,
    string? CurrentFile,
    IReadOnlyList<string> Files,
    string? Error)
{
    public bool IsActive => State is RecordingState.Connecting or RecordingState.Recording or RecordingState.Reconnecting;
}
