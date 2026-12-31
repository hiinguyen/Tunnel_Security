using AlertInjector;

using System.Text.Json;

// Dialog nho phat canh bao gia cho NodePublisherSim. Cong dieu khien lay theo thu tu: bien SIM_CONTROL_PORT,
// cong launcher Tunnel Security dang dung (%ProgramData%\TunnelSecurity\runtime.json), roi mac dinh 5199.
ApplicationConfiguration.Initialize();
var port = Environment.GetEnvironmentVariable("SIM_CONTROL_PORT") is { Length: > 0 } p ? p : LauncherPort() ?? "5199";
Application.Run(new MainForm(new SimClient(new Uri($"http://127.0.0.1:{port}/"))));

// Launcher co the doi cong khi Windows cam 5199 (dai cong Hyper-V/WSL giu rieng), nen doc cong thuc te no ghi lai.
static string? LauncherPort()
{
    var path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TunnelSecurity", "runtime.json");
    try
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.TryGetProperty("SimControlPort", out var value) && value.TryGetInt32(out var number) && number > 0
            ? number.ToString()
            : null;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        return null;
    }
}
