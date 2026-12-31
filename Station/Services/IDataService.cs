using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Station.Models;

namespace Station.Services;

/// <summary>
/// Interface chung cho MockDataService và RealDataService.
/// ViewModels dùng interface này thay vì dùng MockDataService.Instance trực tiếp.
/// </summary>
public interface IDataService
{
    IReadOnlyList<SimulatedSensor> Sensors { get; }
    IReadOnlyList<SimulatedCamera> Cameras { get; }
    IReadOnlyList<TunnelNode> Nodes { get; }
    IReadOnlyList<TunnelLine> Lines { get; }
    ObservableCollection<Alert> ActiveAlerts { get; }
    ObservableCollection<Alert> AlertHistory { get; }

    event EventHandler<SensorTickEventArgs>? SensorTick;
    event EventHandler<AlertGeneratedEventArgs>? AlertGenerated;
    event EventHandler? TopologyLoaded;

    /// <summary>ActiveAlerts/AlertHistory vừa đổi: có cảnh báo mới, đổi mức, được xác nhận hoặc đã kết thúc.</summary>
    event EventHandler? AlertsUpdated;

    /// <summary>Đang nhận dữ liệu trực tiếp. Thay đổi được báo qua DeviceStatusChanged hoặc TopologyLoaded.</summary>
    bool IsConnected { get; }

    /// <summary>IsOnline của node, cảm biến hoặc camera, hoặc IsConnected vừa đổi (danh sách thiết bị giữ nguyên).</summary>
    event EventHandler? DeviceStatusChanged;

    /// <summary>Thiết bị phần cứng mới gửi yêu cầu gia nhập.</summary>
    event EventHandler<JoinRequestNotification>? NewJoinRequest;

    void Start();
    void Stop();

    /// <summary>Xác nhận cảnh báo ở nguồn dữ liệu; ném exception khi nguồn không nhận.</summary>
    Task AcknowledgeAlertAsync(string alertId, CancellationToken cancellationToken = default);


	/// <summary>
	/// Kết thúc cảnh báo kèm kết luận và ghi chú.
	/// </summary>
	Task ResolveAlertAsync(	string alertId,	AlertConclusion conclusion,	string? note, CancellationToken cancellationToken = default);

	/// <summary>Tải lại cảnh báo từ nguồn dữ liệu.</summary>
	Task RefreshAlertsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<JoinRequestNotification>> GetPendingJoinRequestsAsync();
    Task<bool> ApproveJoinRequestAsync(int requestId, byte nodeByteId);
    Task<bool> RejectJoinRequestAsync(int requestId, string? reason = null);

    /// <summary>
    /// Đăng ký 1 thiết bị Raspberry Pi có camera (code-pi/pi_cam/camera_publisher.py).
    /// Thành công thì Cameras/Nodes đã có thiết bị mới và TopologyLoaded đã được raise.
    /// </summary>
    Task<PiCameraRegistrationResult> RegisterPiCameraAsync(
        PiCameraRegistration registration, CancellationToken cancellationToken = default);

    /// <summary>Clip tự động trên backend; null khi nguồn dữ liệu không hỗ trợ (mock, backend v1).</summary>
    IClipCaptureClient? ClipCapture { get; }
}

/// <summary>Thông tin người dùng nhập khi thêm thiết bị Pi.</summary>
public sealed record PiCameraRegistration(string DeviceName, string IpAddress, string NodeId, string CameraId);

/// <summary>Camera vừa đăng ký và lệnh cần chạy trên Pi để bắt đầu truyền hình.</summary>
public sealed record PiCameraRegistrationResult(SimulatedCamera Camera, string PiCommand);
