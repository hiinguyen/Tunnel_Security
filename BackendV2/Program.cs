using BackendV2.Data;
using Microsoft.EntityFrameworkCore;
using BackendV2.Hubs;
using BackendV2.Services;
using BackendV2.Middlewares;
using BackendV2.Auth;
using BackendV2.Clips;
using BackendV2.Gateway;
using BackendV2.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddSignalR();

// Database:Provider = SqlServer (mặc định, môi trường dev) | Sqlite (bản cài máy đơn, không cần cài CSDL).
var useSqlite = string.Equals(builder.Configuration["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (useSqlite) options.UseSqlite(connectionString);
    else options.UseSqlServer(connectionString);
});

// ── Auth (JWT bearer + roles/permissions) ─────────────────────────────────────
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<LoginSecuritySettings>(builder.Configuration.GetSection("LoginSecurity"));

var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };

        // SignalR WebSocket connections can't set an Authorization header, so accept
        // the access token via query string for the hub path.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs/sensors"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization(options => options.AddGatewayPolicies());

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<IAuthService, AuthService>();

// ── TimescaleDB / PostgreSQL (time-series Readings) ───────────────────────────
// Enabled by TimeSeries:Enabled flag. App starts fine without TimescaleDB running;
// Reading writes gracefully degrade.
if (builder.Configuration.GetValue<bool>("TimeSeries:Enabled"))
{
    var tsConnStr = builder.Configuration.GetConnectionString("TimeSeries")!;
    builder.Services.AddDbContext<TimeSeriesDbContext>(options =>
    {
        if (useSqlite) options.UseSqlite(tsConnStr);
        else options.UseNpgsql(tsConnStr);
    });
}

// Khóa Data Protection mã hóa khóa bí mật của thiết bị trong CSDL; mất thư mục này là mất khả năng xác thực node.
var keysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "keys");
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("TunnelSecurity.BackendV2")
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
if (OperatingSystem.IsWindows())
{
    // PC trạm chạy Windows: mã hóa chính các khóa này bằng DPAPI của máy, file khóa bị sao chép đi nơi khác cũng vô dụng.
    dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
}

builder.Services.AddGateway(builder.Configuration);

builder.Services.AddSingleton<CameraRelayRegistry>();
builder.Services.AddClipCapture(builder.Configuration, builder.Environment.ContentRootPath);

var app = builder.Build();

// TimescaleDB — EnsureCreated + hypertable init (best-effort; app still starts if Postgres is down)
using (var scope = app.Services.CreateScope())
{
    var ts = scope.ServiceProvider.GetService<TimeSeriesDbContext>();
    if (ts != null)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        try
        {
            await TimescaleInitializer.InitializeAsync(ts, logger);
        }
        catch (Exception ex)
        {
            logger.LogWarning("[Startup] TimescaleDB initialization failed: {Msg} — " +
                              "time-series writes will be skipped", ex.Message);
        }
    }
}

// Môi trường thật không được chạy với mật khẩu MQTT mặc định của docker-compose/appsettings.Development.
if (!app.Environment.IsDevelopment())
{
    var mqtt = app.Services.GetRequiredService<IOptions<MqttOptions>>().Value;
    static bool IsWeak(string? secret) => string.IsNullOrEmpty(secret) || secret.Length < 12 || secret.StartsWith("dev-", StringComparison.Ordinal);
    if (mqtt.DynamicSecurity.Enabled && (IsWeak(mqtt.Password) || IsWeak(mqtt.DynamicSecurity.ProvisioningPassword)))
    {
        throw new InvalidOperationException(
            "Mqtt:Password and Mqtt:DynamicSecurity:ProvisioningPassword must be set to strong (12+ chars, non-default) values outside Development");
    }
}

// Auth — seed standard roles/permissions and bootstrap the initial admin user
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (useSqlite)
    {
        // SQLite không dùng migration của SQL Server; tạo schema trực tiếp từ model ở lần chạy đầu.
        await db.Database.EnsureCreatedAsync();
    }
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    await AuthSeeder.SeedAsync(db, passwordHasher, app.Configuration);
    await TopologySeeder.SeedAsync(db);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.UseStaticFiles();
app.UseWebSockets();
app.UseMiddleware<CameraIngestMiddleware>();
app.UseMiddleware<CameraViewMiddleware>();

app.MapControllers();

app.MapHub<SensorHub>("/hubs/sensors");

app.Run();
