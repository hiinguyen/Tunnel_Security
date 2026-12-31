using BackendV2.Auth;
using BackendV2.Clips;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BackendV2.Controllers;

/// <summary>Trạng thái gửi cho trang Cấu hình của Station: lịch ghi, giới hạn hợp lệ và lượt ghi gần nhất.</summary>
public sealed record ClipOverview(ClipSettings Settings, ClipSettingLimits Limits, ClipCaptureStatus Status, int Fps);

/// <summary>
/// Clip ngắn tự động của mọi camera. Xem và tải clip chỉ cần đăng nhập; đổi lịch, chạy ngoài lịch và xóa clip
/// cần nhóm Quản trị hệ thống.
/// </summary>
[ApiController]
[Route("api/clips")]
[Authorize]
public sealed class ClipsController : ControllerBase
{
    private const int DefaultTake = 100;
    private const int MaxTake = 1000;
    private const string AviContentType = "video/x-msvideo";

    private readonly ClipSettingsStore _settings;
    private readonly ClipCaptureService _capture;
    private readonly ClipLibrary _library;
    private readonly ClipOptions _options;

    public ClipsController(ClipSettingsStore settings, ClipCaptureService capture, ClipLibrary library, IOptions<ClipOptions> options)
    {
        _settings = settings;
        _capture = capture;
        _library = library;
        _options = options.Value;
    }

    [HttpGet]
    public ActionResult<ClipOverview> GetOverview() => Overview();

    [HttpPut("settings")]
    [Authorize(Policy = Policies.SystemAdministration)]
    public async Task<ActionResult<ClipOverview>> UpdateSettings(ClipSettings settings, CancellationToken ct)
    {
        var errors = settings.Validate();
        if (errors.Count > 0) return ValidationProblem(new ValidationProblemDetails(errors));

        await _settings.SaveAsync(settings, ct);
        return Overview();
    }

    [HttpPost("run")]
    [Authorize(Policy = Policies.SystemAdministration)]
    public IActionResult RunNow()
    {
        _capture.RequestRunNow();
        return Accepted();
    }

    [HttpGet("files")]
    public ActionResult<IReadOnlyList<ClipInfo>> List([FromQuery] string? cameraId, [FromQuery] int take = DefaultTake)
    {
        if (cameraId is not null && !ClipLibrary.IsValidCameraId(cameraId)) return BadRequest("Mã camera không hợp lệ.");
        return Ok(_library.List(cameraId, Math.Clamp(take, 1, MaxTake)));
    }

    [HttpGet("files/{cameraId}/{fileName}")]
    public IActionResult Download(string cameraId, string fileName)
    {
        var path = _library.Resolve(cameraId, fileName);
        return path is null ? NotFound() : PhysicalFile(path, AviContentType, fileName, enableRangeProcessing: true);
    }

    [HttpDelete("files/{cameraId}/{fileName}")]
    [Authorize(Policy = Policies.SystemAdministration)]
    public IActionResult Delete(string cameraId, string fileName) =>
        _library.Delete(cameraId, fileName) ? NoContent() : NotFound();

    private ClipOverview Overview() => new(_settings.Current, ClipSettings.Limits, _capture.Status, _options.Fps);
}
