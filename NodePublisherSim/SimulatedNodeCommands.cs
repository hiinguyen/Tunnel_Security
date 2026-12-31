using System.Net;
using WireProtocol;

namespace NodePublisherSim;

/// <summary>
/// Xử lý lệnh A2/A3/A5/A6 từ PC lên một <see cref="SimulatedNode"/>, dùng chung cho SimulatedGateway (MQTT)
/// và GsanNodeClient (TCP) để hai chế độ trả lời giống hệt nhau.
/// </summary>
public static class SimulatedNodeCommands
{
    /// <summary>
    /// Áp dụng lệnh vào node và trả về loại uplink cùng payload phản hồi (null = không phản hồi).
    /// Node đang bị mute (<see cref="SimulatedNode.MutedUntil"/>) bỏ qua lệnh và không phản hồi.
    /// </summary>
    public static (UplinkKind Uplink, byte[]? Response) Apply(SimulatedNode node, NodeCommand command, byte[] payload, int lineId = 0)
    {
        if (node.IsMuted(DateTimeOffset.UtcNow) && command is NodeCommand.ReadConfig or NodeCommand.WriteConfig or NodeCommand.Reset or NodeCommand.Control)
        {
            return (UplinkKind.Ack, null);
        }

        switch (command)
        {
            case NodeCommand.ReadConfig:
                return (UplinkKind.Config, new NodeConfig(node.NodeId, node.SampleIntervalMs, NodeType: 1,
                    IpAddress: new IPAddress([10, (byte)lineId, 1, node.NodeId ?? 0])).ToBytes());

            case NodeCommand.WriteConfig:
                var config = NodeConfig.FromEntries(SensorTlvCodec.Parse(payload));
                node.SampleIntervalMs = config.SampleIntervalMs ?? node.SampleIntervalMs;
                return (UplinkKind.Config, CommandAck.Encode(CommandResultCode.Ok));

            case NodeCommand.Reset:
                node.PausedUntil = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(3);
                node.Power = NodePowerState.On;
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] N{node.NodeId} reset");
                return (UplinkKind.Ack, CommandAck.Encode(CommandResultCode.Ok));

            case NodeCommand.Control:
                var ok = node.ApplyControl(payload);
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] N{node.NodeId} control -> power {node.Power}");
                return (UplinkKind.Ack, CommandAck.Encode(ok ? CommandResultCode.Ok : CommandResultCode.InvalidPayload));

            default:
                return (UplinkKind.Ack, null);
        }
    }
}
