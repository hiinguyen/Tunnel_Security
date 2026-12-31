using System.Text.Json;

namespace BackendV2.Clips;

/// <summary>
/// Giữ <see cref="ClipSettings"/> trong file JSON cạnh thư mục clip, để lịch ghi còn nguyên sau khi backend khởi động lại.
/// Ghi qua file tạm rồi đổi tên để file không bao giờ bị ghi dở.
/// </summary>
public sealed class ClipSettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _path;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private volatile ClipSettings _current;

    public ClipSettingsStore(string path, ILogger<ClipSettingsStore> logger)
    {
        _path = path;
        _current = Load(path, logger);
    }

    public ClipSettings Current => _current;

    /// <summary>Phát sau khi cấu hình mới đã được lưu.</summary>
    public event Action? Changed;

    public async Task SaveAsync(ClipSettings settings, CancellationToken ct)
    {
        if (settings.Validate().Count > 0) throw new ArgumentException("Cấu hình clip không hợp lệ.", nameof(settings));

        await _writeGate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(settings, Json), ct);
            File.Move(temp, _path, overwrite: true);
            _current = settings;
        }
        finally
        {
            _writeGate.Release();
        }

        Changed?.Invoke();
    }

    private static ClipSettings Load(string path, ILogger logger)
    {
        if (!File.Exists(path)) return ClipSettings.Default;

        try
        {
            var loaded = JsonSerializer.Deserialize<ClipSettings>(File.ReadAllText(path), Json);
            if (loaded is not null && loaded.Validate().Count == 0) return loaded;
            logger.LogWarning("[Clips] {Path} has out-of-range values; using defaults until settings are saved again", path);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "[Clips] Could not read {Path}; using defaults until settings are saved again", path);
        }

        return ClipSettings.Default;
    }
}
