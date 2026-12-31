using BackendV2.Data;
using BackendV2.Gateway;
using BackendV2.Gateway.Mqtt;
using BackendV2.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace BackendV2.Tests.Support;

/// <summary>
/// Các dịch vụ gateway thật trên CSDL Sqlite tạm và publisher MQTT giả. Dịch vụ nền không tự chạy, test tự bật thứ mình cần
/// bằng <see cref="StartAsync{T}"/>. Tuyến 1 có sẵn trong CSDL và topology.
/// </summary>
internal sealed class GatewayTestHost : IAsyncDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    private readonly TempFolder _folder = new();
    private readonly List<IHostedService> _started = [];
    private readonly ServiceProvider _provider;

    private GatewayTestHost(TimeProvider? time)
    {
        Time = time as FakeTimeProvider ?? new FakeTimeProvider(T0);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddSingleton(time ?? Time);
        services.AddGateway(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Contract:Mode"] = "V1", ["ReadingWriter:FlushIntervalMs"] = "10" })
            .Build());
        services.AddSingleton<IMqttPublisher>(Publisher);
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_folder.Sqlite("app.db")));
        services.AddDbContext<TimeSeriesDbContext>(o => o.UseSqlite(_folder.Sqlite("ts.db")));
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public FakeTimeProvider Time { get; }
    public FakeMqttPublisher Publisher { get; } = new();

    public static async Task<GatewayTestHost> CreateAsync(TimeProvider? time = null)
    {
        var host = new GatewayTestHost(time);
        await host.DbAsync(async db =>
        {
            await db.Database.EnsureCreatedAsync();
            db.Lines.Add(new Line { Id = 1, Name = "Tuyến 1", GatewayHardwareId = "hw-1" });
            return await db.SaveChangesAsync();
        });
        host.Get<TopologyCache>().UpsertLine(new LineEntry(1, "Tuyến 1", "hw-1"));
        return host;
    }

    public T Get<T>() where T : notnull => _provider.GetRequiredService<T>();

    public async Task<T> StartAsync<T>() where T : IHostedService
    {
        var service = Get<T>();
        await service.StartAsync(CancellationToken.None);
        _started.Add(service);
        return service;
    }

    public async Task StopAsync(IHostedService service)
    {
        _started.Remove(service);
        await service.StopAsync(CancellationToken.None);
    }

    public async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<T> TimeSeriesAsync<T>(Func<TimeSeriesDbContext, Task<T>> query)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TimeSeriesDbContext>());
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var service in Enumerable.Reverse(_started))
        {
            await service.StopAsync(CancellationToken.None);
        }

        await _provider.DisposeAsync();
        _folder.Dispose();
    }
}
