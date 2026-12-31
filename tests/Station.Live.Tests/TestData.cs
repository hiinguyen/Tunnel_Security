using Station.Models;
using Station.ServicesV2;

namespace Station.Live.Tests;

internal static class TestData
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 31, 1, 0, 0, TimeSpan.Zero);

    public static BackendAlertDto SensorAlert(
        Guid? id = null, int severity = BackendAlertDto.SeverityHigh, int state = BackendAlertDto.StateOpen, int minute = 0) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Key = "sensor:L1-N3-water-1",
        Rule = "water_threshold",
        Severity = severity,
        State = state,
        LineId = 1,
        NodeByteId = 3,
        NodeId = "L1-N3",
        SensorId = "L1-N3-water-1",
        SensorKind = "water",
        SensorOrdinal = 1,
        Value = 1.8,
        Threshold = 1.5,
        Message = "Mực nước 1.8 m vượt ngưỡng 1.5 m",
        CreatedAt = T0.AddMinutes(minute),
        UpdatedAt = T0.AddMinutes(minute)
    };

    public static Alert StationAlert(
        string id, AlertSeverity severity = AlertSeverity.High, AlertState state = AlertState.Unprocessed, int minute = 0) => new()
    {
        Id = id,
        Severity = severity,
        State = state,
        CreatedAt = T0.AddMinutes(minute)
    };
}
