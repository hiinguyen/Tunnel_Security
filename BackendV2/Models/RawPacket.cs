namespace BackendV2.Models;

/// <summary>Gói lạ: byte gốc Gateway không giải được theo bảng mã. Lưu ở CSDL chuỗi thời gian, tự xóa sau hạn giữ.</summary>
public class RawPacket
{
    public long Id { get; set; }
    public DateTime ReceivedAt { get; set; }
    public int LineId { get; set; }
    public int Node { get; set; }
    public int? CodeTable { get; set; }
    public string Reason { get; set; } = string.Empty;
    public byte[] Bytes { get; set; } = [];
}
