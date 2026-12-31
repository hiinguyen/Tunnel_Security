namespace BackendV2.Gateway.Mqtt;

public enum MqttQos
{
    AtMostOnce = 0,
    AtLeastOnce = 1
}

/// <summary>Gửi bản tin lên broker. Ném <see cref="InvalidOperationException"/> khi đang mất kết nối.</summary>
public interface IMqttPublisher
{
    bool IsConnected { get; }

    /// <summary>
    /// <paramref name="expiry"/> (MQTT v5 Message Expiry) để broker bỏ bản tin quá hạn thay vì giao muộn;
    /// null là không đặt hạn. Topic thuộc cây <c>usms/</c> được gắn thêm User Property <c>ct=json</c>.
    /// </summary>
    Task PublishAsync(string topic, ReadOnlyMemory<byte> payload, MqttQos qos, bool retain, CancellationToken ct, TimeSpan? expiry = null);
}

/// <summary>Sự thật kết nối broker tại một thời điểm: đang nối hay không, và từ lúc nào.</summary>
public readonly record struct BrokerConnectionFact(bool IsConnected, DateTimeOffset Since);

/// <summary>Cho sức khoẻ biết Station mất broker từ lúc nào (luật "mất broker 10 s thì mọi tuyến Chưa biết").</summary>
public interface IBrokerConnectionState
{
    BrokerConnectionFact Current { get; }
}

/// <summary>Xử lý một bản tin nhận được. Phải tự bắt lỗi, không được làm sập vòng nhận MQTT.</summary>
public interface IMqttMessageHandler
{
    Task HandleAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken ct);
}

/// <summary>
/// Bộ xử lý cây <c>ts/</c> cũ. Ở Legacy nó là <see cref="IMqttMessageHandler"/>; ở V1 cửa vào <c>usms/</c> chuyển cho nó
/// phần cây cũ còn dùng (gia nhập Node chưa gắn, cấp tuyến, trạng thái Gateway cũ) tới bước B9/B11.
/// </summary>
public interface ILegacyMessageHandler : IMqttMessageHandler
{
}
