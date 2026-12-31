using BackendV2.Gateway;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Ingress;
using BackendV2.Gateway.Mqtt;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using WireProtocol.Usms;

namespace BackendV2.Tests;

public class GatewayDependencyInjectionTests
{
    [Fact]
    public async Task All_gateway_services_resolve_without_cycles()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddGateway(new ConfigurationBuilder().Build());
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        // Vòng phụ thuộc qua factory không bị DI phát hiện mà đệ quy vô hạn, nên giới hạn thời gian để test không treo.
        var resolve = Task.Run(() =>
        {
            var hosted = provider.GetServices<IHostedService>().ToList();
            var handler = provider.GetRequiredService<IMqttMessageHandler>();
            return (hosted, handler);
        });

        var (hosted, router) = await resolve.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsType<GatewayMessageRouter>(router);
        Assert.Contains(hosted, h => h is MqttConnectionService);
        Assert.Equal(8, hosted.Count(h => h.GetType().Namespace!.StartsWith("BackendV2.Gateway")));
    }

    private static ServiceProvider BuildV1(string? stationId = null)
    {
        var settings = new Dictionary<string, string?> { ["Contract:Mode"] = "V1" };
        if (stationId is not null)
        {
            settings["Station:Id"] = stationId;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddGateway(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public async Task V1_graph_resolves_with_the_ingress_as_the_message_handler()
    {
        await using var provider = BuildV1();

        var resolve = Task.Run(() =>
        {
            var hosted = provider.GetServices<IHostedService>().ToList();
            var handler = provider.GetRequiredService<IMqttMessageHandler>();
            var legacy = provider.GetRequiredService<ILegacyMessageHandler>();
            provider.GetRequiredService<CommandService>();
            provider.GetRequiredService<IngressCounters>();
            return (hosted, handler, legacy);
        });

        var (hostedServices, ingress, legacyRouter) = await resolve.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsType<GatewayIngress>(ingress);
        Assert.IsType<GatewayMessageRouter>(legacyRouter);
        Assert.Contains(hostedServices, h => h is MqttConnectionService);
        Assert.Contains(hostedServices, h => h is IngressCountersReporter);
        Assert.Equal(12, hostedServices.Count(h => h.GetType().Namespace!.StartsWith("BackendV2.Gateway")));
    }

    [Fact]
    public async Task V1_rejects_an_invalid_station_code_at_startup()
    {
        await using var provider = BuildV1(stationId: "ST/01");

        var failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<StationOptions>>().Value);
        Assert.Contains("Station:Id", failure.Message);
    }

    [Fact]
    public async Task Legacy_mode_does_not_validate_the_station_code()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Station:Id"] = "ST/01" }).Build();
        services.AddGateway(config);
        await using var provider = services.BuildServiceProvider();

        Assert.Equal("ST/01", provider.GetRequiredService<IOptions<StationOptions>>().Value.Id);
        Assert.Equal(ContractMode.Legacy, provider.GetRequiredService<IOptions<ContractOptions>>().Value.Mode);
    }
}
