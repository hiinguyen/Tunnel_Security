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
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using System.Text;

// Dịch vụ Windows khởi động ở C:\Windows\System32, nên cấu hình và dữ liệu phải tính từ thư mục cài đặt.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null
});
builder.Services.AddWindowsService(options => options.ServiceName = "TunnelSecurityBackend");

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

        // Browser WebSockets (SignalR, camera viewers) can't set an Authorization header, so accept
        // the access token via query string on those paths only.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) &&
                    (path.StartsWithSegments("/hubs/sensors") || path.StartsWithSegments(CameraAccess.PathPrefix)))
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
// App starts fine while the database is down: ReadingWriter keeps readings in memory and stores them when it is back.
if (builder.Configuration.GetValue<bool>("TimeSeries:Enabled"))
{
    var tsConnStr = builder.Configuration.GetConnectionString("TimeSeries")
        ?? throw new InvalidOperationException("ConnectionStrings:TimeSeries is not configured (or set TimeSeries:Enabled to false).");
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

builder.Services.Configure<CameraOptions>(builder.Configuration.GetSection(CameraOptions.Section));
builder.Services.AddSingleton<CameraAccess>();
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
            await scope.ServiceProvider.GetRequiredService<TimeSeriesSchema>().EnsureReadyAsync(ts);
        }
        catch (Exception ex)
        {
            logger.LogWarning("[Startup] TimescaleDB initialization failed: {Msg}; " +
                              "readings are kept in memory until the database is back", ex.Message);
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    StartupSecrets.Validate(
        app.Services.GetRequiredService<IOptions<MqttOptions>>().Value,
        app.Services.GetRequiredService<IOptions<CameraOptions>>().Value,
        jwtSecret,
        app.Configuration["Auth:BootstrapAdminPassword"]);
}

// Auth — seed standard roles/permissions and bootstrap the initial admin user
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (useSqlite)
    {
        // SQLite không dùng migration của SQL Server; tạo schema trực tiếp từ model ở lần chạy đầu.
        await db.Database.EnsureCreatedAsync();
        await SqliteSchemaUpgrader.UpgradeAsync(db, scope.ServiceProvider.GetRequiredService<ILogger<Program>>());
    }
    else if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
    {
        await db.Database.MigrateAsync();
    }
    else if ((await db.Database.GetPendingMigrationsAsync()).ToList() is { Count: > 0 } pending)
    {
        throw new InvalidOperationException(
            $"Database schema is out of date, pending migrations: {string.Join(", ", pending)}. " +
            "Run 'dotnet ef database update' in BackendV2, or start once with Database:AutoMigrate=true");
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
