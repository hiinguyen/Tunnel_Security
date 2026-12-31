using BackendV2.Gateway.Mqtt;

namespace BackendV2.Tests.Support;

/// <summary>Publisher giả ghi lại mọi bản tin đã đăng (kể cả hạn sống) để test kiểm đúng một lần, đúng nội dung.</summary>
internal sealed class FakeMqttPublisher : IMqttPublisher
{
    private readonly object _gate = new();
    private readonly List<PublishedMessage> _messages = [];

    public bool Connected { get; set; } = true;

    /// <summary>Khi khác null, mỗi lần đăng ném ngoại lệ này (mô phỏng broker/đường truyền lỗi).</summary>
    public Exception? FailWith { get; set; }

    public bool IsConnected => Connected;

    public IReadOnlyList<PublishedMessage> Messages
    {
        get
        {
            lock (_gate)
            {
                return _messages.ToList();
            }
        }
    }

    public Task PublishAsync(
        string topic, ReadOnlyMemory<byte> payload, MqttQos qos, bool retain, CancellationToken ct, TimeSpan? expiry = null)
    {
        if (!Connected)
        {
            throw new InvalidOperationException("not connected");
        }

        if (FailWith is { } failure)
        {
            throw failure;
        }

        lock (_gate)
        {
            _messages.Add(new PublishedMessage(topic, payload.ToArray(), qos, retain, expiry));
        }

        return Task.CompletedTask;
    }
}

internal sealed record PublishedMessage(string Topic, byte[] Payload, MqttQos Qos, bool Retain, TimeSpan? Expiry);
