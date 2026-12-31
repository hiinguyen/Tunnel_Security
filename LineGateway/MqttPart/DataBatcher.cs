using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>
/// Gộp mục <c>meas</c>/<c>state</c> của mọi Node trong tuyến thành một gói <c>data</c> (Phụ lục A Mục 5.1, Tệp 06 Mục 2.3):
/// gửi khi cửa sổ gộp (100 ms 📐) hết tính từ mục đầu tiên, hoặc sớm hơn khi gói chạm giới hạn số mục.
/// QoS 0, không giữ lại; mất broker thì bỏ và đếm, không xếp hàng.
/// </summary>
public sealed class DataBatcher : IDisposable
{
    private readonly IMqttOut _mqtt;
    private readonly ILineIdentity _identity;
    private readonly Sequencer _sequencer;
    private readonly DropCounters _drops;
    private readonly TimeProvider _time;
    private readonly TimeSpan _window;
    private readonly int _maxItems;
    private readonly int _codeTable;
    private readonly ILogger<DataBatcher> _logger;
    private readonly object _gate = new();
    private List<UsmsItem> _pending = [];
    private ITimer? _timer;
    private long _published;

    public DataBatcher(IMqttOut mqtt, ILineIdentity identity, Sequencer sequencer, DropCounters drops, TimeProvider time,
        TimeSpan window, int maxItems, int codeTable, ILogger<DataBatcher> logger)
    {
        _mqtt = mqtt;
        _identity = identity;
        _sequencer = sequencer;
        _drops = drops;
        _time = time;
        _window = window;
        _maxItems = Math.Max(1, maxItems);
        _codeTable = codeTable;
        _logger = logger;
    }

    /// <summary>Gói đã gửi kể từ khi khởi động (để đo số gói/giây).</summary>
    public long Published => Interlocked.Read(ref _published);

    public void Add(UsmsItem item)
    {
        List<UsmsItem>? full = null;
        lock (_gate)
        {
            _pending.Add(item);
            if (_pending.Count >= _maxItems || _window <= TimeSpan.Zero)
            {
                full = TakeLocked();
            }
            else if (_pending.Count == 1)
            {
                _timer = _time.CreateTimer(_ => OnWindowElapsed(), null, _window, Timeout.InfiniteTimeSpan);
            }
        }

        if (full is not null)
        {
            _ = PublishAsync(full);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
        }
    }

    private void OnWindowElapsed()
    {
        List<UsmsItem> items;
        lock (_gate)
        {
            items = TakeLocked();
        }

        if (items.Count > 0)
        {
            _ = PublishAsync(items);
        }
    }

    private List<UsmsItem> TakeLocked()
    {
        _timer?.Dispose();
        _timer = null;
        var items = _pending;
        _pending = [];
        return items;
    }

    private async Task PublishAsync(List<UsmsItem> items)
    {
        try
        {
            if (_identity is not { LineId: { } line, StationCode: { } station } || !_mqtt.IsConnected)
            {
                _drops.Add(DropCounters.NoBroker, items.Count);
                return;
            }

            var message = _sequencer.Stamp(new UsmsItemsMessage { CodeTable = _codeTable, Items = items }, line);
            if (await _mqtt.TryPublishAsync(new MqttOut(UsmsTopics.Data(station, line), UsmsJson.Serialize(message), false, false),
                    CancellationToken.None))
            {
                Interlocked.Increment(ref _published);
            }
            else
            {
                _drops.Add(DropCounters.NoBroker, items.Count);
            }
        }
        catch (Exception ex)
        {
            _drops.Add(DropCounters.NoBroker, items.Count);
            _logger.LogWarning("[Data] batch of {Count} items dropped: {Error}", items.Count, ex.Message);
        }
    }
}
