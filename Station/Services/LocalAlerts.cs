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

	public static bool ResolveManually(
	ObservableCollection<Alert> active,
	string alertId,
	AlertConclusion conclusion,
	string? note)
	{
		var alert = active.FirstOrDefault(a => a.Id == alertId);

		if (alert is null)
		{
			throw new InvalidOperationException(
				"Không tìm thấy cảnh báo đang mở.");
		}

		if (alert.State != AlertState.Acknowledged)
		{
			throw new InvalidOperationException(
				"Phải xác nhận cảnh báo trước khi kết thúc.");
		}

		if (!Enum.IsDefined(typeof(AlertConclusion), conclusion))
		{
			throw new ArgumentException(
				"Kết luận cảnh báo không hợp lệ.");
		}

		if (note is { Length: > 1000 })
		{
			throw new ArgumentException(
				"Ghi chú không được vượt quá 1000 ký tự.");
		}

		alert.Conclusion = conclusion;
		alert.ResolutionNote = string.IsNullOrWhiteSpace(note)
			? null
			: note.Trim();

		return Resolve(active, a => a.Id == alertId);
	}
}
