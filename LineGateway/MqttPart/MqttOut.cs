using System.Collections.Concurrent;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>Một bản tin đi ra broker. <paramref name="Expiry"/> là Message Expiry của MQTT v5.</summary>
public sealed record MqttOut(string Topic, byte[] Payload, bool AtLeastOnce, bool Retain, TimeSpan? Expiry = null);

/// <summary>
/// Cửa ra broker của phần MQTT. Không xếp hàng khi mất broker (Phụ lục A Mục 5.3): trả false để bên gọi bỏ và đếm,
/// trừ <c>join</c> và <c>cmd/state</c> còn hạn là hai thứ bên gọi tự giữ lại.
/// </summary>
public interface IMqttOut
{
    bool IsConnected { get; }

    Task<bool> TryPublishAsync(MqttOut message, CancellationToken ct);

    /// <summary>Việc cần làm ngay sau mỗi lần (tái) kết nối: đăng status, mọi link, join chờ, cmd/state còn hạn.</summary>
    void OnConnected(Func<CancellationToken, Task> callback);
}

/// <summary>Bộ đếm bản bị bỏ theo nhánh, công bố trong trường <c>drop</c> của status.</summary>
public sealed class DropCounters
{
    public const string NoBroker = "no_broker";
    public const string Backfill = "backfill";
    public const string RawRate = "raw_rate";
    public const string QueueFull = "queue_full";
    public const string NonFinite = "nonfinite";
    public const string BadCommand = "bad_command";
    public const string DownlinkFull = "downlink_full";
    public const string RawSize = "raw_size";

    private readonly ConcurrentDictionary<string, long> _counts = new();

    public void Add(string name, long count = 1) => _counts.AddOrUpdate(name, count, (_, c) => c + count);

    public long Get(string name) => _counts.TryGetValue(name, out var c) ? c : 0;

    public Dictionary<string, long> Snapshot() => new(_counts);
}

/// <summary>
/// Đóng khoá chung <c>v</c>, <c>gw</c>, <c>boot</c>, <c>seq</c>, <c>ts</c>. Một bộ đếm <c>seq</c> cho mọi chủ đề,
/// bắt đầu từ 0 mỗi lần <c>boot</c> tăng, để Station loại bản lặp QoS 1 theo (gw, boot, seq).
/// </summary>
public sealed class Sequencer(long boot, TimeProvider time)
{
    private long _seq = -1;

    public long Boot => boot;

    public T Stamp<T>(T message, int gateway) where T : UsmsUpMessage
    {
        message.Version = UsmsVersion.Current;
        message.Gateway = gateway;
        message.Boot = boot;
        message.Seq = Interlocked.Increment(ref _seq);
        message.Ts = time.GetUtcNow().ToUnixTimeMilliseconds();
        return message;
    }
}
