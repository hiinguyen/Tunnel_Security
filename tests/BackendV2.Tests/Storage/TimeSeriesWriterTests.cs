using BackendV2.Data;
using BackendV2.Gateway;
using BackendV2.Gateway.Ingestion;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BackendV2.Tests.Storage;

public sealed class TimeSeriesWriterTests : IAsyncDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeTimeProvider _time = new(GatewayTestHost.T0);
    private readonly Outage _outage = new();
    private readonly ServiceProvider _provider;

    public TimeSeriesWriterTests()
    {
        var services = new ServiceCollection();
        services.AddDbContext<TimeSeriesDbContext>(o => o.UseSqlite(_folder.Sqlite("ts.db")).AddInterceptors(_outage));
        _provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        _folder.Dispose();
    }

    /// <summary>Mô phỏng CSDL chết: mọi lần ghi ném lỗi kết nối cho tới khi được bật lại.</summary>
    private sealed class Outage : SaveChangesInterceptor
    {
        private int _failures;

        public volatile bool IsDown;

        public int Failures => Volatile.Read(ref _failures);

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!IsDown)
            {
                return ValueTask.FromResult(result);
            }

            Interlocked.Increment(ref _failures);
            throw new TimeoutException("database is down");
        }
    }

    private TimeSeriesSchema Schema() => new(NullLogger<TimeSeriesSchema>.Instance);

    private ReadingWriter Readings(int capacity = 1000, int batchSize = 10) => new(
        Options.Create(new ReadingWriterOptions { Capacity = capacity, BatchSize = batchSize, FlushIntervalMs = 5 }),
        _provider.GetRequiredService<IServiceScopeFactory>(), Schema(), _time, NullLogger<ReadingWriter>.Instance);

    private RawPacketWriter RawPackets(int retentionDays) => new(
        Options.Create(new RawPacketOptions { RetentionDays = retentionDays }),
        _provider.GetRequiredService<IServiceScopeFactory>(), Schema(), _time, NullLogger<RawPacketWriter>.Instance);

    private static Reading Row(int value, string sensorId = "L1-N3-temp-1") =>
        new() { SensorId = sensorId, NodeId = "L1-N3", Value = value, Timestamp = GatewayTestHost.T0.UtcDateTime };

    private async Task<List<double>> StoredAsync()
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TimeSeriesDbContext>().Readings.OrderBy(r => r.Id).Select(r => r.Value).ToListAsync();
    }

    [Fact]
    public async Task Long_outage_loses_nothing_and_everything_is_stored_when_the_database_is_back()
    {
        var writer = Readings();
        _outage.IsDown = true;
        await writer.StartAsync(CancellationToken.None);
        for (var i = 0; i < 35; i++)
        {
            writer.Enqueue(Row(i));
        }

        // Bản cũ bỏ lô sau vài lần thử; ở đây CSDL lỗi hơn 10 lần liên tiếp.
        await Eventually.TrueAsync(() =>
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            return _outage.Failures > 10;
        }, "the writer has retried more than 10 times");
        _outage.IsDown = false;

        await Eventually.TrueAsync(() =>
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            return writer.Written == 35;
        }, "all rows are written");
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(Enumerable.Range(0, 35).Select(i => (double)i), await StoredAsync());
        Assert.Equal((0, 0), (writer.Dropped, writer.Lost));
    }

    [Fact]
    public async Task Row_the_database_rejects_does_not_block_or_lose_the_others()
    {
        var writer = Readings(batchSize: 10);
        for (var i = 0; i < 10; i++)
        {
            writer.Enqueue(i == 4 ? Row(i, sensorId: null!) : Row(i));
        }

        await writer.StartAsync(CancellationToken.None);
        await Eventually.TrueAsync(() => writer.Written + writer.Lost == 10, "the batch is processed");
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(1, writer.Lost);
        Assert.Equal([0, 1, 2, 3, 5, 6, 7, 8, 9], await StoredAsync());
    }

    [Fact]
    public async Task Full_queue_drops_the_oldest_rows_and_counts_them()
    {
        var writer = Readings(capacity: 5);
        for (var i = 0; i < 8; i++)
        {
            writer.Enqueue(Row(i));
        }

        await writer.StartAsync(CancellationToken.None);
        await Eventually.TrueAsync(() => writer.Written == 5, "the queue is written");
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(3, writer.Dropped);
        Assert.Equal([3, 4, 5, 6, 7], await StoredAsync());
    }

    [Fact]
    public async Task Rows_still_queued_are_written_on_shutdown()
    {
        var writer = Readings();
        await writer.StartAsync(CancellationToken.None);
        writer.Enqueue(Row(0));
        await Eventually.TrueAsync(() => writer.Written == 1, "the writer is running");

        writer.Enqueue(Row(1));
        writer.Enqueue(Row(2));
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal([0, 1, 2], await StoredAsync());
    }

    [Fact]
    public async Task Rows_are_written_even_when_the_station_stops_before_the_background_loop_ran()
    {
        var writer = Readings();
        writer.Enqueue(Row(1));

        await writer.StopAsync(CancellationToken.None);

        Assert.Equal([1], await StoredAsync());
    }

    [Fact]
    public async Task Row_the_database_rejects_on_shutdown_does_not_lose_the_others()
    {
        var writer = Readings();
        _outage.IsDown = true;
        await writer.StartAsync(CancellationToken.None);
        for (var i = 0; i < 25; i++)
        {
            writer.Enqueue(i == 3 ? Row(i, sensorId: null!) : Row(i));
        }

        await Eventually.TrueAsync(() => _outage.Failures > 0, "a write has failed");
        _outage.IsDown = false;
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(Enumerable.Range(0, 25).Where(i => i != 3).Select(i => (double)i), await StoredAsync());
        Assert.Equal((24, 1), (writer.Written, writer.Lost));
    }

    [Fact]
    public async Task Raw_packets_are_kept_until_the_retention_expires()
    {
        var writer = RawPackets(retentionDays: 7);
        await writer.StartAsync(CancellationToken.None);
        writer.Enqueue(Packet(age: TimeSpan.FromDays(8)));
        writer.Enqueue(Packet(age: TimeSpan.FromDays(6)));
        await Eventually.TrueAsync(() => writer.Written == 2, "both packets are written");
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(1, await writer.DeleteExpiredAsync(CancellationToken.None));

        await using var scope = _provider.CreateAsyncScope();
        var left = await scope.ServiceProvider.GetRequiredService<TimeSeriesDbContext>().RawPackets.SingleAsync();
        Assert.Equal(GatewayTestHost.T0.AddDays(-6).UtcDateTime, left.ReceivedAt);
        Assert.Equal([1, 2, 3], left.Bytes);
    }

    private static RawPacket Packet(TimeSpan age) => new()
    {
        ReceivedAt = (GatewayTestHost.T0 - age).UtcDateTime, LineId = 1, Node = 3, Reason = "BAD_CRC", Bytes = [1, 2, 3]
    };
}
