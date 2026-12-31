using Station.Models;
using Station.ServicesV2;
using static Station.Live.Tests.TestData;

namespace Station.Live.Tests;

public class AlertMapperTests
{
    private static readonly AlertNames Names = new("LINE-DC", "Tuyến Đội Cấn", "Hố ga DC-03", "Mực nước DC-03", "m", "CAM-L1-N3");

    [Fact]
    public void Sensor_alert_carries_names_values_and_camera()
    {
        var alert = AlertMapper.ToStation(SensorAlert(severity: BackendAlertDto.SeverityCritical), Names);

        Assert.Equal(AlertCategory.WaterLevel, alert.Category);
        Assert.Equal(AlertSeverity.Critical, alert.Severity);
        Assert.Equal(AlertState.Unprocessed, alert.State);
        Assert.Equal("Mực nước vượt ngưỡng", alert.Title);
        Assert.Equal("Mực nước 1.8 m vượt ngưỡng 1.5 m", alert.Description);
        Assert.Equal(("L1-N3", "Hố ga DC-03", "Tuyến Đội Cấn"), (alert.NodeId, alert.NodeName, alert.LineName));
        Assert.Equal((1.8, 1.5, "m"), (alert.SensorValue!.Value, alert.Threshold!.Value, alert.SensorUnit));
        Assert.Equal("CAM-L1-N3", alert.CameraId);
        Assert.Equal(T0, alert.CreatedAt);
        Assert.Equal(TimeZoneInfo.Local.GetUtcOffset(T0), alert.CreatedAt.Offset);
    }

    [Theory]
    [InlineData("light", AlertCategory.Light)]
    [InlineData("temp", AlertCategory.Temperature)]
    [InlineData("hum", AlertCategory.Humidity)]
    [InlineData("radar", AlertCategory.Radar)]
    [InlineData("something-new", AlertCategory.Other)]
    public void Category_follows_sensor_kind(string kind, AlertCategory expected) =>
        Assert.Equal(expected, AlertMapper.CategoryOf(SensorAlert() with { SensorKind = kind, Rule = $"{kind}_threshold" }));

    [Theory]
    [InlineData("intrusion", "radar", AlertCategory.Radar, "Phát hiện xâm nhập")]
    [InlineData("edge_ai", null, AlertCategory.Intrusion, "Edge AI phát hiện đối tượng")]
    [InlineData("unclassified", null, AlertCategory.Other, "Sự kiện chưa phân loại")]
    public void Field_events_have_their_own_titles(string rule, string? kind, AlertCategory category, string title)
    {
        var dto = SensorAlert() with { Rule = rule, SensorKind = kind, SensorId = null, Value = null, Threshold = null };

        var alert = AlertMapper.ToStation(dto, Names);

        Assert.Equal((category, title), (alert.Category, alert.Title));
    }

    [Fact]
    public void Node_offline_is_a_connection_alert()
    {
        var dto = SensorAlert() with { Rule = "node_offline", SensorKind = null, SensorId = null, Value = null, Threshold = null };

        var alert = AlertMapper.ToStation(dto, Names);

        Assert.Equal(AlertCategory.Connection, alert.Category);
        Assert.Equal("Mất kết nối node", alert.Title);
        Assert.Null(alert.SensorId);
        Assert.Null(alert.SensorName);
        Assert.Null(alert.SensorUnit);
    }

    [Fact]
    public void Gateway_offline_has_no_node()
    {
        var dto = SensorAlert() with { Rule = "gateway_offline", NodeId = null, NodeByteId = null, SensorKind = null, SensorId = null };

        var alert = AlertMapper.ToStation(dto, Names with { NodeName = null, CameraId = null });

        Assert.Equal(string.Empty, alert.NodeId);
        Assert.Equal("Gateway Tuyến Đội Cấn", alert.NodeName);
        Assert.Equal("Mất kết nối Gateway", alert.Title);
    }

    [Theory]
    [InlineData(BackendAlertDto.StateOpen, AlertState.Unprocessed)]
    [InlineData(BackendAlertDto.StateAcknowledged, AlertState.Acknowledged)]
    [InlineData(BackendAlertDto.StateResolved, AlertState.Resolved)]
    public void State_is_translated(int backend, AlertState expected) =>
        Assert.Equal(expected, AlertMapper.ToStation(SensorAlert(state: backend), Names).State);
}
