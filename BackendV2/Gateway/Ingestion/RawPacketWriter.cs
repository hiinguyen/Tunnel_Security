using BackendV2.Data;
using BackendV2.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BackendV2.Gateway.Ingestion;

/// <summary>Nơi cửa vào giao gói lạ để lưu lại.</summary>
public interface IRawPacketSink
{
    void Enqueue(RawPacket packet);
}

/// <summary>Lưu gói lạ để truy vết, và xóa gói quá hạn giữ (<see cref="RawPacketOptions.RetentionDays"/>).</summary>
public sealed class RawPacketWriter : TimeSeriesBatchWriter<RawPacket>, IRawPacketSink
{
    private const int BatchSize = 200;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeSeriesSchema _schema;
    private readonly TimeProvider _time;
    private readonly ILogger<RawPacketWriter> _logger;
    private readonly TimeSpan _retention;

    public RawPacketWriter(
        IOptions<RawPacketOptions> options, IServiceScopeFactory scopeFactory, TimeSeriesSchema schema, TimeProvider time,
        ILogger<RawPacketWriter> logger)
        : base(options.Value.Capacity, BatchSize, FlushInterval, scopeFactory, schema, time, logger)
    {
        _scopeFactory = scopeFactory;
        _schema = schema;
        _time = time;
        _logger = logger;
        _retention = TimeSpan.FromDays(Math.Max(1, options.Value.RetentionDays));
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(base.ExecuteAsync(stoppingToken), CleanupLoopAsync(stoppingToken));

    public async Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        if (scope.ServiceProvider.GetService<TimeSeriesDbContext>() is not { } db)
        {
            return 0;
        }

        await _schema.EnsureReadyAsync(db, ct);
        var cutoff = _time.GetUtcNow().UtcDateTime - _retention;
        return await db.RawPackets.Where(p => p.ReceivedAt < cutoff).ExecuteDeleteAsync(ct);
    }

    private async Task CleanupLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var deleted = await DeleteExpiredAsync(ct);
                if (deleted > 0)
                {
                    _logger.LogInformation("[RawPacketWriter] Deleted {Count} raw packets older than {Days} days", deleted, _retention.TotalDays);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("[RawPacketWriter] Cleanup failed, will retry in {Interval}: {Message}", CleanupInterval, ex.GetBaseException().Message);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await Task.Delay(CleanupInterval, _time, ct).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }
}
