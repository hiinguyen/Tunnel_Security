using WireProtocol;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Health;

/// <summary>
/// Những gì cửa vào Phần 1 (<c>GatewayIngress</c>) và dịch vụ lệnh cần từ sức khoẻ thiết bị.
/// Tách thành giao diện để kiểm thử ingress và lệnh mà không dựng cả <see cref="DeviceHealthService"/> (CSDL, cảnh báo, SignalR).
/// </summary>
public interface IGatewayHealth
{
    void OnNodeSeen(int lineId, byte nodeByteId, KeepAliveStatus? status = null);

    void OnGatewayState(int lineId, bool online);

    /// <summary>Có bản tin usms bất kỳ từ Gateway (trừ <c>offline</c>): chứng tỏ còn sống và làm lại cửa sổ im lặng 90 s.</summary>
    void OnGatewayTraffic(int lineId);

    /// <summary><c>status</c> đầy đủ: nuôi cùng chỗ với JSON trạng thái cũ, nhớ phiên bản phụ <c>v</c> của Gateway.</summary>
    void OnGatewayStatus(int lineId, UsmsStatusMessage status);

    /// <summary>Dữ kiện kết nối mới nhất của một Node (<c>node/{node}/link</c>); chưa suy ra trạng thái 5 cấp (việc H3).</summary>
    void OnNodeLink(int lineId, byte nodeByteId, UsmsLinkMessage link, DateTimeOffset receivedAt);

    void OnLinkStats(int lineId, UsmsLinkStatsMessage stats, DateTimeOffset receivedAt);

    bool IsGatewayOnline(int lineId);
}
