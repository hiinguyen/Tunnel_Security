namespace BackendV2.Clips;

/// <summary>Cấu hình triển khai của chức năng clip tự động (appsettings "Clips"); lịch ghi do người dùng chỉnh nằm ở <see cref="ClipSettings"/>.</summary>
public sealed class ClipOptions
{
    public const string Section = "Clips";

    /// <summary>Thư mục lưu clip; đường dẫn tương đối tính từ thư mục chạy backend (ContentRoot).</summary>
    public string Folder { get; set; } = "clips";

    /// <summary>Tốc độ khung của file AVI; khung đến nhanh hơn bị bỏ, chậm hơn được lặp để thời lượng bằng thời gian thực.</summary>
    public int Fps { get; set; } = 15;

    /// <summary>Chờ khung đầu tiên bao lâu trước khi coi camera là không có hình và bỏ qua lượt này.</summary>
    public int FirstFrameTimeoutSeconds { get; set; } = 5;

    /// <summary>Lượt ghi đầu tiên sau khi backend khởi động, để camera kịp kết nối lại.</summary>
    public int StartupDelaySeconds { get; set; } = 30;
}
