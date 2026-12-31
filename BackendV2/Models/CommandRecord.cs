using BackendV2.Gateway.Commands;

namespace BackendV2.Models;

/// <summary>Bản ghi bền của một lệnh hợp đồng v1.0: lưu trước khi đăng, cập nhật khi có kết cục, giữ làm lịch sử.</summary>
public class CommandRecord
{
    public Guid Id { get; set; }
    public int LineId { get; set; }

    /// <summary>Số hiệu Node đích; 0 = chính Gateway (lệnh nguồn, Node bị tác động nằm trong <see cref="ArgsJson"/>).</summary>
    public int Node { get; set; }

    public string Op { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? ArgsJson { get; set; }
    public CommandStage Stage { get; set; }
    public string? GatewayState { get; set; }
    public int Attempts { get; set; }
    public int? Code { get; set; }
    public string? Reason { get; set; }
    public string? ResultJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset Until { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}
