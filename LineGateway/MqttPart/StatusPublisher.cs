using System.Text.Json;
using LineGateway.Gi;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>
/// Dữ kiện Gateway (Phụ lục A Mục 2, Tệp 06 UC-6.4): <c>status</c> giữ lại gồm trạng thái, phiên bản phần mềm và bảng mã,
/// GI, M2, số Node, <c>join</c> chờ, bộ đếm bản bị bỏ theo nhánh. Đăng ngay sau mỗi lần nối broker và định kỳ;
/// LWT trên cùng chủ đề do <see cref="MqttGate"/> đặt. Ở chế độ Legacy/Dual vẫn đăng status JSON cũ trên <c>ts/</c>.
/// </summary>
public sealed class StatusPublisher(
    IMqttOut mqtt,
    ILineIdentity identity,
    Sequencer sequencer,
    IGatewayInterface gi,
    UsmsUplink? usms,
    DropCounters drops,
    ContractMode mode,
    int codeTable,
    TimeProvider time,
    ILogger<StatusPublisher> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private static readonly string Version = typeof(StatusPublisher).Assembly.GetName().Version?.ToString() ?? "0";

    private readonly DateTimeOffset _startedAt = time.GetUtcNow();

    public UsmsStatusMessage Build()
    {
        var (bound, pending) = gi.Counts;
        var dropped = drops.Snapshot();
        if (gi.DroppedUplink > 0)
        {
            dropped[DropCounters.QueueFull] = gi.DroppedUplink;
        }

        return new UsmsStatusMessage
        {
            State = UsmsValues.Online,
            Software = Version,
            CodeTable = codeTable,
            UptimeSeconds = (long)(time.GetUtcNow() - _startedAt).TotalSeconds,
            Gi = gi.IsHealthy ? UsmsValues.Ok : "fail",
            M2 = UsmsValues.Unknown,       // chưa có mạch Nhúng Gateway (M2) trong mã
            Nodes = bound,
            JoinPending = pending,
            Clock = UsmsValues.Unknown,    // chưa đọc được trạng thái đồng bộ giờ của hệ điều hành
            Drops = dropped
        };
    }

    public async Task PublishAsync(CancellationToken ct)
    {
        if (identity is not { LineId: { } line, StationCode: { } station } || !mqtt.IsConnected)
        {
            return;
        }

        if (mode != ContractMode.Legacy)
        {
            var status = sequencer.Stamp(Build(), line);
            await mqtt.TryPublishAsync(new MqttOut(UsmsTopics.Status(station, line), UsmsJson.Serialize(status), false, true), ct);
        }

        if (mode != ContractMode.V1)
        {
            var (bound, _) = gi.Counts;
            await mqtt.TryPublishAsync(new MqttOut(GatewayTopics.GatewayStatus(line), JsonSerializer.SerializeToUtf8Bytes(new
            {
                uptimeSeconds = (long)(time.GetUtcNow() - _startedAt).TotalSeconds,
                nodes = bound,
                bufferFillPercent = 0,
                version = Version
            }), true, true), ct);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, time, ct);
                await PublishAsync(ct);
                if (usms is not null && mqtt.IsConnected)
                {
                    await usms.RepublishLinksAsync(ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning("[Status] publish failed: {Error}", ex.Message);
            }
        }
    }
}

/// <summary>
/// Cửa GI (Tệp 06 Mục 1.1): người đọc duy nhất của luồng chiều lên GI, phân phát mỗi bản ghi cho cây cũ (tương thích)
/// và cây v1.0 theo chế độ hợp đồng; kết quả lệnh về đúng nơi đã giao lệnh. Lỗi của một bản ghi không làm dừng cửa.
/// </summary>
public sealed class GiGate(
    IGatewayInterface gi,
    LegacyBridge legacy,
    UsmsUplink? usms,
    CommandTracker? tracker,
    ILogger<GiGate> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var up in gi.Uplink.ReadAllAsync(ct))
            {
                try
                {
                    await DispatchAsync(up, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    logger.LogError(ex, "[GI] {Type} not handled", up.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    public async Task DispatchAsync(GiUp up, CancellationToken ct)
    {
        if (up is GiCommandResultUp result && !legacy.Owns(result.CommandId))
        {
            if (tracker is not null)
            {
                await tracker.OnResultAsync(result, ct);
            }

            return;
        }

        // Hai cây độc lập: lỗi ở cây cũ không được làm cây v1.0 mất bản ghi (và ngược lại).
        await IsolatedAsync("legacy", up, () => legacy.HandleAsync(up, ct), ct);
        if (usms is not null)
        {
            await IsolatedAsync("usms", up, () => usms.HandleAsync(up, ct), ct);
        }
    }

    private async Task IsolatedAsync(string tree, GiUp up, Func<Task> handle, CancellationToken ct)
    {
        try
        {
            await handle();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "[GI] {Type} not handled by the {Tree} tree", up.GetType().Name, tree);
        }
    }
}
