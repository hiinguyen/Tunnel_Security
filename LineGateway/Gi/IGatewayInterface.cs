using System.Threading.Channels;

namespace LineGateway.Gi;

/// <summary>
/// GI: ranh giới giữa truyền thông tuyến (về lâu dài của đội nhúng) và phần MQTT (Tệp 06 Mục 1.1).
/// Phần MQTT chỉ thấy giao diện này, không biết GSAN, khung, phiên TCP. Khi truyền thông tuyến viết bằng ngôn ngữ khác,
/// giao diện ánh xạ 1-1 sang IPC (Phụ lục D #10).
/// </summary>
public interface IGatewayInterface
{
    /// <summary>Luồng chiều lên; một người đọc (phần MQTT). Mỗi bản ghi xuất hiện đúng một lần.</summary>
    ChannelReader<GiUp> Uplink { get; }

    /// <summary>Giao lệnh, cấu hình, bước gia nhập. Không chặn lâu; kết quả lệnh về qua <see cref="Uplink"/>.</summary>
    ValueTask SendAsync(GiDown message, CancellationToken ct);

    /// <summary>GI còn sống không (trường <c>gi</c> trong status).</summary>
    bool IsHealthy { get; }

    /// <summary>Số bản ghi chiều lên bị bỏ vì hàng đợi GI đầy, cộng dồn từ lúc khởi động.</summary>
    long DroppedUplink { get; }

    /// <summary>Số Node đang gắn và số thiết bị đang chờ gia nhập (trường <c>nodes</c>, <c>join_pending</c> trong status).</summary>
    (int Bound, int Pending) Counts { get; }

    /// <summary>Sự thật kết nối hiện tại của mọi Node đã gắn, để đăng lại toàn bộ <c>link</c> sau khi nối lại broker.</summary>
    IReadOnlyList<GiLinkFactUp> CurrentLinks();
}
