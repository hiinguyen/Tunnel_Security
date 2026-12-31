using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Station.Services;

/// <summary>
/// Thông số và lệnh khởi chạy cho thiết bị Raspberry Pi chạy code-pi/pi_cam/camera_publisher.py.
/// Giữ khớp với mặc định của camera_publisher.py (640x480, 15 fps, preview cổng 8080).
/// </summary>
public static class PiCameraSetup
{
    public const string Resolution = "640x480";
    public const int Fps = 15;
    public const int PreviewPort = 8080;
    public const string ScriptDirectory = "~/tunnel-cam";

    /// <summary>Đặt vào lệnh khi không xác định được IP của máy trạm mà Pi gọi tới được.</summary>
    public const string UnknownHostPlaceholder = "<IP-may-tram>";

    /// <summary>Khóa đẩy hình là bí mật của BackendV2 (Camera:IngestKey), Station không biết nên người cài điền vào.</summary>
    public const string IngestKeyPlaceholder = "<khoa-camera>";

    /// <summary>Tên camera hiển thị: tránh "Camera Raspberry Pi Camera" khi tên thiết bị đã có chữ camera.</summary>
    public static string CameraNameFor(string deviceName) =>
        deviceName.Contains("camera", StringComparison.OrdinalIgnoreCase) ? deviceName : $"Camera {deviceName}";

    /// <summary>Pi đẩy frame lên BackendV2 (/ws/camera/{id}/ingest), Station xem qua relay.</summary>
    public static string PublishCommand(string backendWebSocketBase, string cameraId) =>
        $"cd {ScriptDirectory} && CAMERA_INGEST_KEY='{IngestKeyPlaceholder}' python3 camera_publisher.py --backend {backendWebSocketBase} " +
        $"--camera-id {cameraId} --preview-port {PreviewPort}";

    /// <summary>Không có backend: Pi chỉ mở HTTP preview, Station đọc thẳng /frame.</summary>
    public static string PreviewOnlyCommand() =>
        $"cd {ScriptDirectory} && python3 camera_publisher.py --no-publish --preview-port {PreviewPort}";

    /// <summary>URL MJPEG trên Pi; CameraVideoControl tự chuyển ".../stream" thành ".../frame".</summary>
    public static string PreviewStreamUrl(string piIpAddress) => $"http://{piIpAddress}:{PreviewPort}/stream";

    /// <summary>
    /// Gốc WebSocket camera của backend mà Pi gọi tới được. Station hay chạy với
    /// http://localhost:5080 - "localhost" trên Pi là chính Pi, nên thay bằng địa chỉ
    /// của máy này nằm cùng mạng con với Pi.
    /// </summary>
    public static string BackendWebSocketBaseFor(Uri backendBaseUrl, string piIpAddress)
    {
        var host = backendBaseUrl.Host;
        if (backendBaseUrl.IsLoopback)
        {
            // Không có card mạng nào cùng mạng con với Pi: để chỗ trống rõ ràng cho người dùng điền,
            // không bao giờ đưa "localhost" (trên Pi là chính Pi).
            host = IPAddress.TryParse(piIpAddress, out var piAddress)
                ? FindLocalAddressFacing(piAddress)?.ToString() ?? UnknownHostPlaceholder
                : UnknownHostPlaceholder;
        }

        var scheme = backendBaseUrl.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
        return $"{scheme}://{host}:{backendBaseUrl.Port}/ws/camera";
    }

    /// <summary>IPv4 của máy này cùng mạng con với <paramref name="remote"/>, hoặc null.</summary>
    public static IPAddress? FindLocalAddressFacing(IPAddress remote)
    {
        if (remote.AddressFamily != AddressFamily.InterNetwork) return null;
        var remoteBytes = remote.GetAddressBytes();

        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask != null)
            .FirstOrDefault(u => SameSubnet(u.Address.GetAddressBytes(), remoteBytes, u.IPv4Mask.GetAddressBytes()))
            ?.Address;
    }

    private static bool SameSubnet(byte[] a, byte[] b, byte[] mask)
    {
        for (var i = 0; i < 4; i++)
        {
            if ((a[i] & mask[i]) != (b[i] & mask[i])) return false;
        }
        return true;
    }
}
