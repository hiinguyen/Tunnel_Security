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

    /// <summary>Kết thúc cảnh báo ở nguồn dữ liệu; ném exception khi nguồn không nhận.</summary>
    Task ResolveAlertAsync(string alertId, CancellationToken cancellationToken = default);

    /// <summary>Tải lại cảnh báo từ nguồn dữ liệu.</summary>
    Task RefreshAlertsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<JoinRequestNotification>> GetPendingJoinRequestsAsync();
    Task<bool> ApproveJoinRequestAsync(int requestId, byte nodeByteId);
    Task<bool> RejectJoinRequestAsync(int requestId, string? reason = null);
}
