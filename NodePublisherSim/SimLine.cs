using System.Text;
using WireProtocol;

namespace NodePublisherSim;

/// <summary>Một tuyến giả lập (SimulatedGateway ở chế độ MQTT, <see cref="GsanSimLine"/> ở chế độ GSAN), cho SimControlServer dùng chung.</summary>
public interface ISimLine
{
    int Index { get; }

    int LineId { get; }

    IReadOnlyList<SimulatedNode> Nodes { get; }
}

public static class SimLine
{
    /// <summary>Tạo các node của một tuyến với ID vật lý và khóa thiết bị suy ra từ <see cref="SimOptions.DeviceSecret"/>.</summary>
    public static List<SimulatedNode> CreateNodes(SimOptions options, int gatewayIndex, int nodeCount, IReadOnlyList<string>? nodeNames = null)
    {
        var secret = Encoding.UTF8.GetBytes(options.DeviceSecret);
        return Enumerable.Range(1, nodeCount)
            .Select(n =>
            {
                var physicalId = SimOptions.PhysicalId(gatewayIndex, n);
                return new SimulatedNode(n, physicalId, JoinProtocol.DeriveDeviceKey(secret, physicalId), seed: (int)physicalId)
                {
                    Name = nodeNames is not null && n <= nodeNames.Count ? nodeNames[n - 1] : null
                };
            })
            .ToList();
    }
}

/// <summary>
/// Tuyến ở chế độ GSAN: chỉ là danh sách node, mỗi node có một <see cref="GsanNodeClient"/> nối tới LineGateway thật.
/// LineId lấy từ LineGateway (do PC cấp) nên bộ giả lập không biết, để 0.
/// </summary>
public sealed class GsanSimLine : ISimLine
{
    public GsanSimLine(SimOptions options, int index, int nodeCount, IReadOnlyList<string>? nodeNames = null)
    {
        Index = index;
        Nodes = SimLine.CreateNodes(options, index, nodeCount, nodeNames);
    }

    public int Index { get; }

    public int LineId => 0;

    public IReadOnlyList<SimulatedNode> Nodes { get; }
}
