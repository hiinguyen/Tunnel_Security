using LineGateway.Gi;
using Microsoft.Extensions.Options;
using WireProtocol;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

public static class MqttPartServiceCollectionExtensions
{
    public const string DurableFileName = "gateway-durable.json";

    /// <summary>
    /// Đăng ký năm nhóm của phần MQTT (Tệp 06 Mục 1.1): cửa MQTT, chuyển đổi theo bảng mã, theo dõi (bảng lệnh, join, link),
    /// cửa GI và lưu bền. Cây v1.0 chỉ được dựng khi chế độ hợp đồng khác Legacy.
    /// </summary>
    public static IServiceCollection AddMqttPart(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<LineGatewayOptions>>().Value;
            var directory = Path.GetDirectoryName(Path.GetFullPath(options.StatePath)) ?? ".";
            return new DurableStore(Path.Combine(directory, DurableFileName), sp.GetRequiredService<ILogger<DurableStore>>());
        });

        // boot tăng và được ghi đĩa khi Sequencer được tạo, trước bản tin đầu tiên (Phụ lục A Mục 4).
        services.AddSingleton(sp =>
        {
            var time = sp.GetRequiredService<TimeProvider>();
            return new Sequencer(sp.GetRequiredService<DurableStore>().StartNewBoot(time), time);
        });
        services.AddSingleton<DropCounters>();
        services.AddSingleton(new CodeTableConverter(CodeTable.Default));

        services.AddSingleton<MqttGate>();
        services.AddSingleton<IMqttOut>(sp => sp.GetRequiredService<MqttGate>());
        services.AddSingleton<ILineIdentity>(sp => sp.GetRequiredService<MqttGate>());

        services.AddSingleton(sp => new LegacyBridge(
            sp.GetRequiredService<IMqttOut>(), sp.GetRequiredService<ILineIdentity>(), sp.GetRequiredService<IGatewayInterface>(),
            Options(sp).ContractMode, sp.GetRequiredService<DropCounters>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<LegacyBridge>>()));

        services.AddSingleton(sp => new DataBatcher(
            sp.GetRequiredService<IMqttOut>(), sp.GetRequiredService<ILineIdentity>(), sp.GetRequiredService<Sequencer>(),
            sp.GetRequiredService<DropCounters>(), sp.GetRequiredService<TimeProvider>(),
            TimeSpan.FromMilliseconds(Options(sp).DataBatchMilliseconds), Options(sp).DataBatchMaxItems, CodeTable.Default.Version,
            sp.GetRequiredService<ILogger<DataBatcher>>()));

        services.AddSingleton(sp => new UsmsUplink(
            sp.GetRequiredService<IMqttOut>(), sp.GetRequiredService<ILineIdentity>(), sp.GetRequiredService<Sequencer>(),
            sp.GetRequiredService<CodeTableConverter>(), sp.GetRequiredService<DataBatcher>(), sp.GetRequiredService<DropCounters>(),
            sp.GetRequiredService<TimeProvider>(), Options(sp).RawPerMinute, sp.GetRequiredService<ILogger<UsmsUplink>>()));

        services.AddSingleton(sp => new CommandTracker(
            sp.GetRequiredService<IMqttOut>(), sp.GetRequiredService<ILineIdentity>(), sp.GetRequiredService<Sequencer>(),
            sp.GetRequiredService<CodeTableConverter>(), sp.GetRequiredService<IGatewayInterface>(), sp.GetRequiredService<DurableStore>(),
            sp.GetRequiredService<DropCounters>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<CommandTracker>>()));

        services.AddSingleton(sp => new StatusPublisher(
            sp.GetRequiredService<IMqttOut>(), sp.GetRequiredService<ILineIdentity>(), sp.GetRequiredService<Sequencer>(),
            sp.GetRequiredService<IGatewayInterface>(), V1Tree<UsmsUplink>(sp), sp.GetRequiredService<DropCounters>(),
            Options(sp).ContractMode, CodeTable.Default.Version, sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<StatusPublisher>>()));

        services.AddSingleton(sp => new GiGate(
            sp.GetRequiredService<IGatewayInterface>(), sp.GetRequiredService<LegacyBridge>(), V1Tree<UsmsUplink>(sp),
            V1Tree<CommandTracker>(sp), sp.GetRequiredService<ILogger<GiGate>>()));

        // Thứ tự khởi động: nối dây trước, rồi cửa MQTT, rồi các vòng đăng định kỳ và cửa GI.
        services.AddHostedService<Wiring>();
        services.AddHostedService(sp => sp.GetRequiredService<MqttGate>());
        services.AddHostedService(sp => sp.GetRequiredService<StatusPublisher>());
        services.AddHostedService(sp => sp.GetRequiredService<GiGate>());
        return services;
    }

    private static LineGatewayOptions Options(IServiceProvider sp) => sp.GetRequiredService<IOptions<LineGatewayOptions>>().Value;

    /// <summary>Thành phần của cây v1.0, null khi chế độ là Legacy.</summary>
    private static T? V1Tree<T>(IServiceProvider sp) where T : class =>
        Options(sp).ContractMode == ContractMode.Legacy ? null : sp.GetRequiredService<T>();

    /// <summary>Đăng ký việc làm sau mỗi lần nối broker và nơi xử lý bản tin chiều xuống.</summary>
    private sealed class Wiring(IServiceProvider sp, ILogger<Wiring> logger) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            var gate = sp.GetRequiredService<MqttGate>();
            var status = sp.GetRequiredService<StatusPublisher>();
            var legacy = sp.GetRequiredService<LegacyBridge>();
            var usms = V1Tree<UsmsUplink>(sp);
            var tracker = V1Tree<CommandTracker>(sp);
            var boot = sp.GetRequiredService<Sequencer>().Boot;

            gate.OnConnected(status.PublishAsync);
            if (usms is not null)
            {
                gate.OnConnected(usms.RepublishAsync);
            }

            if (tracker is not null)
            {
                gate.OnConnected(tracker.FlushAsync);
                // Phiên bền giữ cả đăng ký cũ (tuyến hoặc trạm trước đó): chỉ nhận lệnh gửi đúng tuyến và trạm hiện tại.
                gate.OnMessage(topic => UsmsTopics.TryParse(topic, out var a) && a.Kind == UsmsTopicKind.Command
                                        && a.Gateway == gate.LineId && a.Station == gate.StationCode,
                    (_, payload, ct) => tracker.OnCommandAsync(payload, ct));
            }

            gate.OnMessage(topic => topic.StartsWith("ts/", StringComparison.Ordinal), legacy.OnDownlinkAsync);
            logger.LogInformation("[MqttPart] contract {Mode}, boot {Boot}, code table v{CodeTable}",
                Options(sp).ContractMode, boot, CodeTable.Default.Version);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
