using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BackendV2.Data;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Ingestion;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WireProtocol.Usms;

namespace BackendV2.Tests.Api;

public class DeviceApiTests(BackendFactory factory) : IClassFixture<BackendFactory>
{
    private const string PowerUrl = "api/lines/1/nodes/3/commands/power";

    private async Task<HttpClient> AsAsync(string role) => await factory.ClientAsync(await factory.TokenOfRoleAsync(role));

    // ---- xóa node ----

    [Fact]
    public async Task Deleted_node_disappears_but_its_record_stays_and_can_be_created_again()
    {
        using var client = await AsAsync("OPERATOR");
        var node = new { id = "map-1", name = "Hố ga 1", description = "" };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/node", node)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("api/node", node)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("api/node/map-1")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("api/node/map-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("api/node/map-1")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.NotNull((await db.Nodes.IgnoreQueryFilters().SingleAsync(n => n.Id == "map-1")).DeletedAt);
            Assert.Contains(await db.AuditLogs.ToListAsync(), a => a is { Action: "node.delete", TargetId: "map-1" });
        }

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("api/node", node with { name = "Mới" })).StatusCode);
        Assert.Equal("Mới", (await client.GetFromJsonAsync<JsonElement>("api/node/map-1")).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Viewer_cannot_change_nodes()
    {
        using var client = await AsAsync("VIEWER");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("api/node/any")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("api/node", new { id = "x", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("api/camera/any")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("api/camera", new { id = "x", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("api/sensor/any")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/node")).StatusCode);
    }

    // ---- lệnh nguồn ----

    [Fact]
    public async Task Power_cycle_is_sent_to_the_gateway_itself_and_its_result_is_returned()
    {
        await factory.SeedNodeAsync();
        factory.Services.GetRequiredService<DeviceHealthService>().OnGatewayState(1, true);
        using var client = await AsAsync("OPERATOR");

        var pending = client.PostAsJsonAsync(PowerUrl, new { action = "Cycle" });
        await Eventually.TrueAsync(() => factory.Publisher.Messages.Any(m => m.Topic.EndsWith("/cmd")), "the command is published");
        var command = JsonSerializer.Deserialize<UsmsCommandMessage>(
            factory.Publisher.Messages.Last(m => m.Topic.EndsWith("/cmd")).Payload, UsmsJson.Options)!;
        Assert.Equal(("power.cycle", (ushort)0, "gw", 3), (command.Op, command.Node, command.Block, command.Args!["target"]!.GetValue<int>()));

        factory.Services.GetRequiredService<CommandService>().OnCommandState(
            1, new UsmsCommandStateMessage { Id = command.Id, State = "DONE", Attempts = 1, Gateway = 1 });

        var response = await pending;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Completed", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        var lookup = await client.GetFromJsonAsync<JsonElement>($"api/commands/{command.Id}");
        Assert.Equal("Completed", lookup.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("VIEWER", "Cycle", HttpStatusCode.Forbidden)]
    [InlineData("OPERATOR", "Off", HttpStatusCode.Forbidden)]
    [InlineData("OPERATOR", "Explode", HttpStatusCode.BadRequest)]
    [InlineData("OPERATOR", null, HttpStatusCode.BadRequest)]
    public async Task Power_command_checks_the_role_and_the_action(string role, string? action, HttpStatusCode expected)
    {
        await factory.SeedNodeAsync();
        using var client = await AsAsync(role);

        Assert.Equal(expected, (await client.PostAsJsonAsync(PowerUrl, new { action })).StatusCode);
    }

    [Fact]
    public async Task Power_command_for_an_unknown_node_is_not_found()
    {
        await factory.SeedNodeAsync();
        using var client = await AsAsync("OPERATOR");

        var response = await client.PostAsJsonAsync("api/lines/1/nodes/99/commands/power", new { action = "On" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- gia nhập và gói lạ, đi qua đúng cửa vào MQTT ----

    [Fact]
    public async Task Join_request_is_listed_and_approved_through_the_api()
    {
        await factory.SeedNodeAsync();
        using var client = await AsAsync("OPERATOR");
        await ReceiveAsync("join", 1, "\"pi_uid\":\"PI-API\",\"nh_uid\":\"NH-API\",\"reason\":1,\"hello\":1");
        JsonElement request = default;
        await Eventually.TrueAsync(async () =>
        {
            var waiting = await client.GetFromJsonAsync<JsonElement>("api/registrations?awaitingOnly=true");
            request = waiting.EnumerateArray().FirstOrDefault(r => r.GetProperty("piUid").GetString() == "PI-API");
            return request.ValueKind == JsonValueKind.Object;
        }, "the request is listed");

        using var viewer = await AsAsync("VIEWER");
        var url = $"api/registrations/{request.GetProperty("id").GetGuid()}/approve";
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync(url, new { })).StatusCode);
        var response = await client.PostAsJsonAsync(url, new { });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var approved = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Approved", "L1-N1"), (approved.GetProperty("decision").GetString(), approved.GetProperty("nodeId").GetString()));
        await Eventually.TrueAsync(() => factory.Publisher.Messages.Any(m => m.Topic.EndsWith("/registry")), "the registry is published");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"api/registrations/{Guid.NewGuid()}/reject", null)).StatusCode);
    }

    [Fact]
    public async Task Raw_packet_is_stored_and_can_be_read_back()
    {
        await factory.SeedNodeAsync();
        await ReceiveAsync("raw", 2, "\"node\":3,\"ct\":1,\"reason\":\"UNKNOWN_TYPE\",\"bytes\":\"AQID\"");
        using var client = await AsAsync("OPERATOR");

        await Eventually.TrueAsync(async () =>
            (await client.GetFromJsonAsync<JsonElement>("api/raw-packets?lineId=1&node=3")).EnumerateArray()
            .Any(p => p.GetProperty("bytes").GetString() == "AQID"), "the packet is stored");
    }

    private Task ReceiveAsync(string suffix, int seq, string body) => factory.Services.GetRequiredService<IMqttMessageHandler>().HandleAsync(
        $"usms/ST-01/gw/1/{suffix}",
        Encoding.UTF8.GetBytes($$"""{"v":"1.0","gw":1,"boot":1,"seq":{{seq}},"ts":1,{{body}}}"""), CancellationToken.None);
}
