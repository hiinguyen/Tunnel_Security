using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using WireProtocol;

namespace LineGateway.LineComms;

/// <summary>IF-01: lắng nghe node trên TCP 9300, mỗi kết nối một <see cref="GsanSession"/>.</summary>
public sealed class GsanServer(
    IOptions<LineGatewayOptions> options,
    IGiSink sink,
    NodeSessionTable table,
    TimeProvider time,
    ILoggerFactory loggers) : BackgroundService
{
    private readonly LineGatewayOptions _options = options.Value;
    private readonly ILogger _logger = loggers.CreateLogger<GsanServer>();
    private readonly LineCommsTimings _timings = new(
        TimeSpan.FromSeconds(options.Value.CommandReplyTimeoutSeconds),
        TimeSpan.FromSeconds(options.Value.BackfillThresholdSeconds),
        LineCommsTimings.Default.LateWindow);
    private readonly SemaphoreSlim _slots = new(options.Value.MaxConnections, options.Value.MaxConnections);
    private static readonly TimeSpan AcceptRetryDelay = TimeSpan.FromSeconds(1);
    private TcpListener? _listener;

    public int LocalPort => ((IPEndPoint)_listener!.LocalEndpoint).Port;

    public override Task StartAsync(CancellationToken ct)
    {
        _listener = new TcpListener(IPAddress.IPv6Any, _options.GsanPort);
        _listener.Server.DualMode = true;
        _listener.Start();
        _logger.LogInformation("[Gsan] listening on {Port}", LocalPort);
        return base.StartAsync(ct);
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        // Huỷ vòng nhận trước rồi mới đóng cổng, để lỗi do đóng cổng không bị coi là lỗi thật.
        await base.StopAsync(ct);
        _listener?.Stop();
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(ct);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is SocketException or IOException or InvalidOperationException)
            {
                // Lỗi tạm (hết file descriptor, mạng đổi): ghi log và nhận tiếp thay vì để lỗi dừng cả tiến trình.
                _logger.LogWarning("[Gsan] accept failed: {Error}", ex.Message);
                await Task.Delay(AcceptRetryDelay, ct).ContinueWith(_ => { }, TaskScheduler.Default);
                continue;
            }

            if (!_slots.Wait(0))
            {
                _logger.LogWarning("[Gsan] connection limit {Max} reached, refusing {Remote}", _options.MaxConnections, client.Client.RemoteEndPoint);
                client.Dispose();
                continue;
            }

            _ = ServeAsync(client, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        GsanSession? session = null;
        var reader = new FrameStreamReader(FrameFormat.Gsan);
        var buffer = new byte[4096];
        try
        {
            var link = new TcpNodeLink(client);
            session = new GsanSession(link, sink, table, time, loggers.CreateLogger<GsanSession>(), _timings);
            var stream = client.GetStream();
            while (!ct.IsCancellationRequested)
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
                idle.CancelAfter(TimeSpan.FromSeconds(_options.NodeIdleSeconds));
                var read = await stream.ReadAsync(buffer, idle.Token);
                if (read == 0) break;

                reader.Append(buffer.AsSpan(0, read));
                while (reader.TryRead(out var frame))
                {
                    await session.OnNodeFrameAsync(frame!, ct);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            _logger.LogDebug("[Gsan] {Address}: connection ended ({Reason})", session?.Address, ex.GetType().Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Gsan] {Address}: session failed", session?.Address);
        }
        finally
        {
            session?.Close();
            _slots.Release();
        }
    }
}
