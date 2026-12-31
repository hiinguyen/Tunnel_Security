using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BackendV2.Data;
using BackendV2.Gateway;
using BackendV2.Gateway.Mqtt;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BackendV2.Tests.Api;

/// <summary>Cả ứng dụng thật (Program, xác thực, middleware) trên Sqlite tạm, ngoài môi trường Development, broker giả.</summary>
public sealed class BackendFactory : WebApplicationFactory<Program>
{
    public const string CameraKey = "camera-key-for-tests-only";
    private const string AdminPassword = "Admin-Test-123!";
    private readonly TempFolder _folder = new();

    internal FakeMqttPublisher Publisher { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in new Dictionary<string, string>
                 {
                     ["Database:Provider"] = "Sqlite",
                     ["ConnectionStrings:DefaultConnection"] = _folder.Sqlite("app.db"),
                     ["ConnectionStrings:TimeSeries"] = _folder.Sqlite("ts.db"),
                     ["DataProtection:KeysPath"] = Path.Combine(_folder.Path, "keys"),
                     ["Clips:Folder"] = Path.Combine(_folder.Path, "clips"),
                     ["Jwt:Secret"] = "a-long-random-secret-used-by-tests-only-0123456789",
                     ["Jwt:Issuer"] = "tests",
                     ["Jwt:Audience"] = "tests",
                     ["Jwt:AccessTokenMinutes"] = "60",
                     ["Jwt:RefreshTokenDays"] = "1",
                     ["LoginSecurity:MaxFailedLoginAttempts"] = "5",
                     ["LoginSecurity:FailedAttemptWindowMinutes"] = "15",
                     ["LoginSecurity:LockoutMinutes"] = "15",
                     ["Auth:BootstrapAdminPassword"] = AdminPassword,
                     ["Mqtt:Port"] = "1",
                     ["Mqtt:DynamicSecurity:Enabled"] = "false",
                     ["Contract:Mode"] = "V1",
                     ["Camera:IngestKey"] = CameraKey
                 })
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IMqttPublisher>(Publisher)));
    }

    public Task<string> AdminTokenAsync() => LoginAsync("admin", AdminPassword);

    /// <summary>Token của một người dùng mới tạo với vai trò cho trước.</summary>
    public async Task<string> TokenOfRoleAsync(string roleCode)
    {
        const string password = "User-Test-123!";
        var username = $"u{Guid.NewGuid():N}";
        using var admin = await ClientAsync(await AdminTokenAsync());
        (await admin.PostAsJsonAsync("api/auth/create-user", new { username, password, fullName = roleCode })).EnsureSuccessStatusCode();
        var roleId = await IdOfAsync(admin, "api/auth/roles", "code", roleCode);
        var userId = await IdOfAsync(admin, "api/auth/users", "username", username);
        (await admin.PutAsJsonAsync($"api/auth/users/{userId}/access", new { roleIds = new[] { roleId }, isActive = true })).EnsureSuccessStatusCode();
        return await LoginAsync(username, password);
    }

    private static async Task<Guid> IdOfAsync(HttpClient client, string url, string property, string value) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).EnumerateArray()
        .Single(e => e.GetProperty(property).GetString() == value).GetProperty("id").GetGuid();

    public Task<HttpClient> ClientAsync(string? token)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return Task.FromResult(client);
    }

    /// <summary>Tuyến 1 với Node 3 đang hoạt động, cả trong CSDL lẫn topology.</summary>
    public async Task SeedNodeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Lines.FindAsync(1) is not null)
        {
            return;
        }

        db.Lines.Add(new Line { Id = 1, Name = "Tuyến 1", GatewayHardwareId = "hw-1" });
        db.Nodes.Add(new Node { Id = "L1-N3", Name = "Node 3", LineId = 1, NodeByteId = 3 });
        await db.SaveChangesAsync();
        var topology = Services.GetRequiredService<TopologyCache>();
        topology.UpsertLine(new LineEntry(1, "Tuyến 1", "hw-1"));
        topology.UpsertNode(new NodeEntry(1, 3, "L1-N3", null));
    }

    private async Task<string> LoginAsync(string username, string password)
    {
        using var client = await ClientAsync(null);
        var response = await client.PostAsJsonAsync("api/auth/login", new { username, password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_folder.Path))
        {
            _folder.Dispose();
        }
    }
}
