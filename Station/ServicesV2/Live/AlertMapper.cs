using System;
using Station.Models;

namespace Station.ServicesV2
{
    /// <summary>Tên hiển thị tra từ topology cho một cảnh báo; null khi topology chưa biết thiết bị đó.</summary>
    public sealed record AlertNames(
        string LineId, string LineName, string? NodeName, string? SensorName, string? SensorUnit, string? CameraId);

    /// <summary>Đổi cảnh báo của BackendV2 sang <see cref="Alert"/> mà giao diện Station dùng.</summary>
    public static class AlertMapper
    {
        private const string GatewayOfflineRule = "gateway_offline";
        private const string NodeOfflineRule = "node_offline";
        private const string IntrusionRule = "intrusion";
        private const string EdgeAiRule = "edge_ai";
        private const string UnclassifiedRule = "unclassified";

        public static Alert ToStation(BackendAlertDto dto, AlertNames names)
        {
            var nodeName = dto.Rule == GatewayOfflineRule ? $"Gateway {names.LineName}" : names.NodeName ?? dto.NodeId ?? string.Empty;
            var hasSensor = dto.SensorId != null;

            return new Alert
            {
                Id = dto.Id.ToString(),
                Title = TitleOf(dto),
                Description = dto.Message,
                Category = CategoryOf(dto),
                Severity = (AlertSeverity)Math.Clamp(dto.Severity, (int)AlertSeverity.Low, (int)AlertSeverity.Critical),
                State = StateOf(dto.State),
                LineId = names.LineId,
                LineName = names.LineName,
                NodeId = dto.NodeId ?? string.Empty,
                NodeName = nodeName,
                SensorId = dto.SensorId,
                SensorName = hasSensor ? names.SensorName ?? dto.SensorId : null,
                SensorType = dto.SensorKind,
                SensorValue = dto.Value,
                SensorUnit = hasSensor ? names.SensorUnit : null,
                Threshold = dto.Threshold,
                CameraId = names.CameraId,
                // Giao diện so ngày và in giờ trực tiếp từ các mốc này nên phải là giờ địa phương.
                CreatedAt = dto.CreatedAt.ToLocalTime(),
                AcknowledgedAt = dto.AcknowledgedAt?.ToLocalTime(),
                AcknowledgedBy = dto.AcknowledgedBy,
                ResolvedAt = dto.ResolvedAt?.ToLocalTime(),
                ResolvedBy = dto.ResolvedBy
            };
        }

        public static AlertCategory CategoryOf(BackendAlertDto dto) => dto.Rule switch
        {
            GatewayOfflineRule or NodeOfflineRule => AlertCategory.Connection,
            EdgeAiRule => AlertCategory.Intrusion,
            _ => dto.SensorKind switch
            {
                "light" => AlertCategory.Light,
                "water" => AlertCategory.WaterLevel,
                "temp" => AlertCategory.Temperature,
                "hum" => AlertCategory.Humidity,
                "radar" => AlertCategory.Radar,
                _ => AlertCategory.Other
            }
        };

        // Vị trí luôn hiển thị riêng (cột Vị trí, chi tiết, khung camera) nên không lặp lại trong tiêu đề.
        private static string TitleOf(BackendAlertDto dto) => dto.Rule switch
        {
            GatewayOfflineRule => "Mất kết nối Gateway",
            NodeOfflineRule => "Mất kết nối node",
            IntrusionRule => "Phát hiện xâm nhập",
            EdgeAiRule => "Edge AI phát hiện đối tượng",
            UnclassifiedRule => "Sự kiện chưa phân loại",
            _ => CategoryOf(dto) switch
            {
                AlertCategory.Light => "Ánh sáng vượt ngưỡng",
                AlertCategory.WaterLevel => "Mực nước vượt ngưỡng",
                AlertCategory.Temperature => "Nhiệt độ vượt ngưỡng",
                AlertCategory.Humidity => "Độ ẩm vượt ngưỡng",
                AlertCategory.Radar => "Radar phát hiện đối tượng",
                _ => "Cảnh báo thiết bị"
            }
        };

        private static AlertState StateOf(int state) => state switch
        {
            BackendAlertDto.StateOpen => AlertState.Unprocessed,
            BackendAlertDto.StateAcknowledged => AlertState.Acknowledged,
            _ => AlertState.Resolved
        };
    }
}
