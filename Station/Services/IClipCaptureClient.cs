using System.Threading;
using System.Threading.Tasks;
using Station.ServicesV2;

namespace Station.Services;

/// <summary>
/// Điều khiển chức năng clip tự động chạy trên BackendV2: cứ mỗi chu kỳ ghi một clip ngắn cho mọi camera đã đăng ký.
/// Chỉ nguồn dữ liệu BackendV2 có chức năng này (<see cref="IDataService.ClipCapture"/> là null với nguồn khác).
/// </summary>
public interface IClipCaptureClient
{
    Task<ClipOverviewDto> GetClipOverviewAsync(CancellationToken cancellationToken = default);

    Task<ClipOverviewDto> SaveClipSettingsAsync(ClipSettingsDto settings, CancellationToken cancellationToken = default);

    /// <summary>Yêu cầu backend chạy một lượt ghi ngay; lượt ghi chạy nền, theo dõi qua <see cref="GetClipOverviewAsync"/>.</summary>
    Task RunClipCaptureNowAsync(CancellationToken cancellationToken = default);
}
