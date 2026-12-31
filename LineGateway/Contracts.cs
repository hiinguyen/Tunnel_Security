using System.Net;
using WireProtocol;

namespace LineGateway;

/// <summary>Kết nối TCP tới một node, gửi khung theo định dạng GSAN.</summary>
public interface INodeLink
{
    IPAddress RemoteAddress { get; }

    Task SendAsync(NodeCommand command, byte nodeId, byte[] payload, CancellationToken ct);

    void Close();
}

/// <summary>Đích của video đã ghép theo node.</summary>
public interface ICameraSink
{
    void PostFrame(byte nodeId, byte[] jpeg);

    void PostDetections(byte nodeId, string json);
}

/// <summary>
/// Danh bạ chỉ đọc các Node đã gắn, do truyền thông tuyến công bố cho đường video demo (Kế hoạch B12):
/// video chỉ nhận gói từ IP của Node đã gắn và không cần biết gì về phiên GSAN hay phần MQTT.
/// </summary>
public interface IBoundNodeDirectory
{
    bool TryGetBoundNode(IPAddress address, out byte nodeId);
}

/// <summary>Tuyến và mã trạm mà Gateway đã được cấp; null khi chưa được duyệt.</summary>
public interface ILineIdentity
{
    int? LineId { get; }

    string? StationCode { get; }
}
