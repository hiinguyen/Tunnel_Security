using System.Collections.Concurrent;
using LineGateway.Gi;
using LineGateway.LineComms;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>
/// Lớp tương thích với hợp đồng cũ <c>ts/</c> (Kế hoạch refactor B3): đóng lại khung LAN từ bản ghi GI để Station chạy
/// <c>Legacy</c> không phải đổi, và đổi lệnh khung LAN từ Station thành lệnh GI. Xoá ở bước B11.
/// Quy trình gia nhập Node (A1 thách đố, A3 cấp số hiệu) đi qua đây ở mọi chế độ cho tới khi có <c>registry</c> (B9).
/// </summary>
public sealed class LegacyBridge(
    IMqttOut mqtt,
    ILineIdentity identity,
    IGatewayInterface gi,
    ContractMode mode,
    DropCounters drops,
    TimeProvider time,
    ILogger<LegacyBridge> logger)
{
    /// <summary>Hạn của lệnh cũ (Station cũ chỉ chờ vài giây rồi báo "chưa rõ").</summary>
    public static readonly TimeSpan CommandTtl = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Guid, (byte Node, NodeCommand Command, DateTimeOffset Until)> _commands = new();

    /// <summary>Dữ liệu và trạng thái Node chỉ đi trên cây cũ khi Station còn đọc nó.</summary>
    public bool CarriesNodeTraffic => mode != ContractMode.V1;

    public bool Owns(Guid commandId) => _commands.ContainsKey(commandId);

    public async Task HandleAsync(GiUp up, CancellationToken ct)
    {
        switch (up)
        {
            case GiRecordUp { Kind: RecordKind.Measurement } record when CarriesNodeTraffic:
                // Như trước: gắn mốc nhận khi Node không gắn mốc, để Station cũ không gán sai giờ.
                var entries = record.Values.Select(v => new SensorTlvEntry((byte)Math.Min(v.TypeCode, (ushort)byte.MaxValue), v.Ordinal, v.Value.ToArray()));
                var payload = SensorTlvCodec.Encode([MetaTlv.Timestamp(record.SourceTime ?? record.ReceivedAt), .. entries]);
                await PublishAsync((byte)record.Node, UplinkKind.Data, NodeCommand.SensorData, payload, ct);
                break;

            case GiRecordUp { Kind: RecordKind.BlockState } state when CarriesNodeTraffic
                                                                        && state.Values.FirstOrDefault() is { } value
                                                                        && GsanHeartbeat.TryParse(value.Value.Span, out var heartbeat):
                await PublishAsync((byte)state.Node, UplinkKind.Status, NodeCommand.KeepAlive, heartbeat.ToKeepAlive().ToBytes(), ct);
                break;

            case GiJoinRequestUp join when HardwareUid.TryParse(join.PiUid, out var physicalId):
                await PublishAsync(0, UplinkKind.Join, NodeCommand.JoinRequest, JoinProtocol.EncodeRequest(physicalId), ct);
                break;

            case GiAuthResponseUp response when HardwareUid.TryParse(response.PiUid, out var physicalId):
                await PublishAsync(0, UplinkKind.Join, NodeCommand.JoinRequest, JoinProtocol.EncodeResponse(physicalId, response.Mac), ct);
                break;

            case GiAssignmentResultUp assigned when HardwareUid.TryParse(assigned.PiUid, out var physicalId):
                await PublishAsync(0, UplinkKind.Config, NodeCommand.WriteConfig,
                    NodeAssignment.EncodeConfirm(physicalId, assigned.Accepted ? CommandResultCode.Ok : CommandResultCode.Rejected), ct);
                break;

            case GiCommandResultUp result:
                await OnResultAsync(result, ct);
                break;
        }
    }

    /// <summary>Lệnh khung LAN trên <c>ts/{line}/n/{node}/down</c>.</summary>
    public async Task OnDownlinkAsync(string topic, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (!GatewayTopics.TryParse(topic, out var address) || address.Kind != TopicKind.NodeDownlink || address.LineId != identity.LineId)
        {
            return;
        }

        if (!WireFrameCodec.TryDecode(data.ToArray(), out var frame, out var error) || frame!.NodeId != address.NodeId)
        {
            logger.LogWarning("[Legacy] bad downlink frame on {Topic}: {Error}", topic, error ?? "node id mismatch");
            return;
        }

        var command = (NodeCommand)frame.Command;
        GiDown? down = address.NodeId switch
        {
            GatewayTopics.UnassignedNodeId when command == NodeCommand.JoinRequest
                                                && JoinProtocol.TryDecodeChallenge(frame.Payload, out var phys, out var nonce) =>
                new GiAuthChallengeDown(HardwareUid.FromPhysicalId(phys), nonce),
            GatewayTopics.UnassignedNodeId when command == NodeCommand.WriteConfig
                                                && NodeAssignment.TryDecode(frame.Payload, out var phys, out var nodeId, out _) =>
                new GiAssignNodeDown(HardwareUid.FromPhysicalId(phys), nodeId),
            GatewayTopics.BroadcastNodeId when CarriesNodeTraffic => new GiBroadcastDown(frame.Command, frame.Payload),
            >= 1 and <= 254 when CarriesNodeTraffic && GsanSession.ResponseKind(command) is not null => Track(frame),
            _ => null
        };

        if (down is null)
        {
            logger.LogDebug("[Legacy] downlink 0x{Command:X2} for node {Node} not handled", frame.Command, address.NodeId);
            return;
        }

        await gi.SendAsync(down, ct);
    }

    private GiControlDown Track(WireFrame frame)
    {
        var now = time.GetUtcNow();
        foreach (var stale in _commands.Where(c => c.Value.Until + CommandTtl < now).Select(c => c.Key).ToList())
        {
            _commands.TryRemove(stale, out _);
        }

        var id = Guid.NewGuid();
        var command = (NodeCommand)frame.Command;
        _commands[id] = (frame.NodeId, command, now + CommandTtl);
        return new GiControlDown(id, frame.NodeId, "nh", command == NodeCommand.WriteConfig, frame.Command, frame.Payload,
            now + CommandTtl, null);
    }

    /// <summary>
    /// Hợp đồng cũ chỉ có phản hồi của Node (up/config, up/ack); không có trạng thái gửi, hết hạn hay không tới được,
    /// nên chỉ phản hồi thật (DONE/FAILED, kể cả tới trễ) được đóng lại thành khung; còn lại Station cũ tự báo "chưa rõ".
    /// </summary>
    private async Task OnResultAsync(GiCommandResultUp result, CancellationToken ct)
    {
        if (!_commands.TryGetValue(result.CommandId, out var command))
        {
            return;
        }

        if (result.State is GiCommandState.Done or GiCommandState.Failed && result.Result is { } payload
            && GsanSession.ResponseKind(command.Command) is { } kind)
        {
            await PublishAsync(command.Node, kind, command.Command, payload.ToArray(), ct);
        }

        if (result.State != GiCommandState.Sent && !result.Late && result.State != GiCommandState.Timeout)
        {
            _commands.TryRemove(result.CommandId, out _);
        }
    }

    private async Task PublishAsync(byte nodeId, UplinkKind kind, NodeCommand command, byte[] payload, CancellationToken ct)
    {
        if (identity.LineId is not { } line || !mqtt.IsConnected)
        {
            drops.Add(DropCounters.NoBroker);
            return;
        }

        // QoS theo lan doc 4.1: dữ liệu A7 QoS 0, còn lại QoS 1; trạng thái Node là retained.
        var message = new MqttOut(GatewayTopics.NodeUplink(line, nodeId, kind), WireFrameCodec.Encode((byte)command, nodeId, payload),
            AtLeastOnce: kind != UplinkKind.Data, Retain: kind == UplinkKind.Status);
        if (!await mqtt.TryPublishAsync(message, ct))
        {
            drops.Add(DropCounters.NoBroker);
        }
    }
}
