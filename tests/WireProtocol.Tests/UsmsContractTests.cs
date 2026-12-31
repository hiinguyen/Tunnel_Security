using System.Text;
using WireProtocol;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace WireProtocol.Tests;

public class UsmsTopicsTests
{
    [Theory]
    [InlineData("data", UsmsTopicKind.Data)]
    [InlineData("event", UsmsTopicKind.Event)]
    [InlineData("status", UsmsTopicKind.Status)]
    [InlineData("linkstats", UsmsTopicKind.LinkStats)]
    [InlineData("raw", UsmsTopicKind.Raw)]
    [InlineData("join", UsmsTopicKind.Join)]
    [InlineData("cmd", UsmsTopicKind.Command)]
    [InlineData("cmd/state", UsmsTopicKind.CommandState)]
    [InlineData("registry", UsmsTopicKind.Registry)]
    public void Builds_and_parses_line_topics(string suffix, UsmsTopicKind kind)
    {
        var topic = $"usms/ST-01/gw/3/{suffix}";

        Assert.True(UsmsTopics.TryParse(topic, out var address));
        Assert.Equal(new UsmsTopicAddress(kind, "ST-01", 3, null), address);
    }

    [Fact]
    public void Builders_match_the_parser()
    {
        Assert.Equal("usms/ST-01/gw/3/data", UsmsTopics.Data("ST-01", 3));
        Assert.Equal("usms/ST-01/gw/3/cmd/state", UsmsTopics.CommandState("ST-01", 3));
        Assert.Equal("usms/ST-01/gw/3/node/12/link", UsmsTopics.NodeLink("ST-01", 3, 12));
        Assert.Equal("usms/ST-01/gw/+/#", UsmsTopics.StationFilter("ST-01"));

        Assert.True(UsmsTopics.TryParse(UsmsTopics.NodeLink("ST-01", 3, 12), out var link));
        Assert.Equal(new UsmsTopicAddress(UsmsTopicKind.NodeLink, "ST-01", 3, 12), link);
    }

    [Theory]
    [InlineData("usms/ST+01/gw/3/data")]
    [InlineData("usms/ST-01/gw/+/data")]
    [InlineData("usms/ST-01/gw/0/data")]
    [InlineData("usms/ST-01/gw/03/data")]
    [InlineData("usms/ST-01/gw/3/node/x/link")]
    [InlineData("usms/ST-01/gw/3/cmd/other")]
    [InlineData("ts/1/gw/state")]
    [InlineData("usms/ST-01/gw/3")]
    public void Rejects_malformed_topics(string topic) => Assert.False(UsmsTopics.TryParse(topic, out _));

    [Theory]
    [InlineData("ST/01")]
    [InlineData("#")]
    [InlineData("")]
    public void Builders_refuse_wildcards_in_station_code(string station) =>
        Assert.Throws<ArgumentException>(() => UsmsTopics.Data(station, 1));

    [Fact]
    public void Direction_of_each_kind()
    {
        Assert.False(UsmsTopics.IsUplink(UsmsTopicKind.Command));
        Assert.False(UsmsTopics.IsUplink(UsmsTopicKind.Registry));
        Assert.True(UsmsTopics.IsUplink(UsmsTopicKind.CommandState));
    }
}

public class UsmsMessagesTests
{
    [Theory]
    [InlineData("1.0", true)]
    [InlineData("1.7", true)]
    [InlineData("2.0", false)]
    [InlineData("1", false)]
    [InlineData(null, false)]
    public void Only_the_same_major_version_is_compatible(string? version, bool compatible) =>
        Assert.Equal(compatible, UsmsVersion.IsCompatible(version));

    [Fact]
    public void Data_message_uses_short_keys_and_omits_nulls()
    {
        var message = new UsmsItemsMessage
        {
            Gateway = 1, Boot = 17, Seq = 40213, Ts = 1766300000123, CodeTable = 1,
            Items =
            [
                new UsmsItem
                {
                    Kind = UsmsValues.Measurement, Node = 12, Block = "nh", ReceivedAt = 1766300000041, Channel = "lan",
                    Measures = [new UsmsMeasure { Code = 3, Ordinal = 1, Value = 28.5 }]
                }
            ]
        };

        var json = Encoding.UTF8.GetString(UsmsJson.Serialize(message));

        Assert.Equal(
            """{"v":"1.0","gw":1,"boot":17,"seq":40213,"ts":1766300000123,"ct":1,"items":[{"k":"meas","node":12,"blk":"nh","t":1766300000041,"ch":"lan","m":[{"c":3,"o":1,"val":28.5}]}]}""",
            json);
    }

    [Fact]
    public void Unknown_keys_are_ignored_when_reading()
    {
        var json = """{"v":"1.3","gw":2,"boot":1,"seq":5,"ts":10,"state":"online","future":{"x":1}}"""u8;

        Assert.True(UsmsJson.TryDeserialize<UsmsStatusMessage>(json, out var status, out _));
        Assert.Equal(("1.3", 2, "online"), (status!.Version, status.Gateway, status.State));
    }

    [Fact]
    public void Lwt_payload_parses_as_offline_status_without_common_keys()
    {
        Assert.True(UsmsJson.TryDeserialize<UsmsStatusMessage>("""{"state":"offline"}"""u8, out var lwt, out _));
        Assert.Equal(UsmsValues.Offline, lwt!.State);
        Assert.Equal(0, lwt.Boot);
    }

    [Fact]
    public void Broken_json_is_reported_not_thrown()
    {
        Assert.False(UsmsJson.TryDeserialize<UsmsItemsMessage>("{\"items\":["u8, out _, out var error));
        Assert.NotNull(error);
    }
}

public class CodeTableTests
{
    private readonly CodeTable _table = CodeTable.Default;

    [Fact]
    public void Default_table_loads_with_a_version()
    {
        Assert.Equal(1, _table.Version);
        Assert.True(_table.TryGetQuantity(3, out var temp));
        Assert.Equal(("temp", (byte)SensorTypeByte.TemperatureHumidity), (temp.Name, temp.Tlv));
        Assert.True(_table.TryGetCommand("node.control", out var control));
        Assert.Equal((byte)NodeCommand.Control, control.Gsan);
    }

    [Fact]
    public void Temperature_humidity_tlv_decodes_to_two_codes()
    {
        var value = new TemperatureHumidityValue(28.5f, 71f).ToBytes();

        Assert.Equal(DecodeOutcome.Ok, _table.TryDecode(0x03, 1, value, out var values));
        Assert.Equal([(3, 28.5), (4, 71.0)], values.Select(v => ((int)v.Quantity.Code, v.Value)));
    }

    [Fact]
    public void Radar_decodes_object_count_with_detail()
    {
        var radar = new RadarValue([new RadarObject(1, 2, 0, 0.5f, 3.4f, 0.1f)]).ToBytes();

        Assert.Equal(DecodeOutcome.Ok, _table.TryDecode(0x04, 1, radar, out var values));
        Assert.Equal(1, values.Single().Value);
        Assert.NotNull(values.Single().Detail);
    }

    [Fact]
    public void Unknown_type_and_short_value_are_distinguished()
    {
        Assert.Equal(DecodeOutcome.UnknownType, _table.TryDecode(0x7E, 1, [1, 2, 3, 4], out _));
        Assert.Equal(DecodeOutcome.BadFormat, _table.TryDecode(0x01, 1, [1, 2], out _));
    }
}

public class CodeTableRadarGuardTests
{
    [Fact]
    public void Radar_object_with_a_non_finite_value_is_bad_format_instead_of_breaking_json()
    {
        var radar = new RadarValue([new RadarObject(1, 2, 0, 0.5f, float.NaN, 0.1f)]).ToBytes();

        Assert.Equal(DecodeOutcome.BadFormat, CodeTable.Default.TryDecode(0x04, 1, radar, out _));
    }
}
