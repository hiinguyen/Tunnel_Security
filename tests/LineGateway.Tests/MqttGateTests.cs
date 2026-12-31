using System.Text.Json.Nodes;
using LineGateway.MqttPart;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class MqttGateTests
{
    private static LineGatewayOptions Options(ContractMode mode) => new()
    {
        ContractMode = mode, MqttHost = "broker.local", MqttPort = 1883, MqttUseTls = false, MqttKeepAliveSeconds = 10, MqttSessionExpirySeconds = 600
    };

    private static MQTTnet.MqttClientOptions Build(ContractMode mode, LineGatewayOptions? options = null) =>
        MqttGate.BuildLineOptions(options ?? Options(mode), "hw-line", TestIds.Line, TestIds.Station, "line-1", "secret");

    // ---- DownlinkFilters ----

    [Fact]
    public void Legacy_mode_subscribes_only_to_the_line_node_downlinks()
    {
        Assert.Equal(["ts/1/n/+/down"], MqttGate.DownlinkFilters(ContractMode.Legacy, TestIds.Line, TestIds.Station));
    }

    [Fact]
    public void Dual_mode_subscribes_to_both_trees()
    {
        Assert.Equal(["ts/1/n/+/down", "usms/ST-01/gw/1/cmd"], MqttGate.DownlinkFilters(ContractMode.Dual, TestIds.Line, TestIds.Station));
    }

    [Fact]
    public void V1_mode_keeps_only_the_join_downlink_of_the_legacy_tree_plus_cmd()
    {
        // Gia nhập Node (Node 0) vẫn ở cây cũ tới B9; lệnh tới Node đã chuyển hết sang cmd.
        Assert.Equal(["ts/1/n/0/down", "usms/ST-01/gw/1/cmd"], MqttGate.DownlinkFilters(ContractMode.V1, TestIds.Line, TestIds.Station));
    }

    [Theory]
    [InlineData(ContractMode.Legacy)]
    [InlineData(ContractMode.Dual)]
    [InlineData(ContractMode.V1)]
    public void Filters_never_use_the_multi_level_wildcard_or_reach_another_line(ContractMode mode)
    {
        var filters = MqttGate.DownlinkFilters(mode, TestIds.Line, TestIds.Station);

        Assert.All(filters, f => Assert.DoesNotContain('#', f));
        Assert.All(filters, f => Assert.True(f.StartsWith("ts/1/") || f.StartsWith("usms/ST-01/gw/1/"), f));
    }

    [Fact]
    public void Dual_and_V1_filters_include_the_exact_command_topic_other_stations_cannot_use()
    {
        Assert.Contains(UsmsTopics.Command(TestIds.Station, TestIds.Line), MqttGate.DownlinkFilters(ContractMode.Dual, TestIds.Line, TestIds.Station));
        Assert.Contains(UsmsTopics.Command(TestIds.Station, TestIds.Line), MqttGate.DownlinkFilters(ContractMode.V1, TestIds.Line, TestIds.Station));
        Assert.DoesNotContain(UsmsTopics.Command(TestIds.Station, TestIds.Line), MqttGate.DownlinkFilters(ContractMode.Legacy, TestIds.Line, TestIds.Station));
    }

    // ---- BuildLineOptions ----

    [Theory]
    [InlineData(ContractMode.Legacy)]
    [InlineData(ContractMode.Dual)]
    [InlineData(ContractMode.V1)]
    public void Line_connection_uses_mqtt_v5_with_a_durable_session_and_a_10_second_keepalive(ContractMode mode)
    {
        var options = Build(mode);

        Assert.Equal(MqttProtocolVersion.V500, options.ProtocolVersion);
        Assert.False(options.CleanSession);   // clean start = false
        Assert.Equal(600u, options.SessionExpiryInterval);
        Assert.Equal(TimeSpan.FromSeconds(10), options.KeepAlivePeriod);
        Assert.Equal("hw-line", options.ClientId);
    }

    [Fact]
    public void Session_expiry_and_keepalive_follow_the_configuration()
    {
        var configured = Options(ContractMode.V1);
        configured.MqttSessionExpirySeconds = 1800;
        configured.MqttKeepAliveSeconds = 20;

        var options = Build(ContractMode.V1, configured);

        Assert.Equal((1800u, TimeSpan.FromSeconds(20)), (options.SessionExpiryInterval, options.KeepAlivePeriod));
    }

    [Theory]
    [InlineData(ContractMode.Dual)]
    [InlineData(ContractMode.V1)]
    public void Dual_and_v1_will_is_the_status_topic_with_state_offline_retained_qos1_and_no_common_keys(ContractMode mode)
    {
        var options = Build(mode);

        Assert.Equal("usms/ST-01/gw/1/status", options.WillTopic);
        Assert.True(options.WillRetain);
        Assert.Equal(MqttQualityOfServiceLevel.AtLeastOnce, options.WillQualityOfServiceLevel);
        var will = JsonNode.Parse(options.WillPayload)!.AsObject();
        Assert.Equal(["state"], will.Select(p => p.Key));   // Phụ lục A Mục 4: LWT không có khoá chung
        Assert.Equal(UsmsValues.Offline, (string)will["state"]!);
    }

    [Fact]
    public void Legacy_will_stays_on_the_legacy_gateway_state_topic()
    {
        var options = Build(ContractMode.Legacy);

        Assert.Equal("ts/1/gw/state", options.WillTopic);
        Assert.Equal("offline", System.Text.Encoding.UTF8.GetString(options.WillPayload));
        Assert.True(options.WillRetain);
        Assert.Equal(MqttQualityOfServiceLevel.AtLeastOnce, options.WillQualityOfServiceLevel);
    }

    [Fact]
    public void Will_topic_matches_the_status_topic_the_gateway_publishes_when_online()
    {
        var options = Build(ContractMode.V1);

        Assert.Equal(UsmsTopics.Status(TestIds.Station, TestIds.Line), options.WillTopic);
    }

    [Fact]
    public void Tls_is_off_by_default_in_these_options_and_on_when_requested()
    {
        Assert.False(Build(ContractMode.V1).ChannelOptions.TlsOptions.UseTls);

        var tls = Options(ContractMode.V1);
        tls.MqttUseTls = true;

        Assert.True(Build(ContractMode.V1, tls).ChannelOptions.TlsOptions.UseTls);
    }
}
