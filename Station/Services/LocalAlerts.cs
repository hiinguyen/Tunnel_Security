using System;
using System.Collections.ObjectModel;
using System.Linq;
using Station.Models;

namespace Station.Services;

/// <summary>
/// Vòng đời cảnh báo cho nguồn dữ liệu không có server giữ trạng thái (mock, backend v1), theo cùng luật với BackendV2:
/// mỗi cảm biến có tối đa một cảnh báo đang mở, xác nhận không làm cảnh báo kết thúc.
/// </summary>
internal static class LocalAlerts
{
    private const string LocalActor = "Operator";

    public static bool HasOpenAlert(ObservableCollection<Alert> active, string sensorId, AlertSeverity severity) =>
        active.Any(a => a.SensorId == sensorId && a.Severity >= severity);

    public static bool Acknowledge(ObservableCollection<Alert> active, string alertId)
    {
        var alert = active.FirstOrDefault(a => a.Id == alertId);
        if (alert is not { State: AlertState.Unprocessed }) return false;

        alert.State = AlertState.Acknowledged;
        alert.AcknowledgedAt = DateTimeOffset.Now;
        alert.AcknowledgedBy = LocalActor;
        return true;
    }

    public static bool Resolve(ObservableCollection<Alert> active, Func<Alert, bool> match)
    {
        var ended = active.Where(match).ToList();
        foreach (var alert in ended)
        {
            alert.State = AlertState.Resolved;
            alert.ResolvedAt = DateTimeOffset.Now;
            alert.ResolvedBy = LocalActor;
            active.Remove(alert);
        }

        return ended.Count > 0;
    }
}
