using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace BackendV2.Auth;

/// <summary>Khóa cho nguồn camera (section "Camera").</summary>
public sealed class CameraOptions
{
    public const string Section = "Camera";
    public const int MinKeyLength = 16;

    /// <summary>Khóa bí mật dùng chung mà Gateway và Pi gửi khi đẩy hình. Trống = không nhận hình từ thiết bị nào.</summary>
    public string? IngestKey { get; set; }
}

/// <summary>
/// Ai được dùng WebSocket camera. Xem: mọi người dùng đã đăng nhập. Đẩy hình: thiết bị có khóa ở header
/// <see cref="KeyHeader"/>, hoặc người dùng có quyền quản lý thiết bị (trang thử camera, vì trình duyệt không đặt được header).
/// </summary>
public sealed class CameraAccess
{
    public const string KeyHeader = "X-Camera-Key";
    public const string PathPrefix = "/ws/camera";

    private readonly byte[]? _keyHash;

    public CameraAccess(IOptions<CameraOptions> options, ILogger<CameraAccess> logger)
    {
        if (string.IsNullOrEmpty(options.Value.IngestKey))
        {
            logger.LogWarning("[Camera] Camera:IngestKey is not set, gateways and cameras cannot push video");
            return;
        }

        _keyHash = Hash(options.Value.IngestKey);
    }

    public bool CanView(HttpContext context) => context.User.Identity?.IsAuthenticated == true;

    public bool CanIngest(HttpContext context) =>
        HasValidKey(context.Request.Headers[KeyHeader].ToString()) || context.User.HasPermission(Policies.DeviceManagement);

    // So sánh trên băm: thời gian không phụ thuộc nội dung lẫn độ dài khóa.
    private bool HasValidKey(string key) =>
        _keyHash is not null && key.Length > 0 && CryptographicOperations.FixedTimeEquals(Hash(key), _keyHash);

    private static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
