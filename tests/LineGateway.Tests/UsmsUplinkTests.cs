using LineGateway.Gi;
using LineGateway.MqttPart;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class UsmsUplinkTests : IDisposable
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(100);

    private readonly FakeTimeProvider _time = new(TestClock.Start);
    private readonly FakeMqttOut _mqtt = new();
    private readonly FakeLineIdentity _identity = new();
    private readonly DropCounters _drops = new();
    private readonly Sequencer _sequencer;
    private readonly CodeTableConverter _converter = new(CodeTable.Default);
    private readonly DataBatcher _batcher;

    public UsmsUplinkTests()
    {
        _sequencer = new Sequencer(boot: 3, _time);
        _batcher = new DataBatcher(_mqtt, _identity, _sequencer, _drops, _time, Window, maxItems: 200, codeTable: 1,
            NullLogger<DataBatcher>.Instance);
    }

    public void Dispose() => _batcher.Dispose();

    private UsmsUplink Create(int rawPerMinute = 60) =>
        new(_mqtt, _identity, _sequencer, _converter, _batcher, _drops, _time, rawPerMinute, NullLogger<UsmsUplink>.Instance);

    private static GiRecordUp Record(params GiValue[] values) => Rec.Measurement(7, TestClock.Start, values);

    private static GiJoinRequestUp Join(string piUid = "0A0B0C0D") =>
        new(piUid, "NH-7731", JoinReason.NewDevice, null, "10.0.1.12", TestClock.Start.AddSeconds(-5), 4, TestClock.Start);

    // ---- Dữ liệu ----

    [Fact]
    public async Task Backfill_record_is_dropped_and_counted_never_published()
    {
        var uplink = Create();
        var record = Record(Rec.Light(1)) with { IsBackfill = true };

        await uplink.HandleAsync(record, default);
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(1, _drops.Get(DropCounters.Backfill));
    }

    [Fact]
    public async Task Normal_measurement_waits_in_the_batch_and_goes_out_on_the_data_topic()
    {
        var uplink = Create();

        await uplink.HandleAsync(Record(Rec.Light(352.5f)), default);
        Assert.Empty(_mqtt.Sent);
        _time.Advance(Window);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("data"), sent.Topic);
        Assert.False(sent.AtLeastOnce);
    }

    [Fact]
    public async Task Urgent_record_is_published_at_once_on_event_with_qos1_and_a_30_second_expiry()
    {
        var uplink = Create();
        var record = Rec.Measurement(7, TestClock.Start, RecordPriority.Urgent, sourceTime: null, Rec.Light(1));

        await uplink.HandleAsync(record, default);

        var sent = Assert.Single(_mqtt.Sent);   // không chờ cửa sổ gộp
        Assert.Equal(TestIds.Topic("event"), sent.Topic);
        Assert.True(sent.AtLeastOnce);
        Assert.False(sent.Retain);
        Assert.Equal(TimeSpan.FromSeconds(30), sent.Expiry);
        Assert.Equal(UsmsValues.Measurement, Assert.Single(FakeMqttOut.Parse<UsmsItemsMessage>(sent).Items).Kind);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Single(_mqtt.Sent);              // và không có bản nào trên data
    }

    [Fact]
    public async Task Radar_intrusion_goes_out_at_once_as_an_event_while_the_count_still_rides_in_data()
    {
        var uplink = Create();

        await uplink.HandleAsync(Record(Rec.Radar(distanceM: 3.4f, objects: 2)), default);

        var evt = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("event"), evt.Topic);
        var item = Assert.Single(FakeMqttOut.Parse<UsmsItemsMessage>(evt).Items);
        Assert.Equal((UsmsValues.Event, 2101), (item.Kind, item.Code));

        _time.Advance(Window);
        Assert.Equal(TestIds.Topic("data"), _mqtt.Sent[1].Topic);
    }

    [Fact]
    public async Task Events_are_dropped_and_counted_when_the_broker_is_gone_not_queued()
    {
        _mqtt.IsConnected = false;
        var uplink = Create();
        var record = Rec.Measurement(7, TestClock.Start, RecordPriority.Urgent, null, Rec.Light(1), Rec.Water(2));

        await uplink.HandleAsync(record, default);
        _mqtt.IsConnected = true;
        await uplink.RepublishAsync(default);

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(1, _drops.Get(DropCounters.NoBroker));
    }

    [Fact]
    public async Task Non_finite_value_is_counted_under_nonfinite_and_sends_nothing()
    {
        var uplink = Create();

        await uplink.HandleAsync(Record(Rec.Light(float.NaN)), default);
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(1, _drops.Get(DropCounters.NonFinite));
    }

    // ---- raw ----

    [Fact]
    public async Task Unknown_type_is_published_on_raw_qos1_with_a_30_second_expiry_and_the_reason()
    {
        var uplink = Create();

        await uplink.HandleAsync(Record(Rec.Unknown(0x7E, [0, 0, 0, 0x40])), default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("raw"), sent.Topic);
        Assert.True(sent.AtLeastOnce);
        Assert.Equal(TimeSpan.FromSeconds(30), sent.Expiry);
        var raw = FakeMqttOut.Parse<UsmsRawMessage>(sent);
        Assert.Equal(("UNKNOWN_TYPE", (ushort)7, (int?)1, TestIds.Line), (raw.Reason, raw.Node, raw.CodeTable, raw.Gateway));
        Assert.Equal(new byte[] { 0x7E, 1, 4, 0, 0, 0, 0, 0x40 }, raw.Bytes);
    }

    [Fact]
    public async Task Raw_over_the_per_minute_limit_is_only_counted_and_the_window_reopens_after_a_minute()
    {
        var uplink = Create(rawPerMinute: 2);

        for (var i = 0; i < 3; i++)
        {
            await uplink.HandleAsync(Record(Rec.Unknown()), default);
        }

        Assert.Equal(2, _mqtt.On(TestIds.Topic("raw")).Count);
        Assert.Equal(1, _drops.Get(DropCounters.RawRate));

        _time.Advance(TimeSpan.FromSeconds(59));
        await uplink.HandleAsync(Record(Rec.Unknown()), default);
        Assert.Equal(2, _mqtt.On(TestIds.Topic("raw")).Count);
        Assert.Equal(2, _drops.Get(DropCounters.RawRate));

        _time.Advance(TimeSpan.FromSeconds(1));
        await uplink.HandleAsync(Record(Rec.Unknown()), default);
        Assert.Equal(3, _mqtt.On(TestIds.Topic("raw")).Count);
    }

    [Fact]
    public async Task Raw_limit_does_not_affect_good_data_in_the_same_record()
    {
        var uplink = Create(rawPerMinute: 0);

        await uplink.HandleAsync(Record(Rec.Light(1), Rec.Unknown()), default);
        _time.Advance(Window);

        Assert.Equal(1, _drops.Get(DropCounters.RawRate));
        Assert.Equal(TestIds.Topic("data"), Assert.Single(_mqtt.Sent).Topic);
    }

    // ---- link ----

    [Fact]
    public async Task Link_fact_is_published_retained_qos0_on_the_node_link_topic()
    {
        var uplink = Create();
        var fact = new GiLinkFactUp(7, LinkState.Up, LinkState.Unknown, TestClock.Start.AddSeconds(-10), null, "10.1.1.7", "0A0B0C0D", null,
            TestClock.Start);

        await uplink.HandleAsync(fact, default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("node/7/link"), sent.Topic);
        Assert.False(sent.AtLeastOnce);
        Assert.True(sent.Retain);
        Assert.Null(sent.Expiry);
        var link = FakeMqttOut.Parse<UsmsLinkMessage>(sent);
        Assert.Equal(("up", "unknown", "10.1.1.7", "0A0B0C0D"), (link.Lan, link.Rs485, link.Ip, link.UidLan));
        Assert.Equal(TestClock.Start.AddSeconds(-10).ToUnixTimeMilliseconds(), link.LanChangedAt);
        Assert.Null(link.Rs485ChangedAt);
    }

    [Fact]
    public async Task Reconnect_republishes_every_link_in_node_order_with_fresh_seq_and_only_the_latest_fact_per_node()
    {
        var uplink = Create();
        await uplink.HandleAsync(Rec.Link(9, TestClock.Start), default);
        await uplink.HandleAsync(Rec.Link(7, TestClock.Start), default);
        await uplink.HandleAsync(Rec.Link(7, TestClock.Start, LinkState.Down), default);
        var before = _mqtt.Sent.Count;

        await uplink.RepublishAsync(default);

        var again = _mqtt.Sent.Skip(before).ToList();
        Assert.Equal([TestIds.Topic("node/7/link"), TestIds.Topic("node/9/link")], again.Select(m => m.Topic));
        Assert.Equal(["down", "up"], again.Select(m => FakeMqttOut.Parse<UsmsLinkMessage>(m).Lan));
        Assert.All(again, m => Assert.True(m.Retain));
        Assert.Equal([3L, 4L], again.Select(m => FakeMqttOut.Parse<UsmsLinkMessage>(m).Seq));   // bản đăng lại là bản tin mới
    }

    [Fact]
    public async Task Periodic_link_republish_leaves_pending_joins_alone()
    {
        var uplink = Create();
        await uplink.HandleAsync(Rec.Link(7, TestClock.Start), default);
        await uplink.HandleAsync(Join(), default);
        var before = _mqtt.Sent.Count;

        await uplink.RepublishLinksAsync(default);

        Assert.Equal([TestIds.Topic("node/7/link")], _mqtt.Sent.Skip(before).Select(m => m.Topic));
    }

    // ---- join ----

    [Fact]
    public async Task Join_request_is_published_qos1_without_expiry_with_the_hardware_pair_reason_and_hello_count()
    {
        var uplink = Create();

        await uplink.HandleAsync(Join("0A0B0C0D"), default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("join"), sent.Topic);
        Assert.True(sent.AtLeastOnce);
        Assert.False(sent.Retain);
        Assert.Null(sent.Expiry);   // Phụ lục A Mục 3: mọi QoS 1 chiều lên có hạn sống, trừ join
        var join = FakeMqttOut.Parse<UsmsJoinMessage>(sent);
        Assert.Equal(("0A0B0C0D", "NH-7731", 1, "10.0.1.12", 4), (join.PiUid, join.NhUid, join.Reason, join.Ip, join.HelloCount));
        Assert.Equal(TestClock.Start.AddSeconds(-5).ToUnixTimeMilliseconds(), join.FirstHello);
    }

    [Fact]
    public async Task Join_is_republished_on_every_reconnect_until_the_assignment_is_accepted()
    {
        var uplink = Create();
        await uplink.HandleAsync(Join("0A0B0C0D"), default);

        await uplink.RepublishAsync(default);
        await uplink.RepublishAsync(default);
        Assert.Equal(3, _mqtt.On(TestIds.Topic("join")).Count);

        await uplink.HandleAsync(new GiAssignmentResultUp("0A0B0C0D", 7, Accepted: true, TestClock.Start), default);
        await uplink.RepublishAsync(default);

        Assert.Equal(3, _mqtt.On(TestIds.Topic("join")).Count);   // đã gắn thì thôi
    }

    [Fact]
    public async Task Rejected_assignment_keeps_the_join_pending_and_other_devices_are_unaffected()
    {
        var uplink = Create();
        await uplink.HandleAsync(Join("0A0B0C0D"), default);
        await uplink.HandleAsync(Join("01020304"), default);

        await uplink.HandleAsync(new GiAssignmentResultUp("0A0B0C0D", 7, Accepted: false, TestClock.Start), default);
        await uplink.HandleAsync(new GiAssignmentResultUp("01020304", 8, Accepted: true, TestClock.Start), default);
        var before = _mqtt.Sent.Count;
        await uplink.RepublishAsync(default);

        var again = _mqtt.Sent.Skip(before).ToList();
        Assert.Equal("0A0B0C0D", FakeMqttOut.Parse<UsmsJoinMessage>(Assert.Single(again)).PiUid);
    }

    [Fact]
    public async Task Join_hello_again_replaces_the_pending_request_instead_of_duplicating_it()
    {
        var uplink = Create();
        await uplink.HandleAsync(Join("0A0B0C0D"), default);
        await uplink.HandleAsync(Join("0A0B0C0D") with { HelloCount = 5 }, default);
        var before = _mqtt.Sent.Count;

        await uplink.RepublishAsync(default);

        var again = Assert.Single(_mqtt.Sent.Skip(before));
        Assert.Equal(5, FakeMqttOut.Parse<UsmsJoinMessage>(again).HelloCount);
    }

    [Fact]
    public async Task Join_survives_a_broker_outage_without_being_counted_as_dropped_and_goes_out_after_reconnect()
    {
        _mqtt.IsConnected = false;
        var uplink = Create();

        await uplink.HandleAsync(Join(), default);

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(0, _drops.Get(DropCounters.NoBroker));   // Phụ lục A Mục 9: join là ngoại lệ, được giữ

        _mqtt.IsConnected = true;
        await uplink.RepublishAsync(default);

        Assert.Equal(TestIds.Topic("join"), Assert.Single(_mqtt.Sent).Topic);
    }

    // ---- Sửa sau review ----

    [Fact]
    public async Task Raw_bigger_than_the_size_limit_is_only_counted()
    {
        var uplink = Create();

        await uplink.HandleAsync(Record(Rec.Unknown(0x7E, new byte[UsmsUplink.MaxRawBytes + 1])), default);

        Assert.Empty(_mqtt.Sent);
        Assert.Equal(1, _drops.Get(DropCounters.RawSize));
    }

    [Fact]
    public async Task Join_not_renewed_within_the_ttl_is_no_longer_republished()
    {
        var uplink = Create();
        await uplink.HandleAsync(Join(), default);
        _mqtt.Clear();

        _time.Advance(UsmsUplink.JoinTtl + TimeSpan.FromSeconds(1));
        await uplink.RepublishAsync(default);

        Assert.DoesNotContain(_mqtt.Sent, m => m.Topic == TestIds.Topic("join"));
    }
}
