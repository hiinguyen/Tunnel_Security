using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Station.ServicesV2
{
    /// <summary>
    /// REST client for BackendV2 (Auth/Node/Sensor/Camera/Reading endpoints).
    /// </summary>
    public partial class ApiClient
    {
        private readonly HttpClient _http;

        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public string? AccessToken { get; private set; }
        public string? RefreshToken { get; private set; }
        private DateTimeOffset _accessTokenExpiresAt;

        /// <summary>
        /// Gọi khi access token hết hạn và refresh token không dùng được nữa (vd đăng nhập lại
        /// bằng credential cấu hình). Null = không tự đăng nhập lại.
        /// </summary>
        public Func<Task>? ReauthenticateAsync { get; set; }

        public ApiClient(string baseUrl)
        {
            _http = new HttpClient
            {
                BaseAddress = new Uri(baseUrl),
                Timeout = TimeSpan.FromSeconds(10)
            };
        }

        public async Task<LoginResultDto> LoginAsync(string username, string password)
        {
            var response = await _http.PostAsJsonAsync("/api/Auth/login", new { username, password });
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<LoginResultDto>(_jsonOpts)
                ?? throw new InvalidOperationException("Login response body was empty.");

            ApplyToken(result);
            return result;
        }

        public async Task<bool> TryRefreshTokenAsync()
        {
            if (string.IsNullOrEmpty(RefreshToken))
                return false;

            var response = await _http.PostAsJsonAsync("/api/Auth/refresh", new { refreshToken = RefreshToken });
            if (!response.IsSuccessStatusCode)
                return false;

            var result = await response.Content.ReadFromJsonAsync<LoginResultDto>(_jsonOpts);
            if (result == null)
                return false;

            ApplyToken(result);
            return true;
        }

        public void SignOut()
        {
            AccessToken = null;
            RefreshToken = null;
            _http.DefaultRequestHeaders.Authorization = null;
        }

        private void ApplyToken(LoginResultDto login)
        {
            AccessToken = login.AccessToken;
            RefreshToken = login.RefreshToken;
            _accessTokenExpiresAt = login.ExpiresAt;
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        }

        /// <summary>
        /// Access token còn hạn cho SignalR: hub nối lại sau nhiều giờ không thể dùng lại token của lần kết nối đầu.
        /// </summary>
        public async Task<string?> GetValidAccessTokenAsync()
        {
            var isFresh = AccessToken != null && _accessTokenExpiresAt - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(1);
            if (!isFresh && !await TryRefreshTokenAsync() && ReauthenticateAsync != null)
            {
                await ReauthenticateAsync();
            }

            return AccessToken;
        }

        public Task<List<NodeDto>> GetNodesAsync() => GetListAsync<NodeDto>("/api/Node");

        public Task<List<SensorDto>> GetSensorsAsync() => GetListAsync<SensorDto>("/api/Sensor");

        public Task<List<CameraDto>> GetCamerasAsync() => GetListAsync<CameraDto>("/api/Camera");

        private async Task<List<T>> GetListAsync<T>(string path)
        {
            using var response = await SendAuthorizedAsync(ct => _http.GetAsync(path, ct), CancellationToken.None);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<List<T>>(json, _jsonOpts) ?? new List<T>();
        }

        /// <summary>
        /// Gửi request; nếu 401 (token hết hạn - Development 60 phút) thì refresh, không được thì
        /// đăng nhập lại qua <see cref="ReauthenticateAsync"/>, rồi gửi lại đúng 1 lần.
        /// </summary>
        private async Task<HttpResponseMessage> SendAuthorizedAsync(
            Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
        {
            var response = await send(cancellationToken);
            if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

            var renewed = await TryRefreshTokenAsync();
            if (!renewed && ReauthenticateAsync != null)
            {
                try
                {
                    await ReauthenticateAsync();
                    renewed = true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ApiClient] Đăng nhập lại thất bại: {ex.Message}");
                }
            }
            if (!renewed) return response;

            response.Dispose();
            return await send(cancellationToken);
        }

        public async Task CreateNodeAsync(NodeCreateRequest node, CancellationToken cancellationToken = default)
        {
            using var response = await SendAuthorizedAsync(ct => _http.PostAsJsonAsync("/api/Node", node, ct), cancellationToken);
            await EnsureSuccessAsync(response, "tạo node");
        }

        public async Task CreateCameraAsync(CameraCreateRequest camera, CancellationToken cancellationToken = default)
        {
            using var response = await SendAuthorizedAsync(ct => _http.PostAsJsonAsync("/api/Camera", camera, ct), cancellationToken);
            await EnsureSuccessAsync(response, "tạo camera");
        }

        public async Task DeleteNodeAsync(string nodeId, CancellationToken cancellationToken = default)
        {
            using var response = await SendAuthorizedAsync(
                ct => _http.DeleteAsync($"/api/Node/{Uri.EscapeDataString(nodeId)}", ct), cancellationToken);
            await EnsureSuccessAsync(response, "xoá node");
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response, string action)
        {
            if (response.IsSuccessStatusCode) return;
            var body = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException(
                $"BackendV2 từ chối {action}: {(int)response.StatusCode} {response.ReasonPhrase}. {Truncate(body, 300)}",
                null, response.StatusCode);
        }

        private static string Truncate(string value, int max) =>
            value.Length <= max ? value : value[..max] + "…";
    }

    /// <summary>Thân POST /api/Node - tên field khớp BackendV2.Models.Node.</summary>
    public sealed record NodeCreateRequest(
        string Id,
        string Code,
        string Name,
        string Description,
        string? IpAddress,
        string? CameraId,
        int Status);

    /// <summary>Thân POST /api/Camera - tên field khớp BackendV2.Models.Camera.
    /// Protocol: 0=RTSP, 1=HTTP, 2=WebSocket. Status: thứ tự enum CameraStatus.</summary>
    public sealed record CameraCreateRequest(
        string Id,
        string Name,
        string Description,
        string NodeId,
        string StreamUrl,
        int Protocol,
        int Status,
        string? Resolution,
        int? Fps,
        string? Codec);

    /// <summary>
    /// Khớp field-for-field với BackendV2.Models.Node. Status là int vì BackendV2 không
    /// cấu hình JsonStringEnumConverter — enum serialize theo thứ tự khai báo:
    /// 0=Online, 1=Warning, 2=Critical, 3=Offline, 4=Maintenance, 5=Unknown.
    /// </summary>
    public class NodeDto
    {
        public string Id { get; set; } = string.Empty;
        public string? Code { get; set; }
        public string Name { get; set; } = string.Empty;
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string Description { get; set; } = string.Empty;

        public int Status { get; set; }
        public DateTime? LastOnline { get; set; }

        public int? LineId { get; set; }
        public byte? NodeByteId { get; set; }

        public string? HardwareId { get; set; }
        public string? Mac { get; set; }
        public string? IpAddress { get; set; }
        public string? FirmwareVersion { get; set; }
        public bool IsHub { get; set; }

        public double? BatteryLevel { get; set; }
        public int? RSSI { get; set; }

        public string? CameraId { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class SensorDto
    {
        public string Id { get; set; } = string.Empty;
        public string NodeId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Type { get; set; } = 0; // 0=Analog, 1=Digital, 2=Temperature, 3=Humidity, 4=Pressure, 5=Light, 6=Sound, 7=Gas, 8=Motion, 9=Other
        public string Unit { get; set; } = string.Empty;
        public double? WarningThreshold { get; set; }
        public double? CriticalThreshold { get; set; }
        public bool IsEnabled { get; set; } = true;
        public string Description { get; set; } = string.Empty;
        public double? CurrentValue { get; set; }
        public string? CurrentLevel { get; set; } // "Normal" | "Warning" | "Critical"
        public DateTime? LastReading { get; set; }
        public int? SamplingRate { get; set; } // in seconds
        public int? SampleingRateHz { get; set; } // in Hz

        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class CameraDto
    {
        public string Id { get; set; } = string.Empty;
        public string NodeId { get; set; } = string.Empty;
        public string DeviceId { get; set; } = string.Empty;
        // BackendV2.Models.Camera gọi field này là "name".
        [JsonPropertyName("name")]
        public string CameraName { get; set; } = string.Empty;
        public string StreamUrl { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        // Stream properties
        public string Resolution { get; set; } = "1280x720";
        public int? Fps { get; set; } = 30;
        public string Codec { get; set; } = "H.264";

        // Camera settings
        public bool IrEnabled { get; set; }
        public string IrMode { get; set; } = "AUTO"; // AUTO, ON, OFF
        public bool HdrEnabled { get; set; }
        public string HdrMode { get; set; } = "AUTO";

        // Status
        public bool IsRecording { get; set; }
        public DateTime? LastFrameTime { get; set; }

        // Stats
        public double Bitrate { get; set; } // Mbps
        public int FrameCount { get; set; }
        public int DroppedFrames { get; set; }
    }

    /// <summary>Khớp field-for-field với BackendV2.DTOs.LoginResponse.</summary>
    public class LoginResultDto
    {
        public string AccessToken { get; set; } = string.Empty;
        public string RefreshToken { get; set; } = string.Empty;
        public DateTimeOffset ExpiresAt { get; set; }
    }
}
