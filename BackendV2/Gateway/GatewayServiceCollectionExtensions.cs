using BackendV2.Data;
using BackendV2.Gateway.Alerts;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Ingestion;
using BackendV2.Gateway.Ingress;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway.Provisioning;
using BackendV2.Gateway.Realtime;
using BackendV2.Gateway.Uplink;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using WireProtocol.Usms;

namespace BackendV2.Gateway;

public static class GatewayServiceCollectionExtensions
{
    /// <summary>
    /// Đăng ký toàn bộ phía PC của giao thức PC - NM. Thứ tự AddHostedService là thứ tự khởi động:
    /// nạp topology và trạng thái trước, kết nối MQTT sau cùng để không bản tin nào tới khi service chưa sẵn sàng.
    /// </summary>
    public static IServiceCollection AddGateway(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ContractOptions>(configuration.GetSection(ContractOptions.Section));
        services.Configure<MqttOptions>(configuration.GetSection(MqttOptions.Section));
        services.Configure<GatewayOptions>(configuration.GetSection(GatewayOptions.Section));
        services.Configure<StationOptions>(configuration.GetSection(StationOptions.Section));
        services.Configure<ReadingWriterOptions>(configuration.GetSection(ReadingWriterOptions.Section));
        services.Configure<RawPacketOptions>(configuration.GetSection(RawPacketOptions.Section));
        services.Configure<SimulationOptions>(configuration.GetSection(SimulationOptions.Section));

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<TopologyCache>();
        services.AddSingleton(sp => new SensorLevelTracker(sp.GetRequiredService<IOptions<GatewayOptions>>().Value.LevelRecoverySamples));
        services.AddSingleton<RealtimeNotifier>();
        services.AddSingleton<SensorIngestion>();
        services.AddSingleton<IMeasurementIngestion>(sp => sp.GetRequiredService<SensorIngestion>());
        services.AddSingleton<CommandDispatcher>();
        services.AddSingleton<CommandJournal>();
        services.AddSingleton<ICommandJournal>(sp => sp.GetRequiredService<CommandJournal>());
        services.AddSingleton<CommandService>();
        services.AddSingleton<ICommandStateSink>(sp => sp.GetRequiredService<CommandService>());
        services.AddSingleton<IngressCounters>();
        services.AddSingleton<DynamicSecurityClient>();
        services.AddSingleton<DeviceKeyStore>();
        services.AddSingleton<GatewayProvisioningService>();
        services.AddSingleton<NodeAllocator>();
        services.AddSingleton<NodeJoinService>();
        services.AddSingleton<RegistryPublisher>();
        services.AddSingleton<IRegistrySink>(sp => sp.GetRequiredService<RegistryPublisher>());
        services.AddSingleton<NodeLifecycleService>();
        services.AddSingleton<GatewayMessageRouter>();
        services.AddSingleton<ILegacyMessageHandler>(sp => sp.GetRequiredService<GatewayMessageRouter>());
        AddContractHandler(services, configuration);

        services.AddSingleton<SensorCatalog>();
        services.AddSingleton<TimeSeriesSchema>();
        services.AddSingleton<ReadingWriter>();
        services.AddSingleton<RawPacketWriter>();
        services.AddSingleton<IRawPacketSink>(sp => sp.GetRequiredService<RawPacketWriter>());
        services.AddSingleton<UplinkPublisher>();
        services.AddSingleton<AlertEngine>();
        services.AddSingleton<IAlertSink>(sp => sp.GetRequiredService<AlertEngine>());
        services.AddSingleton<DeviceHealthService>();
        services.AddSingleton<IGatewayHealth>(sp => sp.GetRequiredService<DeviceHealthService>());
        services.AddSingleton(sp =>
        {
            var connection = ActivatorUtilities.CreateInstance<MqttConnectionService>(sp);
            // DynamicSecurityClient cần IMqttPublisher (chính connection này), nên chỉ resolve khi đã kết nối,
            // không resolve trong factory, nếu không DI sẽ đệ quy vô hạn.
            connection.OnConnected(ct => sp.GetRequiredService<DynamicSecurityClient>().OnConnectedAsync(connection, ct));
            if (sp.GetRequiredService<IOptions<ContractOptions>>().Value.IsV1)
            {
                connection.OnConnected(ct => sp.GetRequiredService<RegistryPublisher>().OnBrokerConnectedAsync(ct));
            }

            connection.HandleInline(MqttConnectionService.DynSecResponseTopic,
                payload => sp.GetRequiredService<DynamicSecurityClient>().OnResponse(payload));
            return connection;
        });
        services.AddSingleton<IMqttPublisher>(sp => sp.GetRequiredService<MqttConnectionService>());
        services.AddSingleton<IBrokerConnectionState>(sp => sp.GetRequiredService<MqttConnectionService>());

        services.AddHostedService<TopologyLoader>();
        services.AddHostedService(sp => sp.GetRequiredService<SensorCatalog>());
        services.AddHostedService(sp => sp.GetRequiredService<ReadingWriter>());
        services.AddHostedService(sp => sp.GetRequiredService<AlertEngine>());
        services.AddHostedService(sp => sp.GetRequiredService<DeviceHealthService>());
        services.AddHostedService(sp => sp.GetRequiredService<UplinkPublisher>());
        services.AddHostedService(sp => sp.GetRequiredService<GatewayProvisioningService>());
        services.AddHostedService(sp => sp.GetRequiredService<MqttConnectionService>());

        return services;
    }

    /// <summary>
    /// Chọn bộ xử lý bản tin theo <c>Contract:Mode</c>. Legacy và Dual (ở Station Dual giống Legacy) giữ router cây <c>ts/</c> cũ,
    /// không thêm dịch vụ nền nào. Chỉ V1 mới dùng <see cref="GatewayIngress"/>, bộ đếm có báo cáo định kỳ, sổ lệnh, lưu gói lạ,
    /// danh sách đã duyệt, và bắt mã trạm hợp lệ
    /// ngay lúc khởi động (mã trạm nằm trong topic nên mã sai làm hỏng cả cây).
    /// </summary>
    private static void AddContractHandler(IServiceCollection services, IConfiguration configuration)
    {
        var mode = configuration.GetSection(ContractOptions.Section).Get<ContractOptions>()?.Mode ?? ContractMode.Legacy;
        if (mode != ContractMode.V1)
        {
            services.AddSingleton<IMqttMessageHandler>(sp => sp.GetRequiredService<GatewayMessageRouter>());
            return;
        }

        services.AddOptions<StationOptions>()
            .Validate(o => UsmsTopics.IsValidStationCode(o.Id),
                "Station:Id must be 1..32 characters of [A-Za-z0-9_-] when Contract:Mode is V1 (it is part of every MQTT topic)")
            .ValidateOnStart();
        services.AddSingleton(_ => new DuplicateFilter());
        services.AddSingleton<IMqttMessageHandler, GatewayIngress>();
        services.AddSingleton<IngressCountersReporter>();
        services.AddHostedService(sp => sp.GetRequiredService<IngressCountersReporter>());
        services.AddHostedService(sp => sp.GetRequiredService<CommandJournal>());
        services.AddHostedService(sp => sp.GetRequiredService<RawPacketWriter>());
        services.AddHostedService(sp => sp.GetRequiredService<RegistryPublisher>());
    }

    private sealed class TopologyLoader(TopologyCache topology, IServiceScopeFactory scopeFactory, ILogger<TopologyLoader> logger)
        : IHostedService
    {
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            using var scope = scopeFactory.CreateScope();
            await topology.LoadAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), cancellationToken);
            logger.LogInformation("[Topology] Loaded {Lines} lines, {Nodes} nodes", topology.Lines.Count, topology.Nodes.Count);
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
