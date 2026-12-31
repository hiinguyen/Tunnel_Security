using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Station.Services.Recording;

public static class RecordingPaths
{
    /// <summary>Thư mục gốc: Videos\Tunnel Security, mỗi camera một thư mục con.</summary>
    public static string RootFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Tunnel Security");

    public static string FolderFor(string cameraId) => Path.Combine(RootFolder, SafeFileName(cameraId));

    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return cleaned.Length == 0 ? "camera" : cleaned;
    }
}

/// <summary>
/// Quản lý các phiên ghi hình theo camera cho toàn ứng dụng. Phiên ghi sống độc lập với trang Xem video
/// (chuyển trang không dừng ghi); MainWindow gọi <see cref="StopAllAsync"/> khi đóng để mọi file AVI
/// được đóng hoàn chỉnh.
/// </summary>
public sealed class RecordingService
{
    /// <summary>Nhịp khung của file ghi, bằng nhịp camera Pi (camera_publisher.py mặc định 15 fps).</summary>
    public const int RecordingFps = 15;

    /// <summary>Không bắt đầu ghi khi ổ đĩa còn ít hơn mức này.</summary>
    public const long MinFreeBytes = 500L * 1024 * 1024;

    private readonly ConcurrentDictionary<string, CameraRecorder> _active = new(StringComparer.OrdinalIgnoreCase);

    public static RecordingService Instance { get; } = new();

    /// <summary>Phát khi một phiên đổi trạng thái. Gọi trên luồng nền.</summary>
    public event EventHandler<RecordingStatus>? StatusChanged;

    public bool IsRecording(string cameraId) => _active.ContainsKey(cameraId);

    public RecordingStatus? GetStatus(string cameraId) =>
        _active.TryGetValue(cameraId, out var recorder) ? recorder.Snapshot() : null;

    /// <exception cref="ArgumentException">Luồng camera không có URL ghi được.</exception>
    /// <exception cref="IOException">Ổ đĩa sắp đầy.</exception>
    public RecordingStatus Start(string cameraId, string cameraName, string streamUrl)
    {
        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri) || !CameraFrameSource.IsSupported(uri))
            throw new ArgumentException($"Camera {cameraId} không có luồng trực tiếp để ghi ({streamUrl}).");

        var folder = RecordingPaths.FolderFor(cameraId);
        EnsureFreeSpace(folder);

        var recorder = new CameraRecorder(cameraId, cameraName, folder, RecordingFps,
            ct => CameraFrameSource.ReadFramesAsync(uri, ct));
        if (!_active.TryAdd(cameraId, recorder))
            return _active[cameraId].Snapshot();

        recorder.StatusChanged += status => OnRecorderStatus(recorder, status);
        recorder.Start();
        var started = recorder.Snapshot();
        StatusChanged?.Invoke(this, started);
        return started;
    }

    /// <returns>Trạng thái cuối, hoặc null nếu camera không đang ghi.</returns>
    public async Task<RecordingStatus?> StopAsync(string cameraId)
    {
        if (!_active.TryRemove(cameraId, out var recorder)) return null;
        var final = await recorder.StopAsync().ConfigureAwait(false);
        StatusChanged?.Invoke(this, final);
        return final;
    }

    public Task StopAllAsync() => Task.WhenAll(_active.Keys.ToArray().Select(StopAsync));

    private void OnRecorderStatus(CameraRecorder recorder, RecordingStatus status)
    {
        if (status.IsActive)
        {
            StatusChanged?.Invoke(this, status);
            return;
        }
        // Phiên tự dừng vì lỗi đĩa: gỡ khỏi danh sách để nút trên giao diện trở về "Ghi hình".
        // Dừng do người dùng thì StopAsync đã gỡ và tự phát trạng thái cuối.
        if (_active.TryRemove(new KeyValuePair<string, CameraRecorder>(status.CameraId, recorder)))
            StatusChanged?.Invoke(this, status);
    }

    private static void EnsureFreeSpace(string folder)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(folder));
        if (string.IsNullOrEmpty(root)) return;
        var drive = new DriveInfo(root);
        if (drive.IsReady && drive.AvailableFreeSpace < MinFreeBytes)
            throw new IOException($"Ổ {drive.Name} chỉ còn {drive.AvailableFreeSpace / (1024 * 1024)} MB trống, không đủ để ghi hình.");
    }
}
