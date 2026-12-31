using BackendV2.Gateway.Ingress;
using BackendV2.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace BackendV2.Tests.Ingress;

public class IngressCountersReporterTests
{
    [Fact]
    public async Task Logs_a_summary_once_a_minute_only_when_counters_changed()
    {
        var counters = new IngressCounters();
        var time = new FakeTimeProvider();
        var logger = new CapturingLogger<IngressCountersReporter>();
        using var reporter = new IngressCountersReporter(counters, time, logger);
        await reporter.StartAsync(CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(50);
        Assert.Empty(logger.Entries); // Chưa có gì thay đổi: im lặng.

        counters.Increment(IngressOutcome.Duplicate, 2);
        time.Advance(TimeSpan.FromMinutes(1));
        await WaitForAsync(() => logger.Entries.Count == 1);
        Assert.Contains("duplicate=2", logger.Entries[0].Message);
        Assert.Equal(LogLevel.Information, logger.Entries[0].Level);

        time.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(50);
        Assert.Single(logger.Entries);

        await reporter.StopAsync(CancellationToken.None);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not met in time");
            await Task.Delay(5);
        }
    }
}
