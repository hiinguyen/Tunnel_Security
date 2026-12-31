using LineGateway.Gi;
using LineGateway.LineComms;
using LineGateway.MqttPart;
using LineGateway.Video;

namespace LineGateway;

public static class LineGatewayServiceCollectionExtensions
{
    /// <summary>
    /// Ba lớp trên Pi Gateway (Kế hoạch refactor Mục 2.1): truyền thông tuyến (GSAN LAN) - GI - phần MQTT.
    /// Video (demo) không đi qua phần MQTT: chỉ đọc danh bạ Node đã gắn (IBoundNodeDirectory) và tuyến đã cấp.
    /// Tách thành tiến trình riêng (LineVideoBridge, B12) còn chờ cách lấy danh bạ ngoài tiến trình.
    /// Dùng chung cho Program.cs và test đầu cuối để hai bên không lệch cách dựng.
    /// </summary>
    public static IServiceCollection AddLineGateway(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LineGatewayOptions>(configuration.GetSection(LineGatewayOptions.Section));
        services.AddSingleton(TimeProvider.System);

        // Truyền thông tuyến.
        services.AddSingleton<NodeSessionTable>();
        services.AddSingleton<IBoundNodeDirectory>(sp => sp.GetRequiredService<NodeSessionTable>());
        services.AddSingleton<LineCommsService>(sp => new LineCommsService(
            sp.GetRequiredService<NodeSessionTable>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<LineCommsService>>()));
        services.AddSingleton<IGatewayInterface>(sp => sp.GetRequiredService<LineCommsService>());
        services.AddSingleton<IGiSink>(sp => sp.GetRequiredService<LineCommsService>());
        services.AddHostedService<GsanServer>();

        // Phần MQTT.
        services.AddMqttPart();

        // Video (demo).
        services.AddSingleton<ICameraSink, CameraForwarderPool>();
        services.AddHostedService<VideoReceiver>();
        services.AddHostedService<MetaReceiver>();
        return services;
    }
}
