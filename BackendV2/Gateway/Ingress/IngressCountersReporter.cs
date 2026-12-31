namespace BackendV2.Gateway.Ingress;

/// <summary>Mỗi phút ghi một dòng log tóm tắt <see cref="IngressCounters"/> nếu có bộ đếm đổi (không có gì đổi thì im lặng).</summary>
public sealed class IngressCountersReporter(IngressCounters counters, TimeProvider time, ILogger<IngressCountersReporter> logger)
    : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                Report();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal void Report()
    {
        if (counters.TakeSummaryIfChanged() is { } summary)
        {
            logger.LogInformation("[Ingress] counters: {Summary}", summary);
        }
    }
}
