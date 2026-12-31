using System.Text.Json;
using System.Text.Json.Nodes;
using BackendV2.Gateway;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway.Provisioning;
using BackendV2.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BackendV2.Tests;

/// <summary>Role của tuyến ngoài cây ts/ còn được cấp đúng phần của cây usms/{station}/gw/{line}/ (B4/B7).</summary>
public class DynamicSecurityUsmsAclTests
{
    private sealed class DynSecBroker : IMqttPublisher
    {
        public DynamicSecurityClient? Client { get; set; }
        public List<JsonObject> Commands { get; } = [];
        public string? CreateRoleError { get; set; }
        public bool IsConnected => true;

        public Task PublishAsync(string topic, ReadOnlyMemory<byte> payload, MqttQos qos, bool retain, CancellationToken ct,
            TimeSpan? expiry = null)
        {
            var body = JsonNode.Parse(payload.ToArray())!.AsObject();
            var responses = new JsonArray();
            foreach (var node in body["commands"]!.AsArray())
            {
                var command = node!.AsObject();
                Commands.Add(JsonNode.Parse(command.ToJsonString())!.AsObject());
                var name = command["command"]!.GetValue<string>();
                var response = new JsonObject { ["command"] = name, ["correlationData"] = command["correlationData"]!.GetValue<string>() };
                if (name == "getClient")
                {
                    response["error"] = "Client not found";
                }
                else if (name == "createRole" && CreateRoleError is not null)
                {
                    response["error"] = CreateRoleError;
                }

                responses.Add(response);
            }

            Client!.OnResponse(JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["responses"] = responses }));
            return Task.CompletedTask;
        }
    }

    private static (DynamicSecurityClient Client, DynSecBroker Broker) Create(string station = "ST-01")
    {
        var broker = new DynSecBroker();
        var options = Options.Create(new MqttOptions { DynamicSecurity = { Enabled = true } });
        var client = new DynamicSecurityClient(
            broker, options, Options.Create(new StationOptions { Id = station }), NullLogger<DynamicSecurityClient>.Instance);
        broker.Client = client;
        return (client, broker);
    }

    private static List<(string Type, string Topic)> Acls(JsonObject command) =>
        command["acls"]!.AsArray().Select(a => (a!["acltype"]!.GetValue<string>(), a["topic"]!.GetValue<string>())).ToList();

    [Fact]
    public async Task New_line_role_gets_legacy_and_usms_acls()
    {
        var (client, broker) = Create();

        await client.EnsureLineAccountAsync(2, CancellationToken.None);

        var acls = Acls(broker.Commands.Single(c => c["command"]!.GetValue<string>() == "createRole"));
        Assert.Contains(("publishClientSend", "ts/2/gw/#"), acls);
        Assert.Contains(("publishClientSend", "ts/2/n/+/up/#"), acls);
        Assert.Contains(("subscribePattern", "ts/2/n/+/down"), acls);

        const string prefix = "usms/ST-01/gw/2/";
        foreach (var suffix in new[] { "data", "event", "status", "node/+/link", "linkstats", "raw", "join", "cmd/state" })
        {
            Assert.Contains(("publishClientSend", prefix + suffix), acls);
        }

        Assert.Contains(("subscribePattern", prefix + "cmd"), acls);
        Assert.Contains(("subscribePattern", prefix + "registry"), acls);
        // Không được cho Gateway đăng chiều xuống hay ký tự đại diện rộng trên cây mới.
        Assert.DoesNotContain(acls, a => a.Type == "publishClientSend" && (a.Topic == prefix + "cmd" || a.Topic == prefix + "registry"));
        Assert.DoesNotContain(acls, a => a.Topic.StartsWith("usms/") && a.Topic.Contains('#'));
    }

    [Fact]
    public async Task Existing_role_is_topped_up_with_the_usms_acls()
    {
        var (client, broker) = Create();
        broker.CreateRoleError = "Role already exists";

        await client.EnsureLineAccountAsync(2, CancellationToken.None);

        var added = broker.Commands.Where(c => c["command"]!.GetValue<string>() == "addRoleACL").ToList();
        Assert.Equal(10, added.Count);
        Assert.All(added, c => Assert.Equal("line-2", c["rolename"]!.GetValue<string>()));
        Assert.Contains(added, c => c["topic"]!.GetValue<string>() == "usms/ST-01/gw/2/data");
    }

    [Fact]
    public async Task Line_role_of_another_line_never_covers_this_line()
    {
        var (client, broker) = Create();

        await client.EnsureLineAccountAsync(3, CancellationToken.None);

        var acls = Acls(broker.Commands.Single(c => c["command"]!.GetValue<string>() == "createRole"));
        Assert.DoesNotContain(acls, a => a.Topic.Contains("/gw/2/") || a.Topic.Contains("ts/2/"));
    }

    [Fact]
    public void Provision_response_carries_the_station_code()
    {
        var json = JsonSerializer.Serialize(
            new ProvisionResponse("approved", 1, "Tuyến 1", "line-1", "pw", "ST-01"), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Equal("ST-01", JsonNode.Parse(json)!["stationCode"]!.GetValue<string>());
    }
}
