using BackendV2.Gateway.Mqtt;

namespace BackendV2.Tests;

public class MqttSubscriptionTests
{
    [Fact]
    public void Legacy_subscribes_to_the_ts_tree_only_as_before()
    {
        var filters = MqttConnectionService.SubscriptionFilters(isV1: false, "ST-01", sharedGroup: null);

        Assert.Equal(["ts/+/n/+/up/+", "ts/+/gw/+", "ts/prov/+/req"], filters);
    }

    [Fact]
    public void Legacy_keeps_the_shared_subscription_for_node_uplinks()
    {
        var filters = MqttConnectionService.SubscriptionFilters(isV1: false, "ST-01", sharedGroup: "backend");

        Assert.Equal("$share/backend/ts/+/n/+/up/+", filters[0]);
    }

    [Fact]
    public void V1_subscribes_to_the_station_tree_plus_the_legacy_join_provisioning_and_gateway_state_topics()
    {
        var filters = MqttConnectionService.SubscriptionFilters(isV1: true, "ST-01", sharedGroup: null);

        Assert.Equal(["usms/ST-01/gw/+/#", "ts/+/n/0/up/+", "ts/prov/+/req", "ts/+/gw/+"], filters);
        Assert.DoesNotContain("ts/+/n/+/up/+", filters); // Node đã gắn không còn đi cây cũ.
    }

    [Theory]
    [InlineData("ts/1/n/3/up/data", true)]
    [InlineData("usms/ST-01/gw/1/data", true)]
    [InlineData("usms/ST-01/gw/1/event", false)]
    [InlineData("usms/ST-01/gw/1/status", false)]
    [InlineData("usms/ST-01/gw/1/cmd/state", false)]
    [InlineData("ts/1/n/3/up/status", false)]
    [InlineData("ts/1/n/0/up/join", false)]
    [InlineData("other/x/data", false)]
    public void Data_topics_go_to_the_data_inbox(string topic, bool expected)
    {
        Assert.Equal(expected, MqttConnectionService.IsDataTopic(topic));
    }
}
