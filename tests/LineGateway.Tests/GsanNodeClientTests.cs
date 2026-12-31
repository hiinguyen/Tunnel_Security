using System.Net;
using LineGateway.Gi;
using LineGateway.LineComms;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NodePublisherSim;
using WireProtocol;

namespace LineGateway.Tests;

/// <summary>
/// Tích hợp: Node giả lập nói GSAN qua TCP với GsanServer và GI thật. Phía Station được giả bằng <see cref="StationSide"/>
/// (thách đố rồi cấp ID ngay khi nhận được yêu cầu gia nhập).
/// </summary>
public class GsanNodeClientTests
{
    private const int AssignedNodeId = 7;

    [Fact]
    public async Task Simulated_gsan_node_joins_streams_records_and_executes_commands_through_the_gi()
    {
        var table = new NodeSessionTable();
        var gi = new LineCommsService(table, TimeProvider.System, NullLogger<LineCommsService>.Instance);
        var options = Options.Create(new LineGatewayOptions { GsanPort = 0, NodeIdleSeconds = 30 });
        using var server = new GsanServer(options, gi, table, TimeProvider.System, NullLoggerFactory.Instance);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await server.StartAsync(cts.Token);

        var simOptions = TestSimOptions();
        var physicalId = SimOptions.PhysicalId(simOptions.FirstGatewayIndex, 1);
        var key = JoinProtocol.DeriveDeviceKey(System.Text.Encoding.UTF8.GetBytes(simOptions.DeviceSecret), physicalId);
        var station = new StationSide(gi, key, AssignedNodeId);
        var stationRun = station.RunAsync(cts.Token);
        var node = new SimulatedNode(1, physicalId, key, seed: 1);
        var run = new GsanNodeClient(simOptions, node, "127.0.0.1", server.LocalPort).RunAsync(cts.Token);

        await WaitAsync(() => table.TryGetByNode(AssignedNodeId, out _), cts.Token);
        Assert.Equal((byte)AssignedNodeId, node.NodeId);

        await WaitAsync(() => station.Of<GiRecordUp>().Any(r => r.Kind == RecordKind.Measurement), cts.Token);
        var data = station.Of<GiRecordUp>().First(r => r.Kind == RecordKind.Measurement);
        Assert.Equal(((ushort)AssignedNodeId, "nh"), (data.Node, data.Block));
        Assert.Contains(data.Values, v => v.TypeCode == (byte)SensorTypeByte.WaterLevel);
        await WaitAsync(() => station.Of<GiRecordUp>().Any(r => r.Kind == RecordKind.BlockState), cts.Token);

        // Lỗi 8: lệnh từ Station phải tới Node đã gắn và phản hồi của Node phải quay về thành kết quả lệnh.
        var control = new GiControlDown(Guid.NewGuid(), AssignedNodeId, "nh", false, (byte)NodeCommand.Control,
            SensorTlvCodec.Encode([new((byte)ActuatorTypeByte.Speaker, 0, [1])]), DateTimeOffset.UtcNow.AddSeconds(10), null);
        var read = new GiControlDown(Guid.NewGuid(), AssignedNodeId, "nh", true, (byte)NodeCommand.ReadConfig, Array.Empty<byte>(),
            DateTimeOffset.UtcNow.AddSeconds(10), null);
        await gi.SendAsync(control, cts.Token);
        await gi.SendAsync(read, cts.Token);

        await WaitAsync(() => station.Final(control.CommandId) is not null && station.Final(read.CommandId) is not null, cts.Token);
        Assert.Equal(GiCommandState.Done, station.Final(control.CommandId)!.State);
        var config = station.Final(read.CommandId)!;
        Assert.Equal(GiCommandState.Done, config.State);
        Assert.Equal((uint?)node.SampleIntervalMs,
            NodeConfig.FromEntries(SensorTlvCodec.Parse(config.Result!.Value.ToArray())).SampleIntervalMs);

        cts.Cancel();
        await run;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stationRun);
        await server.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Bound_node_answers_downlink_commands_with_the_same_code_and_stays_silent_when_muted()
    {
        // Gateway giả tối thiểu nói thẳng GSAN, để kiểm riêng phía Node giả lập (trả lời đúng mã lệnh, im khi bị mute).
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var simOptions = TestSimOptions();
        var physicalId = SimOptions.PhysicalId(simOptions.FirstGatewayIndex, 1);
        var key = JoinProtocol.DeriveDeviceKey(System.Text.Encoding.UTF8.GetBytes(simOptions.DeviceSecret), physicalId);
        var node = new SimulatedNode(1, physicalId, key, seed: 1);
        var run = new GsanNodeClient(simOptions, node, "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port).RunAsync(cts.Token);

        using var tcp = await listener.AcceptTcpClientAsync(cts.Token);
        var stream = tcp.GetStream();
        var reader = new FrameStreamReader(FrameFormat.Gsan);

        var join = await ReadUntilAsync(stream, reader, f => f.Command == 0xA1, cts.Token);
        Assert.Equal(physicalId, BitConverter.ToUInt32(join.Payload));
        await SendAsync(stream, 0xA1, 0, GsanJoin.EncodeChallenge(0x1234), cts.Token);
        var response = await ReadUntilAsync(stream, reader, f => f.Command == 0xA1, cts.Token);
        Assert.Equal(JoinProtocol.ComputeMac(key, 0x1234), BitConverter.ToUInt32(response.Payload));
        await SendAsync(stream, 0xA3, AssignedNodeId, GsanJoin.EncodeAssignment(AssignedNodeId), cts.Token);
        var ok = await ReadUntilAsync(stream, reader, f => f.Command == 0xA3, cts.Token);
        Assert.Equal((byte)AssignedNodeId, ok.NodeId);
        Assert.Equal(GsanJoin.AssignmentOk, ok.Payload);

        var control = SensorTlvCodec.Encode([new((byte)ActuatorTypeByte.Speaker, 0, [1])]);
        await SendAsync(stream, 0xA6, AssignedNodeId, control, cts.Token);
        var ack = await ReadUntilAsync(stream, reader, f => f.Command == 0xA6, cts.Token);
        Assert.Equal((byte)AssignedNodeId, ack.NodeId);
        Assert.Equal(CommandAck.Encode(CommandResultCode.Ok), ack.Payload);

        await SendAsync(stream, 0xA2, AssignedNodeId, [], cts.Token);
        var config = await ReadUntilAsync(stream, reader, f => f.Command == 0xA2, cts.Token);
        Assert.Equal((uint?)node.SampleIntervalMs, NodeConfig.FromEntries(SensorTlvCodec.Parse(config.Payload)).SampleIntervalMs);

        // Mute: lệnh A6 không được trả lời, còn heartbeat A4 vẫn được trả lời (khung A4 tới sau A6 nên chứng tỏ A6 đã bị bỏ qua).
        node.MutedUntil = DateTimeOffset.UtcNow.AddSeconds(30);
        await SendAsync(stream, 0xA6, AssignedNodeId, control, cts.Token);
        await SendAsync(stream, 0xA4, AssignedNodeId, [], cts.Token);
        var seen = new List<byte>();
        await ReadUntilAsync(stream, reader, f => { seen.Add(f.Command); return f.Command == 0xA4; }, cts.Token);
        Assert.DoesNotContain((byte)0xA6, seen);

        cts.Cancel();
        await run;
    }

    private static Task SendAsync(System.Net.Sockets.NetworkStream stream, byte command, byte nodeId, byte[] payload, CancellationToken ct) =>
        stream.WriteAsync(WireFrameCodec.Encode(command, nodeId, payload, FrameFormat.Gsan), ct).AsTask();

    private static async Task<WireFrame> ReadUntilAsync(System.Net.Sockets.NetworkStream stream, FrameStreamReader reader,
        Func<WireFrame, bool> match, CancellationToken ct)
    {
        var buffer = new byte[4096];
        while (true)
        {
            while (reader.TryRead(out var frame))
            {
                if (match(frame!))
                {
                    return frame!;
                }
            }

            var read = await stream.ReadAsync(buffer, ct);
            Assert.NotEqual(0, read);
            reader.Append(buffer.AsSpan(0, read));
        }
    }

    internal static SimOptions TestSimOptions() => new(
        BrokerHost: "localhost", BrokerPort: 1883, ProvisionUsername: null, ProvisionPassword: null,
        Lines: 1, NodesPerLine: 1, FirstGatewayIndex: 1, GatewayIdPrefix: "sim-gw", DeviceSecret: "test-secret",
        PublishInterval: TimeSpan.FromMilliseconds(100), KeepAliveInterval: TimeSpan.FromMilliseconds(200),
        EventProbability: 0, Mode: SimMode.Gsan, GsanHost: "127.0.0.1", GsanPort: 0);

    private static async Task WaitAsync(Func<bool> condition, CancellationToken ct)
    {
        while (!condition())
        {
            await Task.Delay(10, ct);
        }
    }

    /// <summary>
    /// Giả phía Station của bắt tay qua GI: nhận yêu cầu gia nhập thì gửi thách đố, nhận trả lời đúng MAC thì cấp Node ID.
    /// Ghi lại mọi bản ghi GI chiều lên để test kiểm.
    /// </summary>
    private sealed class StationSide(LineCommsService gi, byte[] key, byte assignedNodeId)
    {
        private const uint Nonce = 0xCAFEF00D;
        private readonly List<GiUp> _seen = [];

        public List<T> Of<T>() where T : GiUp
        {
            lock (_seen) return _seen.OfType<T>().ToList();
        }

        public GiCommandResultUp? Final(Guid id) =>
            Of<GiCommandResultUp>().LastOrDefault(r => r.CommandId == id && r.State != GiCommandState.Sent);

        public async Task RunAsync(CancellationToken ct)
        {
            await foreach (var up in gi.Uplink.ReadAllAsync(ct))
            {
                lock (_seen) _seen.Add(up);
                switch (up)
                {
                    case GiJoinRequestUp request:
                        await gi.SendAsync(new GiAuthChallengeDown(request.PiUid, Nonce), ct);
                        break;
                    case GiAuthResponseUp response when JoinProtocol.VerifyMac(key, Nonce, response.Mac):
                        await gi.SendAsync(new GiAssignNodeDown(response.PiUid, assignedNodeId), ct);
                        break;
                }
            }
        }
    }
}
