using LineGateway.MqttPart;
using Microsoft.Extensions.Time.Testing;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class SequencerTests
{
    private readonly FakeTimeProvider _time = new(TestClock.Start);

    [Fact]
    public void Seq_starts_at_zero_and_strictly_increases_across_message_types()
    {
        var sequencer = new Sequencer(boot: 17, _time);

        var messages = new UsmsUpMessage[]
        {
            new UsmsItemsMessage(), new UsmsLinkMessage(), new UsmsJoinMessage(), new UsmsCommandStateMessage(), new UsmsRawMessage()
        };
        var seqs = messages.Select(m => sequencer.Stamp(m, 1).Seq).ToList();

        Assert.Equal([0L, 1, 2, 3, 4], seqs);   // một bộ đếm chung cho mọi chủ đề
    }

    [Fact]
    public void Envelope_carries_version_gateway_boot_and_gateway_clock()
    {
        var sequencer = new Sequencer(boot: 17, _time);
        _time.Advance(TimeSpan.FromMilliseconds(1234));

        var stamped = sequencer.Stamp(new UsmsItemsMessage { Version = "9.9", Gateway = 99, Boot = 5, Seq = 77, Ts = 1 }, gateway: 3);

        Assert.Equal("1.0", stamped.Version);
        Assert.Equal(3, stamped.Gateway);
        Assert.Equal(17, stamped.Boot);
        Assert.Equal(0, stamped.Seq);   // seq cũ trong tin bị ghi đè, không thừa hưởng
        Assert.Equal(TestClock.Start.ToUnixTimeMilliseconds() + 1234, stamped.Ts);
        Assert.Equal(17, sequencer.Boot);
    }

    [Fact]
    public void Envelope_keys_appear_on_the_wire_as_v_gw_boot_seq_ts()
    {
        var sequencer = new Sequencer(boot: 4, _time);

        var json = System.Text.Encoding.UTF8.GetString(UsmsJson.Serialize(sequencer.Stamp(new UsmsItemsMessage(), 2)));

        Assert.StartsWith($"{{\"v\":\"1.0\",\"gw\":2,\"boot\":4,\"seq\":0,\"ts\":{TestClock.Start.ToUnixTimeMilliseconds()}", json);
    }

    [Fact]
    public void A_new_sequencer_for_a_new_boot_restarts_seq_at_zero()
    {
        var first = new Sequencer(boot: 1, _time);
        first.Stamp(new UsmsItemsMessage(), 1);
        first.Stamp(new UsmsItemsMessage(), 1);

        var second = new Sequencer(boot: 2, _time);

        Assert.Equal(0, second.Stamp(new UsmsItemsMessage(), 1).Seq);
    }

    [Fact]
    public async Task Concurrent_stamps_never_repeat_a_seq()
    {
        var sequencer = new Sequencer(boot: 1, _time);

        var seqs = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(
            () => Enumerable.Range(0, 500).Select(__ => sequencer.Stamp(new UsmsItemsMessage(), 1).Seq).ToList())));

        var all = seqs.SelectMany(s => s).ToList();
        Assert.Equal(4000, all.Distinct().Count());
        Assert.Equal(3999, all.Max());
    }
}

public class DropCountersTests
{
    [Fact]
    public void Counts_accumulate_per_branch_and_unknown_branches_read_zero()
    {
        var drops = new DropCounters();

        drops.Add(DropCounters.NoBroker);
        drops.Add(DropCounters.NoBroker, 4);
        drops.Add(DropCounters.Backfill);

        Assert.Equal(5, drops.Get(DropCounters.NoBroker));
        Assert.Equal(1, drops.Get(DropCounters.Backfill));
        Assert.Equal(0, drops.Get(DropCounters.RawRate));
        Assert.Equal(new Dictionary<string, long> { ["no_broker"] = 5, ["backfill"] = 1 }, drops.Snapshot());
    }
}
