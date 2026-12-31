using System.Text.Json;
using System.Text.Json.Serialization;

namespace LineGateway.MqttPart;

/// <summary>Một lệnh còn phải nhớ: để không giao lại khi gặp lại <c>id</c>, và để báo INTERRUPTED sau khi khởi động lại.</summary>
public sealed record StoredCommand(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("state")] string? State,
    [property: JsonPropertyName("att")] int Attempts,
    [property: JsonPropertyName("code")] int? Code,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("until")] DateTimeOffset Until,
    [property: JsonPropertyName("rememberUntil")] DateTimeOffset RememberUntil);

/// <summary>
/// Lưu bền của phần MQTT (Tệp 06): <c>boot</c> và bảng lệnh còn hạn. Ghi tệp tạm rồi đổi tên (như LineCredentialsStore)
/// nên mất điện giữa chừng vẫn còn bản cũ đọc được. <c>boot</c> phải tăng và được ghi đĩa trước bản tin đầu tiên.
/// </summary>
public sealed class DurableStore
{
    private readonly string _path;
    private readonly ILogger<DurableStore> _logger;
    private readonly object _gate = new();
    private State _state;

    public DurableStore(string path, ILogger<DurableStore> logger)
    {
        _path = path;
        _logger = logger;
        _state = Read();
    }

    public long Boot => _state.Boot;

    /// <summary>
    /// Tăng <c>boot</c> và ghi đĩa. Tệp hỏng hoặc mất thì lấy số giây Unix hiện tại: luôn lớn hơn mọi bộ đếm cũ
    /// nên Station vẫn thấy <c>boot</c> mới và xoá bộ nhớ chống lặp của Gateway này.
    /// </summary>
    public long StartNewBoot(TimeProvider time)
    {
        lock (_gate)
        {
            var next = _state.Boot > 0 ? _state.Boot + 1 : Math.Max(1, time.GetUtcNow().ToUnixTimeSeconds());
            _state = _state with { Boot = next };
            Write(_state);
            return next;
        }
    }

    public IReadOnlyList<StoredCommand> Commands
    {
        get { lock (_gate) return _state.Commands; }
    }

    public void SaveCommands(IEnumerable<StoredCommand> commands)
    {
        lock (_gate)
        {
            _state = _state with { Commands = commands.ToList() };
            Write(_state);
        }
    }

    private State Read()
    {
        if (!File.Exists(_path))
        {
            return new State(0, []);
        }

        try
        {
            // Tệp thiếu khoá "commands" (sửa tay, bản cũ) cho Commands = null; CommandTracker duyệt danh sách này nên phải luôn có.
            var state = JsonSerializer.Deserialize<State>(File.ReadAllText(_path)) ?? new State(0, []);
            return state with { Commands = state.Commands ?? [] };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("[Store] {Path} unreadable ({Error}); starting a new boot from the clock", _path, ex.Message);
            return new State(0, []);
        }
    }

    private void Write(State state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temp = _path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, state);
            // Ép xuống đĩa trước khi đổi tên: mất điện ngay sau đó không được đưa boot cũ trở lại
            // (Station đang nhớ (gw, boot, seq) sẽ bỏ nhầm bản tin mới).
            file.Flush(flushToDisk: true);
        }

        File.Move(temp, _path, overwrite: true);
    }

    private sealed record State(
        [property: JsonPropertyName("boot")] long Boot,
        [property: JsonPropertyName("commands")] List<StoredCommand> Commands);
}
