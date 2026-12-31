using BackendV2.Models;

namespace BackendV2.Gateway.Alerts;

/// <summary>Tên luật và nhóm của cảnh báo.</summary>
public static class AlertRules
{
    public const string Intrusion = "intrusion";
    public const string EdgeAi = "edge_ai";
    public const string Unclassified = "unclassified";
    public const string RadarKind = "radar";

    /// <summary>
    /// Nhóm An ninh (Tệp 02 Mục 2.3, 2.4): không bao giờ tự đóng khi tín hiệu hết, chỉ người trực đóng;
    /// mọi tín hiệu của cùng Node gộp vào một cảnh báo đang mở.
    /// </summary>
    public static bool IsSecurity(Alert alert) =>
        alert.SensorKind == RadarKind || alert.Rule is Intrusion or EdgeAi;

    /// <summary>Tín hiệu từ hiện trường (cảm biến, an ninh), khác với cảnh báo mất kết nối thiết bị.</summary>
    public static bool IsFieldSignal(Alert alert) => alert.SensorId is not null || IsSecurity(alert);
}
