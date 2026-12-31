using LineGateway.Gi;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>
/// Bảng lệnh của phần MQTT (Phụ lục A Mục 8, Tệp 06 UC-6.2): nhận <c>cmd</c>, nhớ <c>id</c> 120 s (📐) để gặp lại thì đăng lại
/// trạng thái cuối chứ không giao lại, kiểm cấu trúc và hạn, phân giải theo bảng mã, giao cho truyền thông tuyến qua GI,
/// và đăng <c>cmd/state</c> với hạn sống bằng thời gian còn lại của lệnh. Bảng được lưu bền: sau khi khởi động lại,
/// lệnh còn hạn đang dở được báo INTERRUPTED, và <c>id</c> đã thấy vẫn không bị giao lại khi broker gửi lại bản cũ.
/// </summary>
public sealed class CommandTracker
{
    public static readonly TimeSpan RememberFor = TimeSpan.FromSeconds(120);

    /// <summary>Station chờ tới <c>until</c> + 10 s; <c>cmd/state</c> sống đủ lâu để tới kịp trong khoảng đó.</summary>
    public static readonly TimeSpan StateGrace = TimeSpan.FromSeconds(10);

    private readonly IMqttOut _mqtt;
    private readonly ILineIdentity _identity;
    private readonly Sequencer _sequencer;
    private readonly CodeTableConverter _converter;
    private readonly IGatewayInterface _gi;
    private readonly DurableStore _store;
    private readonly DropCounters _drops;
    private readonly TimeProvider _time;
    private readonly ILogger<CommandTracker> _logger;
    private readonly object _gate = new();
    private readonly object _persistGate = new();
    private readonly Dictionary<Guid, Entry> _entries = new();

    public CommandTracker(IMqttOut mqtt, ILineIdentity identity, Sequencer sequencer, CodeTableConverter converter,
        IGatewayInterface gi, DurableStore store, DropCounters drops, TimeProvider time, ILogger<CommandTracker> logger)
    {
        _mqtt = mqtt;
        _identity = identity;
        _sequencer = sequencer;
        _converter = converter;
        _gi = gi;
        _store = store;
        _drops = drops;
        _time = time;
        _logger = logger;
        Restore();
    }

    public async Task OnCommandAsync(ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (!UsmsJson.TryDeserialize<UsmsCommandMessage>(payload.Span, out var command, out var error)
            || command!.Id == Guid.Empty || !UsmsVersion.IsCompatible(command.Version))
        {
            _drops.Add(DropCounters.BadCommand);
            _logger.LogWarning("[Cmd] unusable cmd dropped: {Error}", error ?? $"version {command?.Version}, id {command?.Id}");
            return;
        }

        var now = _time.GetUtcNow();
        var until = DateTimeOffset.FromUnixTimeMilliseconds(command.Until);
        Entry entry;
        lock (_gate)
        {
            Forget(now);
            if (_entries.TryGetValue(command.Id, out var seen))
            {
                // Gặp lại id trong 120 s: đăng lại trạng thái cuối, không giao lại cho Node.
                if (seen.Last is { } last && UsmsCommandStates.IsFinal(last.State))
                {
                    seen.Published = false;
                    entry = seen;
                }
                else
                {
                    return;
                }
            }
            else
            {
                entry = new Entry(command.Id, now, until, Max(now + RememberFor, until + StateGrace));
                _entries[command.Id] = entry;
            }
        }

        if (entry.Last is not null)
        {
            await PublishAsync(entry, ct);
            return;
        }

        // Thứ tự kiểm theo Phụ lục A Mục 8: cấu trúc và bảng mã trước, rồi mới tới thời hạn.
        if (_converter.TryResolve(command, until, out var down) is { } reason)
        {
            await FinishAsync(entry, UsmsCommandStates.Rejected, 0, null, reason, ct);
            return;
        }

        if (now >= until)
        {
            await FinishAsync(entry, UsmsCommandStates.Expired, 0, null, null, ct);
            return;
        }

        entry.OpCode = down!.OpCode;
        Persist();
        await _gi.SendAsync(down, ct);
    }

    public async Task OnResultAsync(GiCommandResultUp result, CancellationToken ct)
    {
        Entry? entry;
        lock (_gate)
        {
            _entries.TryGetValue(result.CommandId, out entry);
        }

        if (entry is null)
        {
            _logger.LogDebug("[Cmd] result {State} for unknown command {Id}", result.State, result.CommandId);
            return;
        }

        if (entry.Last is { } last && UsmsCommandStates.IsFinal(last.State) && !result.Late)
        {
            return;
        }

        var state = Text(result.State);
        var message = new UsmsCommandStateMessage
        {
            Id = entry.Id,
            State = state,
            Attempts = result.Attempts,
            Code = result.Code,
            Reason = result.Reason,
            Result = result.State == GiCommandState.Done ? CodeTableConverter.ResultJson(entry.OpCode, result.Result) : null,
            LatencyMs = UsmsCommandStates.IsFinal(state) ? (long)(result.ReceivedAt - entry.ReceivedAt).TotalMilliseconds : null,
            Channel = result.ReplyChannel switch { LinkChannel.Lan => UsmsValues.Lan, LinkChannel.Rs485 => UsmsValues.Rs485, _ => null },
            Late = result.Late
        };

        // Bản trễ chỉ để Station ghi nhận; trạng thái cuối đã báo không đổi. Chưa tới được broker thì giữ riêng để gửi khi nối lại.
        if (result.Late)
        {
            entry.PendingLate = message;
            if (await PublishAsync(entry, ct, message))
            {
                entry.PendingLate = null;
            }

            return;
        }

        entry.Last = message;
        entry.Published = false;
        Persist();
        await PublishAsync(entry, ct);
    }

    /// <summary>Sau mỗi lần nối broker: gửi các <c>cmd/state</c> chưa tới được broker mà còn hạn.</summary>
    public async Task FlushAsync(CancellationToken ct)
    {
        List<Entry> pending;
        lock (_gate)
        {
            pending = _entries.Values.Where(e => e is { Published: false, Last: not null } or { PendingLate: not null }).ToList();
        }

        foreach (var entry in pending)
        {
            if (entry is { Published: false, Last: not null })
            {
                await PublishAsync(entry, ct);
            }

            if (entry.PendingLate is { } late && await PublishAsync(entry, ct, late))
            {
                entry.PendingLate = null;
            }
        }
    }

    private Task FinishAsync(Entry entry, string state, int attempts, int? code, string? reason, CancellationToken ct)
    {
        entry.Last = new UsmsCommandStateMessage { Id = entry.Id, State = state, Attempts = attempts, Code = code, Reason = reason };
        entry.Published = false;
        Persist();
        return PublishAsync(entry, ct);
    }

    /// <summary>Đăng một trạng thái (mặc định trạng thái cuối); true khi đã tới broker hoặc không cần gửi nữa.</summary>
    private async Task<bool> PublishAsync(Entry entry, CancellationToken ct, UsmsCommandStateMessage? message = null)
    {
        message ??= entry.Last!;
        var remaining = entry.Until + StateGrace - _time.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            entry.Published = true;   // quá hạn: Station đã kết luận "chưa rõ", không gửi nữa
            return true;
        }

        if (_identity is not { LineId: { } line, StationCode: { } station } || !_mqtt.IsConnected)
        {
            return false;   // giữ lại, gửi khi nối lại (Phụ lục A Mục 5.3)
        }

        // Đóng khoá chung mỗi lần gửi: bản đăng lại là một bản tin mới (seq mới), không phải bản lặp QoS 1.
        var stamped = _sequencer.Stamp(Clone(message), line);
        var expiry = TimeSpan.FromSeconds(Math.Max(1, Math.Ceiling(remaining.TotalSeconds)));
        if (!await _mqtt.TryPublishAsync(new MqttOut(UsmsTopics.CommandState(station, line), UsmsJson.Serialize(stamped), true, false, expiry), ct))
        {
            return false;
        }

        if (ReferenceEquals(message, entry.Last))
        {
            entry.Published = true;
        }

        return true;
    }

    private void Restore()
    {
        var now = _time.GetUtcNow();
        foreach (var stored in _store.Commands.Where(c => c.RememberUntil > now))
        {
            var entry = new Entry(stored.Id, now, stored.Until, stored.RememberUntil) { Published = true };
            if (UsmsCommandStates.IsFinal(stored.State))
            {
                entry.Last = new UsmsCommandStateMessage
                {
                    Id = stored.Id, State = stored.State!, Attempts = stored.Attempts, Code = stored.Code, Reason = stored.Reason
                };
            }
            else if (stored.Until > now)
            {
                // Đang dở khi Gateway dừng: Node có thể đã hoặc chưa thực hiện.
                entry.Last = new UsmsCommandStateMessage
                {
                    Id = stored.Id, State = UsmsCommandStates.Interrupted, Attempts = stored.Attempts, Code = UsmsResultCodes.Interrupted
                };
                entry.Published = false;
            }

            _entries[stored.Id] = entry;
        }

        Persist();
    }

    private void Forget(DateTimeOffset now)
    {
        foreach (var id in _entries.Values.Where(e => e.RememberUntil <= now).Select(e => e.Id).ToList())
        {
            _entries.Remove(id);
        }
    }

    /// <summary>
    /// Ghi bảng lệnh. Chụp và ghi trong cùng một khoá: hai luồng (lệnh xuống, kết quả lên) không thể ghi bản cũ đè bản mới,
    /// vì một <c>id</c> mất khỏi tệp thì sau khởi động lại broker gửi lại bản cũ sẽ được giao lần hai.
    /// </summary>
    private void Persist()
    {
        lock (_persistGate)
        {
            List<StoredCommand> snapshot;
            lock (_gate)
            {
                snapshot = _entries.Values.Select(e => new StoredCommand(
                    e.Id, e.Last?.State, e.Last?.Attempts ?? 0, e.Last?.Code, e.Last?.Reason, e.Until, e.RememberUntil)).ToList();
            }

            try
            {
                _store.SaveCommands(snapshot);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[Cmd] command table not persisted: {Error}", ex.Message);
            }
        }
    }

    private static UsmsCommandStateMessage Clone(UsmsCommandStateMessage m) => new()
    {
        Id = m.Id, State = m.State, Attempts = m.Attempts, Code = m.Code, Reason = m.Reason,
        Result = m.Result?.DeepClone(), ConfigVersion = m.ConfigVersion, LatencyMs = m.LatencyMs, Channel = m.Channel, Late = m.Late
    };

    public static string Text(GiCommandState state) => state switch
    {
        GiCommandState.Sent => UsmsCommandStates.Sent,
        GiCommandState.Done => UsmsCommandStates.Done,
        GiCommandState.Failed => UsmsCommandStates.Failed,
        GiCommandState.Rejected => UsmsCommandStates.Rejected,
        GiCommandState.Unreachable => UsmsCommandStates.Unreachable,
        GiCommandState.Expired => UsmsCommandStates.Expired,
        GiCommandState.Interrupted => UsmsCommandStates.Interrupted,
        _ => UsmsCommandStates.Timeout
    };

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private sealed class Entry(Guid id, DateTimeOffset receivedAt, DateTimeOffset until, DateTimeOffset rememberUntil)
    {
        public Guid Id { get; } = id;
        public DateTimeOffset ReceivedAt { get; } = receivedAt;
        public DateTimeOffset Until { get; } = until;
        public DateTimeOffset RememberUntil { get; } = rememberUntil;
        public byte OpCode { get; set; }
        public UsmsCommandStateMessage? Last { get; set; }
        public bool Published { get; set; }
        public UsmsCommandStateMessage? PendingLate { get; set; }
    }
}
