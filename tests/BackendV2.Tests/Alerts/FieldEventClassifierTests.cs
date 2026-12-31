using System.Text.Json;
using BackendV2.Gateway;
using BackendV2.Gateway.Alerts;
using BackendV2.Tests.Support;
using WireProtocol.Usms;

namespace BackendV2.Tests.Alerts;

public class FieldEventClassifierTests
{
    private static readonly NodeEntry Node = new(1, 3, "L1-N3", null);

    private static FieldEventRaised? Classify(string json) =>
        FieldEventClassifier.Classify(Node, JsonSerializer.Deserialize<UsmsItem>(json, UsmsJson.Options)!, GatewayTestHost.T0);

    [Fact]
    public void Intrusion_code_carries_the_details_of_the_radar()
    {
        var signal = Classify("""{"k":"evt","node":3,"code":2101,"args":{"o":2,"objects":3,"nearest_m":4.5}}""")!;

        Assert.Equal((AlertRules.Intrusion, "radar", (byte?)2, 3.0), (signal.Rule, signal.SensorKind, signal.Ordinal, signal.Value));
        Assert.Equal("Phát hiện xâm nhập tại N3 tuyến 1: 3 đối tượng, gần nhất 4,5 m", signal.Message);
        Assert.Equal(GatewayTestHost.T0, signal.At);
    }

    [Theory]
    [InlineData("""{"k":"evt","node":3,"code":2101}""")]
    [InlineData("""{"k":"evt","node":3,"code":2101,"args":{"o":"x","objects":[1],"nearest_m":null}}""")]
    [InlineData("""{"k":"evt","node":3,"code":2101,"args":{"o":999}}""")]
    public void Malformed_details_never_lose_the_intrusion(string json)
    {
        var signal = Classify(json)!;

        Assert.Equal((AlertRules.Intrusion, null), (signal.Rule, signal.Ordinal));
        Assert.Equal("Phát hiện xâm nhập tại N3 tuyến 1", signal.Message);
    }

    [Theory]
    [InlineData("""{"k":"evt","node":3,"code":9999}""", 9999)]
    [InlineData("""{"k":"evt","node":3}""", null)]
    public void Code_missing_from_the_table_is_unclassified_not_ignored(string json, int? code)
    {
        var signal = Classify(json)!;

        Assert.Equal((AlertRules.Unclassified, code), (signal.Rule, signal.Code));
    }

    [Fact]
    public void Edge_ai_start_is_a_signal_and_end_is_not()
    {
        var signal = Classify("""{"k":"ai","node":3,"ai":{"phase":"start","label":"person","conf":0.91}}""")!;

        Assert.Equal((AlertRules.EdgeAi, (double?)null), (signal.Rule, signal.Value));
        Assert.Equal("Edge AI phát hiện person tại N3 tuyến 1 (độ tin cậy 91%)", signal.Message);
        Assert.Null(Classify("""{"k":"ai","node":3,"ai":{"phase":"end","label":"person"}}"""));
    }

    [Fact]
    public void Edge_ai_without_a_body_is_still_a_signal_and_long_labels_are_cut()
    {
        Assert.Contains("đối tượng", Classify("""{"k":"ai","node":3}""")!.Message);

        var signal = Classify("""{"k":"ai","node":3,"ai":{"label":"LABEL","conf":7}}""".Replace("LABEL", new string('x', 500)))!;
        Assert.True(signal.Message.Length < 100);
        Assert.DoesNotContain("%", signal.Message);
    }
}
