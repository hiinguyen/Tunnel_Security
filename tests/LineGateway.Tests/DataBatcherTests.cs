using LineGateway.MqttPart;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class DataBatcherTests : IDisposable
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(100);

    private readonly FakeTimeProvider _time = new(TestClock.Start);
    private readonly FakeMqttOut _mqtt = new();
    private readonly FakeLineIdentity _identity = new();
    private readonly DropCounters _drops = new();
    private readonly List<DataBatcher> _batchers = [];

    public void Dispose() => _batchers.ForEach(b => b.Dispose());

    private DataBatcher Create(TimeSpan? window = null, int maxItems = 200, long boot = 17)
    {
        var batcher = new DataBatcher(_mqtt, _identity, new Sequencer(boot, _time), _drops, _time, window ?? Window, maxItems, codeTable: 1,
            NullLogger<DataBatcher>.Instance);
        _batchers.Add(batcher);
        return batcher;
    }

    private static UsmsItem Item(ushort node) => new() { Kind = UsmsValues.Measurement, Node = node, Block = "nh", ReceivedAt = 1 };

    private static UsmsItemsMessage Parse(MqttOut message) => FakeMqttOut.Parse<UsmsItemsMessage>(message);

    [Fact]
    public void Three_nodes_inside_the_window_become_exactly_one_data_publish()
    {
        var batcher = Create();

        batcher.Add(Item(1));
        _time.Advance(TimeSpan.FromMilliseconds(30));
        batcher.Add(Item(2));
        _time.Advance(TimeSpan.FromMilliseconds(30));
        batcher.Add(Item(3));
        Assert.Empty(_mqtt.Sent);                          // chưa hết 100 ms kể từ mục đầu tiên
        _time.Advance(TimeSpan.FromMilliseconds(40));

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("data"), sent.Topic);
        Assert.Equal([(ushort)1, (ushort)2, (ushort)3], Parse(sent).Items.Select(i => i.Node));
        Assert.Equal(1, batcher.Published);
    }

    [Fact]
    public void Data_is_qos0_not_retained_without_expiry_and_carries_the_envelope_and_code_table()
    {
        var batcher = Create(boot: 17);

        batcher.Add(Item(1));
        _time.Advance(Window);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.False(sent.AtLeastOnce);
        Assert.False(sent.Retain);
        Assert.Null(sent.Expiry);
        var message = Parse(sent);
        Assert.Equal(("1.0", TestIds.Line, 17L, 0L), (message.Version, message.Gateway, message.Boot, message.Seq));
        Assert.Equal(TestClock.Start.AddMilliseconds(100).ToUnixTimeMilliseconds(), message.Ts);
        Assert.Equal(1, message.CodeTable);
    }

    [Fact]
    public void Window_is_counted_from_the_first_item_and_the_next_item_opens_a_new_window()
    {
        var batcher = Create();
        batcher.Add(Item(1));
        _time.Advance(Window);
        Assert.Single(_mqtt.Sent);

        batcher.Add(Item(2));
        _time.Advance(TimeSpan.FromMilliseconds(99));
        Assert.Single(_mqtt.Sent);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Equal(2, _mqtt.Sent.Count);
        Assert.Equal([(ushort)2], Parse(_mqtt.Sent[1]).Items.Select(i => i.Node));
        Assert.Equal([0L, 1L], _mqtt.Sent.Select(m => Parse(m).Seq));
    }

    [Fact]
    public void Reaching_max_items_flushes_early_without_waiting_for_the_window()
    {
        var batcher = Create(maxItems: 3);

        batcher.Add(Item(1));
        batcher.Add(Item(2));
        Assert.Empty(_mqtt.Sent);
        batcher.Add(Item(3));

        var sent = Assert.Single(_mqtt.Sent);   // chưa hề tiến đồng hồ
        Assert.Equal(3, Parse(sent).Items.Count);
    }

    [Fact]
    public void A_full_batch_cancels_its_window_timer_so_no_empty_packet_follows()
    {
        var batcher = Create(maxItems: 2);
        batcher.Add(Item(1));
        batcher.Add(Item(2));

        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Single(_mqtt.Sent);
    }

    [Fact]
    public void Items_beyond_max_start_the_next_batch_instead_of_growing_the_first()
    {
        var batcher = Create(maxItems: 2);

        foreach (var node in Enumerable.Range(1, 5))
        {
            batcher.Add(Item((ushort)node));
        }

        _time.Advance(Window);

        Assert.Equal([2, 2, 1], _mqtt.Sent.Select(m => Parse(m).Items.Count));
    }

    [Fact]
    public void A_zero_window_publishes_every_item_at_once()
    {
        var batcher = Create(window: TimeSpan.Zero);

        batcher.Add(Item(1));
        batcher.Add(Item(2));

        Assert.Equal(2, _mqtt.Sent.Count);
    }

    [Fact]
    public void Broker_not_connected_drops_and_counts_every_item_without_throwing()
    {
        _mqtt.IsConnected = false;
        var batcher = Create();

        batcher.Add(Item(1));
        batcher.Add(Item(2));
        batcher.Add(Item(3));
        var exception = Record.Exception(() => _time.Advance(Window));

        Assert.Null(exception);
        Assert.Empty(_mqtt.Sent);
        Assert.Equal(3, _drops.Get(DropCounters.NoBroker));
        Assert.Equal(0, batcher.Published);
    }

    [Fact]
    public void Failed_publish_counts_the_whole_batch_as_dropped_and_does_not_queue_it()
    {
        _mqtt.Succeeds = false;
        var batcher = Create();
        batcher.Add(Item(1));
        batcher.Add(Item(2));
        _time.Advance(Window);
        Assert.Equal(2, _drops.Get(DropCounters.NoBroker));

        _mqtt.Succeeds = true;
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Empty(_mqtt.Sent);   // không xếp hàng: bản đã bỏ không quay lại
        Assert.Equal(0, batcher.Published);
    }

    [Fact]
    public void Gateway_without_an_identity_yet_drops_instead_of_publishing()
    {
        _identity.LineId = null;
        var batcher = Create();

        batcher.Add(Item(1));
        _time.Advance(Window);

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(1, _drops.Get(DropCounters.NoBroker));
    }

    [Fact]
    public void Dispose_stops_the_pending_window_timer()
    {
        var batcher = Create();
        batcher.Add(Item(1));

        batcher.Dispose();
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(_mqtt.Sent);
    }
}
