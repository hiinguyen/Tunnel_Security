using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Mqtt;
using Microsoft.Extensions.Options;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Commands;

/// <summary>Nhận <c>cmd/state</c> do Gateway đăng (cửa vào Phần 1 chuyển tới đây).</summary>
public interface ICommandStateSink
{
    void OnCommandState(int gateway, UsmsCommandStateMessage state);
}

/// <summary>
/// Tiến trình một lệnh ở Station: Đã lưu, Đã gửi (broker đã nhận bản đăng), rồi đúng một trong ba kết cục
/// (Phụ lục A Mục 8): <see cref="Succeeded"/>, <see cref="NotExecuted"/> (chắc chắn chưa làm), <see cref="Unknown"/> (chưa rõ).
/// </summary>
public enum CommandStage
{
    Saved,
    Sent,
    Succeeded,
    NotExecuted,
    Unknown
}

/// <param name="GatewayState">Trạng thái cuối do Gateway báo (<c>DONE</c>, <c>FAILED</c>...); null nếu Station tự kết luận.</param>
/// <param name="Reason">Lý do do Gateway báo (<c>NOT_APPROVED</c>...) hoặc do Station tự đặt (<see cref="CommandService.ReasonGatewayOffline"/>...).</param>
public sealed record CommandSnapshot(
    Guid Id, int Line, ushort Node, string Op, string Kind, CommandStage Stage, string? GatewayState, int Attempts, int? Code,
    string? Reason, JsonNode? Result, DateTimeOffset CreatedAt, DateTimeOffset Until, DateTimeOffset? FinishedAt)
{
    public bool IsFinal => Stage is CommandStage.Succeeded or CommandStage.NotExecuted or CommandStage.Unknown;
}

/// <summary>Lệnh đã đăng; <see cref="Completion"/> hoàn tất khi lệnh có kết cục (chậm nhất lúc <c>until</c> + 10 s).</summary>
public sealed record CommandTicket(Guid Id, Task<CommandSnapshot> Completion);

/// <summary>
/// Lệnh xuống Gateway theo hợp đồng v1.0 (B8, phần Station), thay <see cref="CommandDispatcher"/> khi <c>Contract:Mode = V1</c>.
/// Quy tắc (Tệp 00 Mục 5.1, Phụ lục A Mục 8): Station cấp <c>id</c> UUID và <c>until</c> (tối đa 110 s), chỉ kiểm Gateway đang
/// kết nối và còn hạn rồi đăng ĐÚNG MỘT bản <c>cmd</c> (QoS 1, không giữ lại, hạn sống bằng thời gian còn lại), KHÔNG BAO GIỜ
/// đăng lại cùng <c>id</c> và không tự gửi lại. Kết cục theo <c>cmd/state</c>; quá <c>until</c> + 10 s mà chưa có trạng thái cuối
/// thì "chưa rõ". Bản <c>late</c> không bao giờ đổi kết cục đã quyết.
/// Lệnh được lưu vào <see cref="ICommandJournal"/> trước khi đăng, không lưu được thì không đăng. Lệnh đang chờ được theo dõi trong
/// bộ nhớ; Station khởi động lại thì sổ lệnh chuyển lệnh dở thành "chưa rõ". Lệnh đã xong giữ khoảng 10 phút trong bộ nhớ,
/// sau đó <see cref="FindAsync"/> đọc từ sổ lệnh.
/// </summary>
public sealed class CommandService : ICommandStateSink
{
    public const string ReasonGatewayOffline = "GATEWAY_OFFLINE";
    public const string ReasonBrokerUnavailable = "BROKER_UNAVAILABLE";
    public const string ReasonPublishFailed = "PUBLISH_FAILED";
    public const string ReasonNoFinalState = "NO_FINAL_STATE";
    public const string ReasonExpired = "EXPIRED";
    public const string ReasonStoreUnavailable = "STORE_UNAVAILABLE";
    public const string ReasonStationRestarted = "STATION_RESTARTED";

    /// <summary>Chờ thêm sau <c>until</c> cho trạng thái cuối của Gateway (Phụ lục A Mục 8) trước khi kết luận "chưa rõ".</summary>
    public static readonly TimeSpan FinalStateGrace = TimeSpan.FromSeconds(10);

    /// <summary>Thời gian giữ lệnh đã có kết cục để tra cứu.</summary>
    public static readonly TimeSpan FinishedRetention = TimeSpan.FromMinutes(10);

    private const int MaxTracked = 10_000;

    private readonly IMqttPublisher _publisher;
    private readonly IGatewayHealth _health;
    private readonly ICommandJournal _journal;
    private readonly GatewayOptions _options;
    private readonly string _station;
    private readonly TimeProvider _time;
    private readonly ILogger<CommandService> _logger;
    private readonly ConcurrentDictionary<Guid, Tracked> _commands = new();

    public CommandService(
        IMqttPublisher publisher,
        IGatewayHealth health,
        ICommandJournal journal,
        IOptions<GatewayOptions> options,
        IOptions<StationOptions> station,
        TimeProvider time,
        ILogger<CommandService> logger)
    {
        _publisher = publisher;
        _health = health;
        _journal = journal;
        _options = options.Value;
        _station = station.Value.Id;
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// Tạo lệnh và đăng một lần. Không ném lỗi cho các trường hợp "chắc chắn chưa làm" (Gateway không online, broker mất, op lạ):
    /// chúng thành kết cục <see cref="CommandStage.NotExecuted"/> đã hoàn tất, vẫn có <c>id</c> để tra cứu.
    /// </summary>
    public async Task<CommandTicket> SendAsync(
        int line, ushort node, string op, string kind, JsonObject? args, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        Prune(now);

        var ttl = TimeSpan.FromSeconds(EffectiveTtlSeconds());
        var command = new Tracked(Guid.NewGuid(), line, node, op, kind, now, now + ttl, _time, _journal.Update);
        _commands[command.Id] = command;

        if (!CodeTable.Default.TryGetCommand(op, out var code))
        {
            command.Decide(CommandStage.NotExecuted, null, UsmsReasons.BadCommand, null, null, now);
        }
        else if (!_health.IsGatewayOnline(line))
        {
            command.Decide(CommandStage.NotExecuted, null, ReasonGatewayOffline, null, null, now);
        }

        if (!await TryRecordAsync(command, args, ct) || command.Snapshot().IsFinal)
        {
            return command.Ticket;
        }

        // Hẹn giờ "chưa rõ" trước khi đăng: đăng treo cũng không làm lệnh chờ mãi.
        command.StartWatchdog(until => until + FinalStateGrace, OnWatchdog);

        var message = new UsmsCommandMessage
        {
            Ts = UsmsJson.ToMillis(now),
            Id = command.Id,
            Node = node,
            Block = code!.Block,
            Kind = kind,
            Op = op,
            Args = args,
            Until = UsmsJson.ToMillis(command.Until)
        };

        try
        {
            if (_time.GetUtcNow() >= command.Until)
            {
                command.Decide(CommandStage.NotExecuted, null, ReasonExpired, null, null, _time.GetUtcNow());
                return command.Ticket;
            }

            await _publisher.PublishAsync(
                UsmsTopics.Command(_station, line), UsmsJson.Serialize(message), MqttQos.AtLeastOnce, retain: false, ct,
                expiry: command.Until - _time.GetUtcNow());
            command.MarkSent();
        }
        catch (InvalidOperationException ex)
        {
            // Publisher ném khi đang mất kết nối: bản tin chưa rời Station, chắc chắn chưa làm.
            _logger.LogWarning("[Command] {Id}: not published, broker unavailable: {Message}", command.Id, ex.Message);
            command.Decide(CommandStage.NotExecuted, null, ReasonBrokerUnavailable, null, null, _time.GetUtcNow());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Lỗi khi đang đăng: không biết bản tin đã tới broker hay chưa nên không dám nói "chưa làm"; không đăng lại.
            _logger.LogWarning("[Command] {Id}: publish failed mid-flight, outcome unknown: {Message}", command.Id, ex.Message);
            command.Decide(CommandStage.Unknown, null, ReasonPublishFailed, null, null, _time.GetUtcNow());
        }

        return command.Ticket;
    }

    /// <summary>Lưu lệnh trước khi đăng. False khi không lưu được: lệnh chắc chắn chưa làm vì không được đăng.</summary>
    private async Task<bool> TryRecordAsync(Tracked command, JsonObject? args, CancellationToken ct)
    {
        try
        {
            await _journal.CreateAsync(command.Snapshot(), args, ct);
            return true;
        }
        catch (OperationCanceledException)
        {
            _commands.TryRemove(command.Id, out _);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError("[Command] {Id}: could not be stored, not published: {Message}", command.Id, ex.GetBaseException().Message);
            command.Decide(CommandStage.NotExecuted, null, ReasonStoreUnavailable, null, null, _time.GetUtcNow());
            return false;
        }
    }

    /// <summary>Tra cứu một lệnh bất kỳ, kể cả lệnh cũ và lệnh của lần chạy trước.</summary>
    public async Task<CommandSnapshot?> FindAsync(Guid id, CancellationToken ct) => Get(id) ?? await _journal.FindAsync(id, ct);

    /// <summary>Tra cứu trong bộ nhớ (đang chờ hoặc đã xong trong ~10 phút gần đây).</summary>
    public CommandSnapshot? Get(Guid id)
    {
        Prune(_time.GetUtcNow());
        return _commands.TryGetValue(id, out var command) ? command.Snapshot() : null;
    }

    public void OnCommandState(int gateway, UsmsCommandStateMessage state)
    {
        if (!_commands.TryGetValue(state.Id, out var command))
        {
            // Lệnh của lần chạy trước của Station (đã mất khi khởi động lại), hoặc đã quá hạn lưu.
            _logger.LogDebug("[Command] cmd/state {State} for unknown id {Id}", state.State, state.Id);
            return;
        }

        if (command.Line != gateway)
        {
            _logger.LogWarning("[Command] {Id}: cmd/state from gateway {Gateway} but the command went to line {Line}, ignored",
                state.Id, gateway, command.Line);
            return;
        }

        if (state.State == UsmsCommandStates.Sent)
        {
            command.NoteGatewayAccepted(state.Attempts ?? 0);
            return;
        }

        var stage = Map(state.State, state.Attempts);
        if (stage is null)
        {
            _logger.LogWarning("[Command] {Id}: unrecognized cmd/state '{State}', ignored", state.Id, state.State);
            return;
        }

        if (state.Late)
        {
            // Bản muộn sau TIMEOUT: không bao giờ đổi kết cục (Phụ lục A Mục 8).
            _logger.LogInformation("[Command] {Id}: late {State} after outcome {Stage}, outcome unchanged", state.Id, state.State, command.Snapshot().Stage);
            return;
        }

        if (!command.Decide(stage.Value, state.State, state.Reason, state.Code, state.Result, _time.GetUtcNow(), state.Attempts ?? 0))
        {
            _logger.LogInformation("[Command] {Id}: {State} after outcome already decided, ignored", state.Id, state.State);
        }
    }

    /// <summary>
    /// Ánh xạ trạng thái cuối của Gateway sang ba kết cục; null nếu không phải trạng thái cuối. <c>EXPIRED</c> chỉ chắc chắn chưa làm
    /// khi Gateway nói rõ chưa giao lần nào (<paramref name="attempts"/> = 0).
    /// </summary>
    public static CommandStage? Map(string? gatewayState, int? attempts) => gatewayState switch
    {
        UsmsCommandStates.Done => CommandStage.Succeeded,
        UsmsCommandStates.Failed or UsmsCommandStates.Rejected or UsmsCommandStates.Unreachable => CommandStage.NotExecuted,
        UsmsCommandStates.Expired => attempts == 0 ? CommandStage.NotExecuted : CommandStage.Unknown,
        UsmsCommandStates.Timeout or UsmsCommandStates.Interrupted => CommandStage.Unknown,
        _ => null
    };

    private void OnWatchdog(Tracked command)
    {
        if (command.Decide(CommandStage.Unknown, null, ReasonNoFinalState, null, null, _time.GetUtcNow()))
        {
            _logger.LogWarning("[Command] {Id}: no final state by until + {Grace}s, outcome unknown (not resent)",
                command.Id, FinalStateGrace.TotalSeconds);
        }
    }

    private int EffectiveTtlSeconds() =>
        _options.CommandTtlSeconds <= 0
            ? GatewayOptions.DefaultCommandTtlSeconds
            : Math.Min(_options.CommandTtlSeconds, GatewayOptions.MaxCommandTtlSeconds);

    private void Prune(DateTimeOffset now)
    {
        foreach (var (id, command) in _commands)
        {
            if (command.FinishedBefore(now - FinishedRetention))
            {
                _commands.TryRemove(id, out _);
            }
        }

        // Chặn trên cho trường hợp bất thường (gọi API dồn dập): bỏ lệnh đã xong cũ nhất trước.
        if (_commands.Count > MaxTracked)
        {
            foreach (var id in _commands.Where(c => c.Value.Snapshot().IsFinal)
                         .OrderBy(c => c.Value.Snapshot().FinishedAt).Take(_commands.Count - MaxTracked).Select(c => c.Key).ToList())
            {
                _commands.TryRemove(id, out _);
            }
        }
    }

    /// <summary>Trạng thái đổi được của một lệnh; mọi thay đổi đi qua khoá riêng nên kết cục chỉ được quyết đúng một lần.</summary>
    private sealed class Tracked
    {
        private readonly object _gate = new();
        private readonly TaskCompletionSource<CommandSnapshot> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TimeProvider _time;
        private readonly Action<CommandSnapshot> _onChanged;
        private ITimer? _watchdog;
        private CommandStage _stage = CommandStage.Saved;
        private string? _gatewayState;
        private int _attempts;
        private int? _code;
        private string? _reason;
        private JsonNode? _result;
        private DateTimeOffset? _finishedAt;

        public Tracked(
            Guid id, int line, ushort node, string op, string kind, DateTimeOffset createdAt, DateTimeOffset until, TimeProvider time,
            Action<CommandSnapshot> onChanged)
        {
            Id = id;
            Line = line;
            Node = node;
            Op = op;
            Kind = kind;
            CreatedAt = createdAt;
            Until = until;
            _time = time;
            _onChanged = onChanged;
            Ticket = new CommandTicket(id, _done.Task);
        }

        public Guid Id { get; }
        public int Line { get; }
        public ushort Node { get; }
        public string Op { get; }
        public string Kind { get; }
        public DateTimeOffset CreatedAt { get; }
        public DateTimeOffset Until { get; }
        public CommandTicket Ticket { get; }

        public void StartWatchdog(Func<DateTimeOffset, DateTimeOffset> deadline, Action<Tracked> onFire)
        {
            var due = deadline(Until) - _time.GetUtcNow();
            lock (_gate)
            {
                if (_stage is CommandStage.Succeeded or CommandStage.NotExecuted or CommandStage.Unknown)
                {
                    return;
                }

                _watchdog = _time.CreateTimer(_ => onFire(this), null, due > TimeSpan.Zero ? due : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
            }
        }

        /// <summary>Broker đã nhận bản đăng. Nếu Gateway đã kịp báo kết cục thì giữ kết cục.</summary>
        public void MarkSent()
        {
            CommandSnapshot snapshot;
            lock (_gate)
            {
                if (_stage != CommandStage.Saved)
                {
                    return;
                }

                _stage = CommandStage.Sent;
                snapshot = BuildSnapshot();
            }

            _onChanged(snapshot);
        }

        public void NoteGatewayAccepted(int attempts)
        {
            lock (_gate)
            {
                _attempts = Math.Max(_attempts, attempts);
                _gatewayState ??= UsmsCommandStates.Sent;
            }
        }

        /// <summary>Quyết kết cục. False nếu đã quyết từ trước (kết cục không bao giờ đổi).</summary>
        public bool Decide(
            CommandStage stage, string? gatewayState, string? reason, int? code, JsonNode? result, DateTimeOffset at, int attempts = 0)
        {
            CommandSnapshot snapshot;
            lock (_gate)
            {
                if (_stage is CommandStage.Succeeded or CommandStage.NotExecuted or CommandStage.Unknown)
                {
                    return false;
                }

                _stage = stage;
                _gatewayState = gatewayState;
                _reason = reason;
                _code = code;
                _result = result;
                _attempts = Math.Max(_attempts, attempts);
                _finishedAt = at;
                _watchdog?.Dispose();
                _watchdog = null;
                snapshot = BuildSnapshot();
            }

            _onChanged(snapshot);
            _done.TrySetResult(snapshot);
            return true;
        }

        public CommandSnapshot Snapshot()
        {
            lock (_gate)
            {
                return BuildSnapshot();
            }
        }

        public bool FinishedBefore(DateTimeOffset cutoff)
        {
            lock (_gate)
            {
                return _finishedAt is { } finished && finished < cutoff;
            }
        }

        private CommandSnapshot BuildSnapshot() =>
            new(Id, Line, Node, Op, Kind, _stage, _gatewayState, _attempts, _code, _reason, _result, CreatedAt, Until, _finishedAt);
    }
}
