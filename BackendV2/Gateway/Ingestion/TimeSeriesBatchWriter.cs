using System.Threading.Channels;
using BackendV2.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BackendV2.Gateway.Ingestion;

/// <summary>
/// Ghi chuỗi thời gian theo lô, không để CSDL chậm hay chết ảnh hưởng luồng nhận MQTT (Tệp 00 Mục 5.9).
/// CSDL lỗi thì giữ nguyên lô đang ghi và thử lại mãi, giãn cách tăng dần tới <see cref="MaxRetryDelay"/>; dữ liệu mới dồn vào
/// hàng đợi RAM có giới hạn và được ghi bù khi CSDL trở lại. Chỉ mất dữ liệu trong ba trường hợp, đều có bộ đếm và log:
/// hàng đợi đầy (bỏ bản cũ nhất), CSDL từ chối chính dòng đó (sai kiểu, vi phạm ràng buộc), và tiến trình dừng khi CSDL còn chết.
/// </summary>
public abstract class TimeSeriesBatchWriter<T> : BackgroundService where T : class
{
    private static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShutdownDrainTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    private readonly int _batchSize;
    private readonly TimeSpan _flushInterval;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeSeriesSchema _schema;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly string _name;
    private readonly Channel<T> _queue;

    // Lô đã lấy khỏi hàng đợi mà chưa ghi xong; chỉ luồng ghi chạm vào.
    private readonly Stack<List<T>> _pending = new();
    private long _dropped;
    private long _written;
    private long _lost;
    private long _reportedDrops;

    protected TimeSeriesBatchWriter(
        int capacity, int batchSize, TimeSpan flushInterval, IServiceScopeFactory scopeFactory, TimeSeriesSchema schema,
        TimeProvider time, ILogger logger)
    {
        _batchSize = batchSize;
        _flushInterval = flushInterval;
        _scopeFactory = scopeFactory;
        _schema = schema;
        _time = time;
        _logger = logger;
        _name = GetType().Name;
        _queue = Channel.CreateBounded<T>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            _ => Interlocked.Increment(ref _dropped));
    }

    public long Written => Interlocked.Read(ref _written);

    /// <summary>Số dòng bị bỏ vì hàng đợi đầy.</summary>
    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>Số dòng bị CSDL từ chối, hoặc không kịp ghi khi dừng.</summary>
    public long Lost => Interlocked.Read(ref _lost);

    public int QueueLength => _queue.Reader.Count;

    public void Enqueue(T row) => _queue.Writer.TryWrite(row);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (QueueLength > 0 && ExecuteTask is null or { IsCompleted: true })
        {
            // Dừng quá sớm thì vòng nền có thể chưa từng được chạy, nên chưa ai ghi nốt hàng đợi.
            using var timeout = new CancellationTokenSource(ShutdownDrainTimeout);
            await DrainOnShutdownAsync([], timeout.Token);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Lần ghi đang dở lúc dừng được cho thêm thời gian thay vì bị hủy giữa chừng: hủy sau khi CSDL đã nhận sẽ ghi trùng.
        using var writes = new CancellationTokenSource();
        await using var grace = stoppingToken.Register(() => writes.CancelAfter(ShutdownDrainTimeout));
        var batch = new List<T>(_batchSize);
        try
        {
            while (await _queue.Reader.WaitToReadAsync(stoppingToken))
            {
                await FillAsync(batch, stoppingToken);
                _pending.Push([.. batch]);
                batch.Clear();
                await StoreWithRetryAsync(writes.Token, stoppingToken);
                ReportDrops();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dừng bình thường: phần còn lại được ghi nốt bên dưới.
        }

        await DrainOnShutdownAsync(batch, writes.Token);
    }

    private async Task FillAsync(List<T> batch, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + _flushInterval;
        while (true)
        {
            while (batch.Count < _batchSize && _queue.Reader.TryRead(out var row))
            {
                batch.Add(row);
            }

            if (batch.Count >= _batchSize || DateTime.UtcNow >= deadline)
            {
                return;
            }

            await Task.Delay(PollInterval, ct);
        }
    }

    private async Task StoreWithRetryAsync(CancellationToken writeToken, CancellationToken stoppingToken)
    {
        var delay = MinRetryDelay;
        while (true)
        {
            try
            {
                await StorePendingAsync(writeToken);
                if (delay > MinRetryDelay)
                {
                    _logger.LogInformation("[{Writer}] Database is back, writing {Count} queued rows", _name, QueueLength);
                }

                return;
            }
            catch (Exception ex) when (!writeToken.IsCancellationRequested)
            {
                _logger.LogWarning("[{Writer}] Write of {Count} rows failed, {Queued} more queued, retry in {Delay}s: {Message}",
                    _name, _pending.Sum(p => p.Count), QueueLength, delay.TotalSeconds, Describe(ex));
                ReportDrops();
                await Task.Delay(delay, _time, stoppingToken);
                delay = delay * 2 < MaxRetryDelay ? delay * 2 : MaxRetryDelay;
            }
        }
    }

    /// <summary>
    /// Ghi mọi lô đang chờ. Lô chỉ rời <see cref="_pending"/> khi đã ghi xong, nên ném lỗi giữa chừng rồi gọi lại không ghi trùng
    /// phần đã xong.
    /// </summary>
    private async Task StorePendingAsync(CancellationToken ct)
    {
        while (_pending.TryPeek(out var rows))
        {
            try
            {
                await WriteAsync(rows, ct);
                _pending.Pop();
            }
            catch (Exception ex) when (IsRejectedData(ex))
            {
                _pending.Pop();
                if (rows.Count == 1)
                {
                    Interlocked.Increment(ref _lost);
                    _logger.LogError("[{Writer}] Database rejected a row, discarded: {Message}", _name, Describe(ex));
                    continue;
                }

                // Một dòng hỏng không được chặn cả hàng đợi: chia đôi cho tới khi cô lập được nó.
                var half = rows.Count / 2;
                _pending.Push(rows.GetRange(half, rows.Count - half));
                _pending.Push(rows.GetRange(0, half));
            }
        }
    }

    private async Task DrainOnShutdownAsync(List<T> batch, CancellationToken ct)
    {
        while (_queue.Reader.TryRead(out var row))
        {
            batch.Add(row);
        }

        try
        {
            await StorePendingAsync(ct); // Lô cũ trước để giữ thứ tự.
            foreach (var chunk in batch.Chunk(_batchSize).Reverse())
            {
                _pending.Push([.. chunk]);
            }

            batch.Clear();
            await StorePendingAsync(ct);
        }
        catch (Exception ex)
        {
            var left = _pending.Sum(p => p.Count) + batch.Count;
            Interlocked.Add(ref _lost, left);
            _logger.LogError("[{Writer}] Could not store {Count} rows on shutdown: {Message}", _name, left, Describe(ex));
        }
    }

    private async Task WriteAsync(IReadOnlyCollection<T> batch, CancellationToken ct)
    {
        if (batch.Count == 0)
        {
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetService<TimeSeriesDbContext>();
        if (db is null)
        {
            return; // TimeSeries:Enabled = false: dữ liệu chỉ được phát realtime.
        }

        await _schema.EnsureReadyAsync(db, ct);
        db.Set<T>().AddRange(batch);
        await db.SaveChangesAsync(ct);
        Interlocked.Add(ref _written, batch.Count);
    }

    private void ReportDrops()
    {
        var dropped = Dropped;
        if (dropped != _reportedDrops)
        {
            _logger.LogWarning("[{Writer}] Queue full, {Count} rows dropped so far", _name, dropped);
            _reportedDrops = dropped;
        }
    }

    /// <summary>CSDL vẫn chạy nhưng không nhận chính dữ liệu này; thử lại không bao giờ thành công.</summary>
    private static bool IsRejectedData(Exception ex) => ex is DbUpdateException && ex.GetBaseException() switch
    {
        PostgresException pg => pg.SqlState.StartsWith("22", StringComparison.Ordinal) || pg.SqlState.StartsWith("23", StringComparison.Ordinal),
        SqliteException sqlite => sqlite.SqliteErrorCode is SqliteConstraint or SqliteMismatch,
        _ => false
    };

    private static string Describe(Exception ex) => ex.GetBaseException().Message;

    private const int SqliteConstraint = 19;
    private const int SqliteMismatch = 20;
}
