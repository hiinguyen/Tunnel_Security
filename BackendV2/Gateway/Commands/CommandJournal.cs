using System.Text.Json.Nodes;
using System.Threading.Channels;
using BackendV2.Data;
using BackendV2.Models;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Gateway.Commands;

/// <summary>Sổ lệnh bền của <see cref="CommandService"/>.</summary>
public interface ICommandJournal
{
    /// <summary>Lưu lệnh trước khi đăng (mức "Đã lưu"). Ném lỗi nếu không lưu được; khi đó lệnh không được đăng.</summary>
    Task CreateAsync(CommandSnapshot command, JsonObject? args, CancellationToken ct);

    /// <summary>Xếp hàng ghi tiến trình mới của lệnh; không chặn và không ném lỗi.</summary>
    void Update(CommandSnapshot command);

    Task<CommandSnapshot?> FindAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// Sổ lệnh trong <see cref="AppDbContext"/>. Lúc khởi động, lệnh lần chạy trước chưa có kết cục thành "chưa rõ"
/// (Phụ lục A Mục 8): không ai còn theo dõi chúng, và Station không bao giờ tự gửi lại.
/// </summary>
public sealed class CommandJournal(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<CommandJournal> logger)
    : BackgroundService, ICommandJournal
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShutdownDrainTimeout = TimeSpan.FromSeconds(5);

    private readonly Channel<CommandSnapshot> _updates =
        Channel.CreateUnbounded<CommandSnapshot>(new UnboundedChannelOptions { SingleReader = true });

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await CloseInterruptedAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    /// <summary>Ghi nốt ở đây chứ không ở vòng nền: dừng quá sớm thì vòng nền có thể chưa từng được chạy.</summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (ExecuteTask is null or { IsCompleted: true })
        {
            await DrainAsync();
        }
    }

    public async Task CreateAsync(CommandSnapshot command, JsonObject? args, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var record = new CommandRecord
        {
            Id = command.Id,
            LineId = command.Line,
            Node = command.Node,
            Op = command.Op,
            Kind = command.Kind,
            ArgsJson = args?.ToJsonString(),
            CreatedAt = command.CreatedAt,
            Until = command.Until
        };
        Apply(record, command);
        db.Commands.Add(record);
        await db.SaveChangesAsync(ct);
    }

    public void Update(CommandSnapshot command) => _updates.Writer.TryWrite(command);

    public async Task<CommandSnapshot?> FindAsync(Guid id, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Commands.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) is { } record ? ToSnapshot(record) : null;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (await _updates.Reader.WaitToReadAsync(stoppingToken))
        {
            while (_updates.Reader.TryPeek(out var command))
            {
                await StoreWithRetryAsync(command, stoppingToken);
                _updates.Reader.TryRead(out _);
            }
        }
    }

    private async Task StoreWithRetryAsync(CommandSnapshot command, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                await StoreAsync(command, ct);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("[Command] {Id}: could not store outcome {Stage}, retry in {Delay}s: {Message}",
                    command.Id, command.Stage, RetryDelay.TotalSeconds, ex.GetBaseException().Message);
                await Task.Delay(RetryDelay, time, ct);
            }
        }
    }

    private async Task DrainAsync()
    {
        using var timeout = new CancellationTokenSource(ShutdownDrainTimeout);
        try
        {
            while (_updates.Reader.TryRead(out var command))
            {
                await StoreAsync(command, timeout.Token);
            }
        }
        catch (Exception ex)
        {
            // Bản ghi còn dang dở sẽ thành "chưa rõ" ở lần khởi động sau, không bao giờ thành kết cục sai.
            logger.LogError("[Command] Could not store outcomes on shutdown: {Message}", ex.GetBaseException().Message);
        }
    }

    private async Task StoreAsync(CommandSnapshot command, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Commands.FirstOrDefaultAsync(c => c.Id == command.Id, ct) is not { FinishedAt: null } record)
        {
            return;
        }

        Apply(record, command);
        await db.SaveChangesAsync(ct);
    }

    private async Task CloseInterruptedAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = time.GetUtcNow();
        var closed = await db.Commands.Where(c => c.FinishedAt == null).ExecuteUpdateAsync(s => s
            .SetProperty(c => c.Stage, CommandStage.Unknown)
            .SetProperty(c => c.Reason, CommandService.ReasonStationRestarted)
            .SetProperty(c => c.FinishedAt, now), ct);
        if (closed > 0)
        {
            logger.LogWarning("[Command] {Count} command(s) were pending when the station stopped, outcome unknown", closed);
        }
    }

    private static void Apply(CommandRecord record, CommandSnapshot command)
    {
        record.Stage = command.Stage;
        record.GatewayState = command.GatewayState;
        record.Attempts = command.Attempts;
        record.Code = command.Code;
        record.Reason = command.Reason is { Length: > MaxReason } reason ? reason[..MaxReason] : command.Reason;
        record.ResultJson = command.Result?.ToJsonString();
        record.FinishedAt = command.FinishedAt;
    }

    private static CommandSnapshot ToSnapshot(CommandRecord r) => new(
        r.Id, r.LineId, (ushort)r.Node, r.Op, r.Kind, r.Stage, r.GatewayState, r.Attempts, r.Code, r.Reason,
        r.ResultJson is null ? null : JsonNode.Parse(r.ResultJson), r.CreatedAt, r.Until, r.FinishedAt);

    private const int MaxReason = 256;
}
