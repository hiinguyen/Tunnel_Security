using System.Collections.Concurrent;
using System.Threading.Channels;
using BackendV2.Data;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway.Realtime;
using BackendV2.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Provisioning;

/// <summary>Nơi cửa vào giao yêu cầu gia nhập và <c>reg_rev</c> Gateway báo.</summary>
public interface IRegistrySink
{
    void OnJoin(int gateway, UsmsJoinMessage join, DateTimeOffset receivedAt);

    void OnReportedRevision(int gateway, long revision, DateTimeOffset receivedAt);
}

/// <summary>
/// Danh sách đã duyệt của từng tuyến (B9, phần Station). Một luồng duy nhất ghi yêu cầu gia nhập, đăng <c>registry</c> và ghi nhận
/// <c>reg_rev</c>; mọi lần đọc rồi ghi quyết định nằm trong khóa của <see cref="NodeAllocator"/> chung với thao tác của người duyệt,
/// nên <c>rev</c> luôn tăng và không bao giờ đăng hai bản khác nội dung cùng <c>rev</c>.
/// Thay đổi trong cùng <see cref="CoalesceWindow"/> gộp vào một bản; thu hồi thì đăng ngay. Đăng lại khi khởi động, khi nối lại
/// broker mà còn bản chưa gửi, và thử lại khi lỗi.
/// </summary>
public sealed class RegistryPublisher : BackgroundService, IRegistrySink
{
    public static readonly TimeSpan CoalesceWindow = TimeSpan.FromSeconds(1);

    /// <summary>Số thiết bị chưa ai quyết tối đa trên một tuyến, để một Gateway lỗi không làm đầy CSDL.</summary>
    public const int MaxUndecidedPerLine = 256;

    /// <summary>Yêu cầu chưa ai quyết và im lặng lâu hơn mức này nhường chỗ khi tuyến đầy; thiết bị thật còn đó sẽ xin lại.</summary>
    public static readonly TimeSpan UndecidedExpiry = TimeSpan.FromHours(1);

    private const int InboxCapacity = 1_000;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NodeAllocator _allocator;
    private readonly IMqttPublisher _publisher;
    private readonly TopologyCache _topology;
    private readonly RealtimeNotifier _notifier;
    private readonly string _station;
    private readonly TimeProvider _time;
    private readonly ILogger<RegistryPublisher> _logger;
    private readonly ConcurrentDictionary<int, DateTimeOffset> _due = new();
    private readonly ConcurrentDictionary<int, long> _lastReported = new();
    private readonly Channel<Func<CancellationToken, Task>> _inbox;

    public RegistryPublisher(
        IServiceScopeFactory scopeFactory, NodeAllocator allocator, IMqttPublisher publisher, TopologyCache topology, RealtimeNotifier notifier,
        IOptions<StationOptions> station, TimeProvider time, ILogger<RegistryPublisher> logger)
    {
        _scopeFactory = scopeFactory;
        _allocator = allocator;
        _publisher = publisher;
        _topology = topology;
        _notifier = notifier;
        _station = station.Value.Id;
        _time = time;
        _logger = logger;
        _inbox = Channel.CreateBounded<Func<CancellationToken, Task>>(
            new BoundedChannelOptions(InboxCapacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    }

    // ---- tín hiệu vào, không chặn ----

    /// <summary>Danh sách của tuyến vừa đổi trong CSDL.</summary>
    public void RequestPublish(int lineId, bool immediately)
    {
        var due = _time.GetUtcNow() + (immediately ? TimeSpan.Zero : CoalesceWindow);
        _due.AddOrUpdate(lineId, due, (_, current) => current < due ? current : due);
        Post(_ => Task.CompletedTask);
    }

    /// <summary>
    /// Vừa nối broker: đăng lại danh sách của mọi tuyến đã từng có. Bản giữ lại ở broker có thể đã mất, và Gateway bỏ qua bản có
    /// <c>rev</c> không mới nên đăng thừa vô hại.
    /// </summary>
    public Task OnBrokerConnectedAsync(CancellationToken ct)
    {
        Post(RequestAllAsync);
        return Task.CompletedTask;
    }

    public void OnJoin(int gateway, UsmsJoinMessage join, DateTimeOffset receivedAt) =>
        Post(ct => StoreJoinAsync(gateway, join, receivedAt, ct));

    public void OnReportedRevision(int gateway, long revision, DateTimeOffset receivedAt)
    {
        // status đến định kỳ; chỉ chạm CSDL khi số đổi.
        if (revision is < 0 or > NodeRegistry.MaxRevision || (_lastReported.TryGetValue(gateway, out var last) && last == revision))
        {
            return;
        }

        Post(async ct =>
        {
            await StoreReportedAsync(gateway, revision, receivedAt, ct);
            _lastReported[gateway] = revision;
        });
    }

    private void Post(Func<CancellationToken, Task> work) => _inbox.Writer.TryWrite(work);

    // ---- vòng xử lý ----

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await WaitForWorkAsync(stoppingToken);
                while (_inbox.Reader.TryRead(out var work))
                {
                    await RunSafelyAsync(work, stoppingToken);
                }

                await PublishDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private async Task WaitForWorkAsync(CancellationToken ct)
    {
        if (_due.IsEmpty)
        {
            await _inbox.Reader.WaitToReadAsync(ct);
            return;
        }

        var wait = _due.Values.Min() - _time.GetUtcNow();
        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        using var wake = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await Task.WhenAny(_inbox.Reader.WaitToReadAsync(wake.Token).AsTask(), Task.Delay(wait, _time, wake.Token));
        await wake.CancelAsync();
        ct.ThrowIfCancellationRequested();
    }

    private async Task RunSafelyAsync(Func<CancellationToken, Task> work, CancellationToken ct)
    {
        try
        {
            await work(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Yêu cầu gia nhập được Gateway gửi lại, reg_rev có trong status kế tiếp: bỏ qua lần này là an toàn.
            _logger.LogError("[Registry] Work item failed: {Message}", ex.GetBaseException().Message);
        }
    }

    private async Task PublishDueAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        foreach (var (lineId, due) in _due.Where(d => d.Value <= now).ToList())
        {
            _due.TryRemove(new KeyValuePair<int, DateTimeOffset>(lineId, due));
            try
            {
                await PublishLineAsync(lineId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("[Registry] L{Line}: not published, retry in {Delay}s: {Message}",
                    lineId, RetryDelay.TotalSeconds, ex.GetBaseException().Message);
                _due.TryAdd(lineId, now + RetryDelay);
            }
        }
    }

    private async Task RequestAllAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var lines = await db.NodeRegistrations.Where(r => r.Decision != RegistrationDecision.None)
            .Select(r => r.LineId)
            .Union(db.LineRegistries.Where(l => l.Rev > 0).Select(l => l.LineId))
            .ToListAsync(ct);
        foreach (var lineId in lines)
        {
            _due[lineId] = _time.GetUtcNow();
        }
    }

    private async Task PublishLineAsync(int lineId, CancellationToken ct)
    {
        if (!_topology.IsActiveLine(lineId))
        {
            return;
        }

        if (await PrepareAsync(lineId, ct) is not { } message)
        {
            return;
        }

        await _publisher.PublishAsync(
            UsmsTopics.Registry(_station, lineId), UsmsJson.Serialize(message), MqttQos.AtLeastOnce, retain: true, ct);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var changed = await db.LineRegistries.Where(l => l.LineId == lineId && l.SentRev < message.Revision)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.SentRev, message.Revision), ct);
        if (changed > 0)
        {
            await _notifier.BroadcastAsync(RealtimeNotifier.RegistryChanged, new { lineId, rev = message.Revision });
        }

        _logger.LogInformation("[Registry] L{Line}: published rev {Rev} with {Count} item(s)", lineId, message.Revision, message.Items.Count);
    }

    /// <summary>Cấp <c>rev</c> cho các quyết định mới và dựng bản tin; null khi tuyến chưa có gì để đăng hoặc đang chờ đối chiếu.</summary>
    private async Task<UsmsRegistryMessage?> PrepareAsync(int lineId, CancellationToken ct)
    {
        using var allocation = await _allocator.LockAsync(ct);
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var line = await LoadLineAsync(db, lineId, ct);
        if (line.NeedsReconcile)
        {
            _logger.LogWarning("[Registry] L{Line}: waiting for an administrator to confirm the list, not published", lineId);
            return null;
        }

        var decided = await db.NodeRegistrations
            .Where(r => r.LineId == lineId && r.Decision != RegistrationDecision.None).ToListAsync(ct);
        var unpublished = decided.Where(r => r.DecisionRev is null).ToList();
        if (unpublished.Count > 0)
        {
            // Lưu rev trước khi đăng: chết giữa chừng thì lần sau đăng lại đúng nội dung đó với đúng rev đó.
            line.Rev = NodeRegistry.NextRevision(line);
            unpublished.ForEach(r => r.DecisionRev = line.Rev);
            await db.SaveChangesAsync(ct);
        }

        return line.Rev == 0 ? null : NodeRegistry.BuildMessage(line.Rev, decided, _time.GetUtcNow());
    }

    // ---- join và reg_rev ----

    private async Task StoreJoinAsync(int lineId, UsmsJoinMessage join, DateTimeOffset receivedAt, CancellationToken ct)
    {
        var nhUid = string.IsNullOrEmpty(join.NhUid) ? null : join.NhUid;
        if (!NodeRegistry.IsValidUid(join.PiUid) || (nhUid is not null && !NodeRegistry.IsValidUid(nhUid)))
        {
            _logger.LogWarning("[Registry] L{Line}: join request with an invalid hardware id, ignored", lineId);
            return;
        }

        using var allocation = await _allocator.LockAsync(ct);
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var registration = await db.NodeRegistrations.FirstOrDefaultAsync(r => r.LineId == lineId && r.PiUid == join.PiUid, ct);
        if (registration is null)
        {
            if (!await HasRoomAsync(db, lineId, receivedAt, ct))
            {
                _logger.LogWarning("[Registry] L{Line}: {Max} undecided devices already, join request dropped", lineId, MaxUndecidedPerLine);
                return;
            }

            registration = new NodeRegistration { LineId = lineId, PiUid = join.PiUid, FirstHelloAt = FirstHello(join, receivedAt) };
            db.NodeRegistrations.Add(registration);
        }

        var wasAwaiting = registration.IsAwaitingDecision;
        registration.IsAwaitingDecision = NodeRegistry.NeedsDecision(registration, nhUid);
        registration.RequestedNhUid = nhUid;
        registration.JoinReason = join.Reason;
        registration.PreviousNode = join.PreviousNode;
        registration.Ip = join.Ip is { Length: <= 64 } ? join.Ip : null;
        registration.HelloCount = join.HelloCount;
        registration.LastRequestAt = receivedAt;
        await db.SaveChangesAsync(ct);

        if (registration.IsAwaitingDecision && !wasAwaiting)
        {
            _logger.LogInformation("[Registry] L{Line}: device {PiUid} is waiting for approval (reason {Reason})", lineId, join.PiUid, join.Reason);
            await _notifier.BroadcastAsync(RealtimeNotifier.JoinRequested, new { registration.Id, lineId, piUid = join.PiUid, reason = join.Reason });
        }
    }

    private static async Task<bool> HasRoomAsync(AppDbContext db, int lineId, DateTimeOffset now, CancellationToken ct)
    {
        var undecided = db.NodeRegistrations.Where(r => r.LineId == lineId && r.Decision == RegistrationDecision.None);
        if (await undecided.CountAsync(ct) < MaxUndecidedPerLine)
        {
            return true;
        }

        var cutoff = now - UndecidedExpiry;
        return await undecided.Where(r => r.LastRequestAt < cutoff).ExecuteDeleteAsync(ct) > 0;
    }

    private static DateTimeOffset FirstHello(UsmsJoinMessage join, DateTimeOffset receivedAt) =>
        join.FirstHello > 0 && join.FirstHello <= UsmsJson.ToMillis(receivedAt) ? UsmsJson.FromMillis(join.FirstHello) : receivedAt;

    private async Task StoreReportedAsync(int lineId, long revision, DateTimeOffset receivedAt, CancellationToken ct)
    {
        using var allocation = await _allocator.LockAsync(ct);
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var line = await LoadLineAsync(db, lineId, ct);
        line.ReportedRev = revision;
        line.ReportedAt = receivedAt;
        if (revision > line.Rev && !line.NeedsReconcile)
        {
            line.NeedsReconcile = true;
            _logger.LogError(
                "[Registry] L{Line}: gateway runs rev {Reported} but this station only issued {Issued} (database restored?); publishing is on hold until an administrator confirms the list",
                lineId, revision, line.Rev);
        }

        await db.SaveChangesAsync(ct);
        await _notifier.BroadcastAsync(RealtimeNotifier.RegistryChanged, new { lineId, rev = line.Rev, reportedRev = revision, line.NeedsReconcile });
    }

    private static async Task<LineRegistry> LoadLineAsync(AppDbContext db, int lineId, CancellationToken ct)
    {
        if (await db.LineRegistries.FirstOrDefaultAsync(l => l.LineId == lineId, ct) is { } line)
        {
            return line;
        }

        var created = new LineRegistry { LineId = lineId };
        db.LineRegistries.Add(created);
        return created;
    }
}
