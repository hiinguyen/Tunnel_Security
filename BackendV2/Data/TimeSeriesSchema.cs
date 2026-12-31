namespace BackendV2.Data;

/// <summary>
/// Bảo đảm lược đồ CSDL chuỗi thời gian đã được tạo trước khi ghi. CSDL có thể chưa chạy lúc backend khởi động,
/// nên việc tạo được thử lại ở mỗi lần ghi cho tới khi thành công một lần.
/// </summary>
public sealed class TimeSeriesSchema(ILogger<TimeSeriesSchema> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _isReady;

    public async Task EnsureReadyAsync(TimeSeriesDbContext db, CancellationToken ct = default)
    {
        if (_isReady)
        {
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (!_isReady)
            {
                await TimescaleInitializer.InitializeAsync(db, logger);
                _isReady = true;
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
