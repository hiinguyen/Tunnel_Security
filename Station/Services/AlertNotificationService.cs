using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Station.Models;
using Station.ServicesV2;

namespace Station.Services;

/// <summary>
/// Trung tâm thông báo cảnh báo dùng chung cho mọi cửa sổ Station: giữ hàng đợi cảnh báo chờ xác nhận, suy ra từ
/// <see cref="IDataService.ActiveAlerts"/>. Cảnh báo tự rời hàng đợi khi nguồn dữ liệu báo đã kết thúc hoặc đã được
/// người khác xác nhận. Nguồn dữ liệu raise sự kiện trên UI thread nên service này cũng vậy.
/// </summary>
public sealed class AlertNotificationService
{
    /// <summary>Đặt "1" để chỉ báo động những cảnh báo do AlertInjector phát (dùng khi trình diễn).</summary>
    private const string InjectedOnlyVariable = "STATION_ALERTS_INJECTED_ONLY";

    public static AlertNotificationService Instance { get; } = new();

    private readonly AlertInbox _inbox = new();
    private bool _started;
    private InjectedAlertGate? _gate;

    private AlertNotificationService() { }

    /// <summary>Cảnh báo đang chờ xác nhận, mức nghiêm trọng cao xếp trước.</summary>
    public IReadOnlyList<Alert> Pending => _inbox.Pending;

    /// <summary>Có cảnh báo mới hoặc cảnh báo cũ vừa tăng mức.</summary>
    public event EventHandler<Alert>? AlertRaised;

    /// <summary>Hàng đợi chờ xác nhận thay đổi (thêm, cập nhật, xác nhận hoặc tự kết thúc).</summary>
    public event EventHandler? PendingChanged;

    public void Start()
    {
        if (_started) return;
        _started = true;
        DataServiceLocator.Current.AlertsUpdated += (_, _) => Refresh();

        if (Environment.GetEnvironmentVariable(InjectedOnlyVariable) == "1")
        {
            _gate = InjectedAlertGate.Shared;
            _gate.Changed += (_, _) => Refresh();
            _gate.Start();
        }
    }

    /// <summary>
    /// Xác nhận cảnh báo ở nguồn dữ liệu. Cảnh báo rời hàng đợi ngay; nếu nguồn không nhận thì được đưa trở lại và
    /// exception được ném cho nơi gọi hiển thị.
    /// </summary>
    public async Task AcknowledgeAsync(Alert alert)
    {
        var previous = _inbox.Dismiss(alert);
        PendingChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            await DataServiceLocator.Current.AcknowledgeAlertAsync(alert.Id);
        }
        catch
        {
            _inbox.Restore(alert.Id, previous);
            Refresh();
            throw;
        }
    }

    private void Refresh()
    {
        var active = DataServiceLocator.Current.ActiveAlerts.Where(a => _gate is null || _gate.IsActive(a));
        var raised = _inbox.Sync(active);
        PendingChanged?.Invoke(this, EventArgs.Empty);

        // Hàng đợi xếp mức cao trước; báo mức cao sau cùng để hiệu ứng nháy của nó là hiệu ứng còn lại.
        foreach (var alert in raised.Reverse()) AlertRaised?.Invoke(this, alert);
    }
}
