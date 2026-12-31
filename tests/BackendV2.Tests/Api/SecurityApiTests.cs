using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using BackendV2.Auth;

namespace BackendV2.Tests.Api;

public class SecurityApiTests(BackendFactory factory) : IClassFixture<BackendFactory>
{
    private async Task<WebSocket> ConnectAsync(string pathAndQuery, string? key = null)
    {
        var client = factory.Server.CreateWebSocketClient();
        if (key is not null)
        {
            client.ConfigureRequest = request => request.Headers[CameraAccess.KeyHeader] = key;
        }

        return await client.ConnectAsync(new Uri($"wss://localhost/ws/camera/{pathAndQuery}"), CancellationToken.None);
    }

    private async Task AssertRefusedAsync(string pathAndQuery, string? key = null)
    {
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync(pathAndQuery, key));
        Assert.Contains("401", failure.Message);
    }

    [Fact]
    public async Task Nobody_can_create_an_account_without_signing_in()
    {
        using var client = await factory.ClientAsync(null);
        var account = new { username = "mallory", password = "Mallory-123!", fullName = "M", roleCode = "ADMIN" };

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("api/auth/register", account)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/auth/create-user", account)).StatusCode);
    }

    [Fact]
    public async Task Only_administrators_can_create_accounts()
    {
        using var client = await factory.ClientAsync(await factory.TokenOfRoleAsync("OPERATOR"));

        var response = await client.PostAsJsonAsync("api/auth/create-user", new { username = "x1", password = "Xxxxx-123!", fullName = "X" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Camera_view_needs_a_signed_in_user()
    {
        await AssertRefusedAsync("cam-1/view");
        await AssertRefusedAsync("cam-1/view?access_token=garbage");
        await AssertRefusedAsync("cam-1/view", key: BackendFactory.CameraKey); // Khóa đẩy hình không xem được.

        using var viewer = await ConnectAsync($"cam-1/view?access_token={await factory.TokenOfRoleAsync("VIEWER")}");
        Assert.Equal(WebSocketState.Open, viewer.State);
    }

    [Fact]
    public async Task Camera_push_needs_the_device_key_or_a_device_manager()
    {
        await AssertRefusedAsync("cam-2/ingest");
        await AssertRefusedAsync("cam-2/ingest", key: "wrong");
        await AssertRefusedAsync($"cam-2/ingest?access_token={await factory.TokenOfRoleAsync("VIEWER")}");

        using var device = await ConnectAsync("cam-2/ingest", key: BackendFactory.CameraKey);
        using var manager = await ConnectAsync($"cam-2/ingest?access_token={await factory.TokenOfRoleAsync("OPERATOR")}");
        Assert.Equal((WebSocketState.Open, WebSocketState.Open), (device.State, manager.State));
    }

    [Fact]
    public async Task Frames_pushed_with_the_key_reach_a_signed_in_viewer()
    {
        using var device = await ConnectAsync("cam-3/ingest", key: BackendFactory.CameraKey);
        using var viewer = await ConnectAsync($"cam-3/view?access_token={await factory.AdminTokenAsync()}");
        var frame = Encoding.ASCII.GetBytes("jpeg-bytes");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await device.SendAsync(frame, WebSocketMessageType.Binary, true, timeout.Token);

        var buffer = new byte[64];
        var received = await viewer.ReceiveAsync(buffer, timeout.Token);
        Assert.Equal(frame, buffer[..received.Count]);
    }

    [Fact]
    public async Task Token_in_the_query_string_is_only_accepted_on_streaming_paths()
    {
        using var client = await factory.ClientAsync(null);

        var response = await client.GetAsync($"api/node?access_token={await factory.AdminTokenAsync()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
