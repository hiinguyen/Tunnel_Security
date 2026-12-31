using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace BackendV2.Clips;

public static class ClipServiceCollectionExtensions
{
    private const string SettingsFileName = "settings.json";

    /// <summary>Đăng ký chức năng ghi clip tự động; cần <see cref="Services.CameraRelayRegistry"/> và AppDbContext đã được đăng ký.</summary>
    public static IServiceCollection AddClipCapture(this IServiceCollection services, IConfiguration configuration, string contentRoot)
    {
        services.Configure<ClipOptions>(configuration.GetSection(ClipOptions.Section));
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton(sp =>
        {
            var folder = sp.GetRequiredService<IOptions<ClipOptions>>().Value.Folder;
            return new ClipLibrary(Path.IsPathRooted(folder) ? folder : Path.Combine(contentRoot, folder));
        });
        services.AddSingleton(sp => new ClipSettingsStore(
            Path.Combine(sp.GetRequiredService<ClipLibrary>().Root, SettingsFileName),
            sp.GetRequiredService<ILogger<ClipSettingsStore>>()));
        services.AddSingleton<ClipCaptureService>();
        services.AddHostedService(sp => sp.GetRequiredService<ClipCaptureService>());

        return services;
    }
}
