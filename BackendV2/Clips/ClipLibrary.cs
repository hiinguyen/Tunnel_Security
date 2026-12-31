using System.Globalization;
using System.Text.RegularExpressions;
using MediaRecording;

namespace BackendV2.Clips;

/// <summary>Một clip đã lưu.</summary>
public sealed record ClipInfo(string CameraId, string FileName, DateTimeOffset CapturedAt, long SizeBytes, double DurationSeconds);

/// <summary>
/// Thư mục clip: <c>&lt;root&gt;/&lt;cameraId&gt;/&lt;cameraId&gt;_yyyyMMddTHHmmssZ.avi</c> (giờ UTC trong tên file).
/// Mọi đường dẫn đến từ API đều qua kiểm tra tên ở đây, nên không thể trỏ ra ngoài thư mục gốc.
/// </summary>
public sealed partial class ClipLibrary
{
    public const string Extension = ".avi";

    /// <summary>Đuôi file đang ghi dở; đổi tên thành .avi khi ghi xong nên không bao giờ được liệt kê.</summary>
    public const string PartialExtension = ".avi.part";

    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";
    private static readonly TimeSpan OrphanPartAge = TimeSpan.FromHours(1);

    public ClipLibrary(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$")]
    private static partial Regex CameraIdPattern();

    [GeneratedRegex(@"^(?<cam>[A-Za-z0-9][A-Za-z0-9_-]{0,63})_(?<ts>\d{8}T\d{6}Z)(_\d+)?\.avi$")]
    private static partial Regex FileNamePattern();

    public static bool IsValidCameraId(string? cameraId) => cameraId is not null && CameraIdPattern().IsMatch(cameraId);

    public string FolderFor(string cameraId)
    {
        if (!IsValidCameraId(cameraId)) throw new ArgumentException($"Mã camera không hợp lệ cho tên thư mục: '{cameraId}'.", nameof(cameraId));
        return Path.Combine(Root, cameraId);
    }

    /// <summary>Đường dẫn file mới cho clip bắt đầu lúc <paramref name="startedAt"/>; thêm hậu tố _2, _3 nếu trùng giây.</summary>
    public string NewClipPath(string cameraId, DateTimeOffset startedAt)
    {
        var folder = FolderFor(cameraId);
        var stem = $"{cameraId}_{startedAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}";
        var path = Path.Combine(folder, stem + Extension);
        for (var n = 2; File.Exists(path) || File.Exists(path + ".part"); n++)
        {
            path = Path.Combine(folder, $"{stem}_{n}{Extension}");
        }
        return path;
    }

    /// <summary>Clip mới nhất trước, của một camera hoặc tất cả.</summary>
    public IReadOnlyList<ClipInfo> List(string? cameraId, int take)
    {
        if (!Directory.Exists(Root)) return [];

        IEnumerable<string> folders = cameraId is null
            ? Directory.EnumerateDirectories(Root).Where(d => IsValidCameraId(Path.GetFileName(d)))
            : IsValidCameraId(cameraId) && Directory.Exists(Path.Combine(Root, cameraId)) ? [Path.Combine(Root, cameraId)] : [];

        return folders
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*" + Extension))
            .Select(TryDescribe)
            .OfType<ClipInfo>()
            .OrderByDescending(c => c.CapturedAt)
            .ThenByDescending(c => c.FileName, StringComparer.Ordinal)
            .Take(take)
            .ToList();
    }

    /// <summary>Đường dẫn đầy đủ của clip nếu tên hợp lệ và file tồn tại.</summary>
    public string? Resolve(string cameraId, string fileName)
    {
        var match = FileNamePattern().Match(fileName);
        if (!IsValidCameraId(cameraId) || !match.Success || match.Groups["cam"].Value != cameraId) return null;

        var path = Path.GetFullPath(Path.Combine(Root, cameraId, fileName));
        return path.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(path) ? path : null;
    }

    public bool Delete(string cameraId, string fileName)
    {
        var path = Resolve(cameraId, fileName);
        if (path is null) return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Xóa clip chụp trước <paramref name="cutoff"/> và file ghi dở bị bỏ lại (backend tắt giữa chừng). Trả về số file đã xóa.</summary>
    public int DeleteExpired(DateTimeOffset cutoff, DateTimeOffset now, ILogger logger)
    {
        if (!Directory.Exists(Root)) return 0;

        var deleted = 0;
        foreach (var folder in Directory.EnumerateDirectories(Root).Where(d => IsValidCameraId(Path.GetFileName(d))))
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (!IsExpired(file, cutoff, now)) continue;
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "[Clips] Could not delete expired clip {File}", file);
                }
            }
        }
        return deleted;
    }

    private static bool IsExpired(string file, DateTimeOffset cutoff, DateTimeOffset now)
    {
        var name = Path.GetFileName(file);
        if (name.EndsWith(PartialExtension, StringComparison.Ordinal))
        {
            return new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero) < now - OrphanPartAge;
        }
        return TryParseCapturedAt(name, out var capturedAt) && capturedAt < cutoff;
    }

    private ClipInfo? TryDescribe(string path)
    {
        var name = Path.GetFileName(path);
        var match = FileNamePattern().Match(name);
        if (!match.Success || !TryParseCapturedAt(name, out var capturedAt)) return null;

        try
        {
            var size = new FileInfo(path).Length;
            var duration = AviHeader.TryRead(path, out var header) ? Math.Round(header.Duration.TotalSeconds, 2) : 0;
            return new ClipInfo(match.Groups["cam"].Value, name, capturedAt, size, duration);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // vừa bị xóa bởi dọn dẹp, hoặc đang bị khóa: bỏ qua trong danh sách lần này
        }
    }

    private static bool TryParseCapturedAt(string fileName, out DateTimeOffset capturedAt)
    {
        capturedAt = default;
        var match = FileNamePattern().Match(fileName);
        return match.Success && DateTimeOffset.TryParseExact(
            match.Groups["ts"].Value, TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out capturedAt);
    }
}
