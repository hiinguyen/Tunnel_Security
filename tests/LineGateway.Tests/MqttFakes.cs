using System.Threading.Channels;
using LineGateway.Gi;
using LineGateway.MqttPart;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.Tests;

/// <summary>Cửa ra broker giả: ghi lại mọi bản tin đã "gửi được"; bật tắt kết nối và kết quả gửi để thử mất broker.</summary>
internal sealed class FakeMqttOut : IMqttOut
{
    private readonly List<MqttOut> _sent = [];
    private readonly List<Func<CancellationToken, Task>> _onConnected = [];

    public bool IsConnected { get; set; } = true;

    /// <summary>false: broker nhận lời nhưng gửi thất bại (như <c>TryPublishAsync</c> trả false).</summary>
    public bool Succeeds { get; set; } = true;

    /// <summary>Bản tin gửi thành công, theo thứ tự.</summary>
    public List<MqttOut> Sent
    {
        get { lock (_sent) return [.. _sent]; }
    }

    public void Clear()
    {
        lock (_sent) _sent.Clear();
    }

    public Task<bool> TryPublishAsync(MqttOut message, CancellationToken ct)
    {
        if (!IsConnected || !Succeeds)
        {
            return Task.FromResult(false);
        }

        lock (_sent) _sent.Add(message);
        return Task.FromResult(true);
    }

    public void OnConnected(Func<CancellationToken, Task> callback) => _onConnected.Add(callback);

    /// <summary>Giả lập "vừa nối lại broker": chạy mọi việc đã đăng ký qua <see cref="OnConnected"/>.</summary>
    public async Task RaiseConnectedAsync()
    {
        foreach (var callback in _onConnected)
        {
            await callback(CancellationToken.None);
        }
    }

    public List<MqttOut> On(string topic) => Sent.Where(m => m.Topic == topic).ToList();

    public static T Parse<T>(MqttOut message) where T : class
    {
        Assert.True(UsmsJson.TryDeserialize<T>(message.Payload, out var parsed, out var error), error);
        return parsed!;
    }
}

internal sealed class FakeLineIdentity : ILineIdentity
{
    public int? LineId { get; set; } = TestIds.Line;

    public string? StationCode { get; set; } = TestIds.Station;
}

/// <summary>GI giả: ghi lại mọi <see cref="GiDown"/> phần MQTT giao xuống; test tự đẩy <see cref="GiUp"/> lên qua <see cref="Uplink"/>.</summary>
internal sealed class FakeGatewayInterface : IGatewayInterface
{
    private readonly Channel<GiUp> _uplink = Channel.CreateUnbounded<GiUp>();
    private readonly List<GiDown> _sent = [];

    public ChannelReader<GiUp> Uplink => _uplink.Reader;

    public bool IsHealthy { get; set; } = true;

    public long DroppedUplink => 0;

    public (int Bound, int Pending) Counts => (0, 0);

    public IReadOnlyList<GiLinkFactUp> CurrentLinks() => [];

    public List<GiDown> Sent
    {
        get { lock (_sent) return [.. _sent]; }
    }

    public ValueTask SendAsync(GiDown message, CancellationToken ct)
    {
        lock (_sent) _sent.Add(message);
        return ValueTask.CompletedTask;
    }
}

internal static class TestIds
{
    public const int Line = 1;
    public const string Station = "ST-01";

    public static string Topic(string suffix) => $"usms/{Station}/gw/{Line}/{suffix}";
}

internal static class TestClock
{
    /// <summary>Mốc giả cố định (ms UTC của nó dùng để đối chiếu <c>ts</c> trong phong bì).</summary>
    public static readonly DateTimeOffset Start = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);
}

/// <summary>Dựng bản ghi GI và giá trị thô cho test.</summary>
internal static class Rec
{
    public static GiValue Light(float lux, byte ordinal = 1) => new((ushort)SensorTypeByte.Light, ordinal, new LightSensorValue(lux).ToBytes());

    public static GiValue Water(float depth, byte ordinal = 1) =>
        new((ushort)SensorTypeByte.WaterLevel, ordinal, new WaterLevelValue(depth).ToBytes());

    public static GiValue TempHum(float temp, float hum, byte ordinal = 1) =>
        new((ushort)SensorTypeByte.TemperatureHumidity, ordinal, new TemperatureHumidityValue(temp, hum).ToBytes());

    public static GiValue Radar(float distanceM, int objects = 1, byte ordinal = 1) =>
        new((ushort)SensorTypeByte.Radar, ordinal,
            new RadarValue([.. Enumerable.Range(0, objects).Select(i => new RadarObject(1, 2, 0, 0.5f, distanceM + i, 3))]).ToBytes());

    public static GiValue Unknown(byte type = 0x7E, byte[]? value = null) => new(type, 1, value ?? [0, 0, 0, 0x40]);

    public static GiRecordUp Measurement(ushort node, DateTimeOffset at, params GiValue[] values) =>
        Measurement(node, at, RecordPriority.Normal, sourceTime: null, values);

    public static GiRecordUp Measurement(ushort node, DateTimeOffset at, RecordPriority priority, DateTimeOffset? sourceTime,
        params GiValue[] values) =>
        new(node, "nh", RecordKind.Measurement, values, LinkChannel.Lan, priority, sourceTime, IsBackfill: false, at);

    public static GiRecordUp Heartbeat(ushort node, DateTimeOffset at, GsanHeartbeat heartbeat) =>
        new(node, "pi", RecordKind.BlockState, [new GiValue(0, 0, heartbeat.ToBytes())], LinkChannel.Lan, RecordPriority.Normal, null, false, at);

    public static GiLinkFactUp Link(ushort node, DateTimeOffset at, LinkState lan = LinkState.Up) =>
        new(node, lan, LinkState.Unknown, at, null, "10.1.1.7", "12345678", null, at);
}
