using BackendV2.Gateway;
using BackendV2.Models;

namespace BackendV2.Gateway.Alerts;

/// <summary>
/// Quy tắc mặc định cho cảnh báo cảm biến.
/// </summary>
public static class SensorAlertPolicy
{
    // Radar được xếp vào nhóm cảnh báo an ninh.
    public static bool IsIntrusion(string? kind)
    {
        return string.Equals(
            kind,
            "radar",
            StringComparison.OrdinalIgnoreCase);
    }

    // Xác định mức độ cảnh báo.
    public static AlertSeverity GetSeverity(
        string kind,
        ReadingLevel level)
    {
        if (IsIntrusion(kind))
        {
            return AlertSeverity.Critical;
        }

        // Tạm giữ nguyên mức cảnh báo môi trường
        // theo logic hiện tại của dự án.
        return level == ReadingLevel.Critical
            ? AlertSeverity.Critical
            : AlertSeverity.High;
    }

    // Cảnh báo an ninh không được tự động đóng.
    public static bool CanAutoResolve(string kind)
    {
        return !IsIntrusion(kind);
    }

    // An ninh gộp theo Node.
    // Các cảnh báo cảm biến khác gộp theo Sensor.
    public static string GetKey(
        SensorLevelChanged signal)
    {
        if (IsIntrusion(signal.Kind))
        {
            return $"intrusion:L{signal.LineId}-N{signal.NodeByteId}";
        }

        return DeviceIds.SensorAlertKey(signal.SensorId);
    }

    // Tìm cảnh báo đang mở tương ứng.
    public static Alert? FindActive(
        IReadOnlyDictionary<string, Alert> activeAlerts,
        SensorLevelChanged signal)
    {
        var key = GetKey(signal);

        if (activeAlerts.TryGetValue(key, out var alert))
        {
            return alert;
        }

        // Tương thích với cảnh báo radar cũ
        // đang được lưu theo khóa cảm biến.
        if (IsIntrusion(signal.Kind))
        {
            return activeAlerts.Values
                .Where(a =>
                    IsIntrusion(a.SensorKind) &&
                    a.LineId == signal.LineId &&
                    a.NodeByteId == signal.NodeByteId &&
                    a.State != AlertState.Resolved)
                .OrderByDescending(a => a.UpdatedAt)
                .FirstOrDefault();
        }

        return null;
    }
}