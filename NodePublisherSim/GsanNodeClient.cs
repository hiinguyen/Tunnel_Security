using System.Net.Sockets;
using WireProtocol;

namespace NodePublisherSim;

/// <summary>
/// Một <see cref="SimulatedNode"/> nói GSAN (khung CRC16-Modbus, SDD 4.2.3) qua TCP với LineGateway thật, giống NodeAgent/gsan_client.py:
/// bắt tay A1/A3, gửi A7 dữ liệu và A4 heartbeat theo chu kỳ, trả lời lệnh A2/A3/A5/A6 và A4 từ gateway.
/// Mất kết nối thì chờ rồi kết nối lại và bắt tay lại.
/// </summary>
public sealed class GsanNodeClient
{
    private const byte BroadcastNodeId = 255;
    private const float CpuTempC = 45f;
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(50);

    private readonly SimOptions _options;
    private readonly SimulatedNode _node;
    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _startDelay;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private long _sent;

    public GsanNodeClient(SimOptions options, SimulatedNode node, string host, int port, TimeSpan startDelay = default)
    {
        _options = options;
        _node = node;
        _host = host;
        _port = port;
        _startDelay = startDelay;
    }

    /// <summary>Thời gian chờ trước khi kết nối lại sau khi mất kết nối.</summary>
    public TimeSpan ReconnectDelay { get; init; } = TimeSpan.FromSeconds(2);

    public SimulatedNode Node => _node;

    public bool IsJoined => _node.NodeId is not null;

    /// <summary>Số khung đã gửi lên gateway (A7 và A4), cho báo cáo msg/s.</summary>
    public long Sent => Interlocked.Read(ref _sent);

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            if (_startDelay > TimeSpan.Zero)
            {
                await Task.Delay(_startDelay, ct);
            }

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await ConnectAndServeAsync(ct);
                }
                catch (Exception ex) when (ex is IOException or SocketException or TimeoutException or InvalidDataException or ObjectDisposedException)
                {
                    Log($"{ex.Message}; reconnecting in {ReconnectDelay.TotalSeconds:0.#}s");
                }
                finally
                {
                    _node.NodeId = null;
                }

                await Task.Delay(ReconnectDelay, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    private async Task ConnectAndServeAsync(CancellationToken ct)
    {
        using var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(_host, _port, ct);
        var connection = new FrameConnection(tcp.GetStream());

        var nodeId = await HandshakeAsync(connection, ct);
        _node.NodeId = nodeId;
        _node.NextData = DateTimeOffset.UtcNow;
        _node.NextKeepAlive = DateTimeOffset.UtcNow;
        Log($"joined as N{nodeId}");

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var receive = ReceiveLoopAsync(connection, nodeId, linked.Token);
        var send = SendLoopAsync(connection, nodeId, linked.Token);
        var finished = await Task.WhenAny(receive, send);
        linked.Cancel();
        try
        {
            await Task.WhenAll(receive, send);
        }
        catch (OperationCanceledException)
        {
        }

        await finished;
    }

    /// <summary>A1 yêu cầu -> A1 thách đố -> A1 trả lời MAC -> A3 cấp Node ID -> A3 "OK".</summary>
    private async Task<byte> HandshakeAsync(FrameConnection connection, CancellationToken ct)
    {
        await SendFrameAsync(connection, NodeCommand.JoinRequest, 0, GsanJoin.EncodeRequest(_node.PhysicalId), ct);

        var challenge = await connection.ReadAsync(f => f.Command == (byte)NodeCommand.JoinRequest, HandshakeTimeout, ct);
        if (!GsanJoin.TryDecodeChallenge(challenge.Payload, out var nonce))
        {
            throw new InvalidDataException("bad challenge length");
        }

        await SendFrameAsync(connection, NodeCommand.JoinRequest, 0, GsanJoin.EncodeResponse(JoinProtocol.ComputeMac(_node.Key, nonce)), ct);

        var assignment = await connection.ReadAsync(f => f.Command == (byte)NodeCommand.WriteConfig, HandshakeTimeout, ct);
        if (assignment.NodeId is < 1 or > 254 || assignment.Payload.Length != 1 || assignment.Payload[0] != assignment.NodeId)
        {
            throw new InvalidDataException("bad node id assignment");
        }

        await SendFrameAsync(connection, NodeCommand.WriteConfig, assignment.NodeId, GsanJoin.AssignmentOk, ct);
        return assignment.NodeId;
    }

    private async Task SendLoopAsync(FrameConnection connection, byte nodeId, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var now = DateTimeOffset.UtcNow;
            if (now >= _node.PausedUntil && _node.Power != NodePowerState.Off)
            {
                if (now >= _node.NextKeepAlive)
                {
                    _node.NextKeepAlive = now + _options.KeepAliveInterval;
                    await SendFrameAsync(connection, NodeCommand.KeepAlive, nodeId, BuildHeartbeat(), ct);
                }

                if (_node.Power != NodePowerState.Sleep && now >= _node.NextData)
                {
                    var interval = TimeSpan.FromMilliseconds(Math.Max(_options.PublishInterval.TotalMilliseconds, _node.SampleIntervalMs));
                    _node.NextData = now + interval;
                    await SendFrameAsync(connection, NodeCommand.SensorData, nodeId, _node.BuildSensorPayload(now), ct);
                }
            }

            await Task.Delay(TickInterval, ct);
        }
    }

    private async Task ReceiveLoopAsync(FrameConnection connection, byte nodeId, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var frame = await connection.ReadAsync(_ => true, Timeout.InfiniteTimeSpan, ct);
            if (frame.NodeId != nodeId && frame.NodeId != BroadcastNodeId)
            {
                continue;
            }

            var command = (NodeCommand)frame.Command;
            if (command == NodeCommand.KeepAlive)
            {
                await SendFrameAsync(connection, NodeCommand.KeepAlive, nodeId, BuildHeartbeat(), ct);
                continue;
            }

            var (_, response) = SimulatedNodeCommands.Apply(_node, command, frame.Payload);

            // Lệnh phát quảng bá (255) được áp dụng nhưng không trả lời, giống SimulatedGateway.
            if (response is not null && frame.NodeId == nodeId)
            {
                await SendFrameAsync(connection, command, nodeId, response, ct);
            }
        }
    }

    /// <summary>Heartbeat 7 byte; báo đủ Radar và Camera để gateway coi node khỏe.</summary>
    private byte[] BuildHeartbeat() => new GsanHeartbeat(
        Status: (byte)_node.Power, Error: 0, Sensors: GsanSensorFlags.Radar | GsanSensorFlags.Camera, CpuTempC).ToBytes();

    private async Task SendFrameAsync(FrameConnection connection, NodeCommand command, byte nodeId, byte[] payload, CancellationToken ct)
    {
        var bytes = WireFrameCodec.Encode((byte)command, nodeId, payload, FrameFormat.Gsan);
        await _writeGate.WaitAsync(ct);
        try
        {
            await connection.Stream.WriteAsync(bytes, ct);
        }
        finally
        {
            _writeGate.Release();
        }

        Interlocked.Increment(ref _sent);
    }

    private void Log(string message) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [gsan {_node.PhysicalId:X8}] {message}");

    /// <summary>Luồng TCP kèm bộ tách khung GSAN; chỉ một nơi đọc tại một thời điểm (bắt tay rồi tới vòng nhận).</summary>
    private sealed class FrameConnection(NetworkStream stream)
    {
        private readonly FrameStreamReader _reader = new(FrameFormat.Gsan);
        private readonly byte[] _buffer = new byte[4096];

        public NetworkStream Stream { get; } = stream;

        /// <summary>Đọc khung đầu tiên thỏa <paramref name="match"/> (khung khác bị bỏ); hết <paramref name="timeout"/> thì ném TimeoutException.</summary>
        public async Task<WireFrame> ReadAsync(Func<WireFrame, bool> match, TimeSpan timeout, CancellationToken ct)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            try
            {
                while (true)
                {
                    while (_reader.TryRead(out var frame))
                    {
                        if (match(frame!))
                        {
                            return frame!;
                        }
                    }

                    var read = await Stream.ReadAsync(_buffer, limit.Token);
                    if (read == 0)
                    {
                        throw new IOException("gateway closed the connection");
                    }

                    _reader.Append(_buffer.AsSpan(0, read));
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("timeout waiting for a frame from gateway");
            }
        }
    }
}
