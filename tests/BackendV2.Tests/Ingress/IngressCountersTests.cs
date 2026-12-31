using BackendV2.Gateway.Ingress;

namespace BackendV2.Tests.Ingress;

public class IngressCountersTests
{
    [Fact]
    public void Counts_per_outcome_and_snapshots_them_sorted()
    {
        var counters = new IngressCounters();

        counters.Increment(IngressOutcome.Duplicate);
        counters.Increment(IngressOutcome.Accepted);
        counters.Increment(IngressOutcome.Accepted);

        Assert.Equal(2, counters.Get(IngressOutcome.Accepted));
        Assert.Equal(0, counters.Get(IngressOutcome.Join));
        Assert.Equal(["accepted", "duplicate"], counters.Snapshot().Keys);
    }

    [Fact]
    public void Concurrent_increments_are_not_lost()
    {
        var counters = new IngressCounters();

        Parallel.For(0, 10_000, _ => counters.Increment(IngressOutcome.Accepted));

        Assert.Equal(10_000, counters.Get(IngressOutcome.Accepted));
    }

    [Fact]
    public void Summary_is_produced_only_when_something_changed()
    {
        var counters = new IngressCounters();
        Assert.Null(counters.TakeSummaryIfChanged());

        counters.Increment(IngressOutcome.Accepted, 3);
        counters.Increment(IngressOutcome.Duplicate);
        var first = counters.TakeSummaryIfChanged();

        Assert.NotNull(first);
        Assert.Contains("accepted=3", first);
        Assert.Contains("duplicate=1", first);
        Assert.Null(counters.TakeSummaryIfChanged());

        counters.Increment(IngressOutcome.Duplicate);
        Assert.Contains("duplicate=2", counters.TakeSummaryIfChanged());
    }

    [Fact]
    public void Raw_reason_is_folded_into_known_names()
    {
        Assert.Equal("raw:UNKNOWN_TYPE", IngressOutcome.Raw("UNKNOWN_TYPE"));
        Assert.Equal("raw:BAD_FORMAT", IngressOutcome.Raw("BAD_FORMAT"));
        Assert.Equal("raw:NO_FORMAT", IngressOutcome.Raw("NO_FORMAT"));
        Assert.Equal("raw:other", IngressOutcome.Raw("whatever the gateway sends"));
        Assert.Equal("raw:other", IngressOutcome.Raw(null));
    }

    [Fact]
    public void Number_of_distinct_names_is_capped()
    {
        var counters = new IngressCounters();

        for (var i = 0; i < 500; i++)
        {
            counters.Increment($"junk-{i}");
        }

        Assert.True(counters.Snapshot().Count <= IngressCounters.MaxNames + 1);
        Assert.Equal(500, counters.Snapshot().Values.Sum());
    }
}
