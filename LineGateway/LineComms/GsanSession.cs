using System.Net;
using System.Threading.Channels;
using LineGateway.Gi;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.LineComms;

public enum SessionState { AwaitingRequest, AwaitingChallenge, AwaitingResponse, AwaitingAssignment, AwaitingAck, Bound, Closed }

/// <summary>Nơi phiên giao bản ghi chiều lên (hàng đợi GI) và hỏi số lần chào của một thiết bị.</summary>
public interface IGiSink
{
    void Emit(GiUp up);

    /// <summary>Ghi nhận một lần chào của thiết bị; trả về lần chào đầu và số lần đã chào từ đó.</summary>
    (DateTimeOffset First, int Count) Hello(uint physicalId, DateTimeOffset now);

    void ForgetHello(uint physicalId);
}

/// <summary>Thời hạn của truyền thông tuyến.</summary>
/// <remarks>
/// <see cref="LateWindow"/>: sau TIMEOUT, phản hồi cùng mã lệnh tới trong cửa sổ này được báo là kết quả muộn.
/// Khung GSAN không có mã giao dịch nên lệnh kế tiếp cùng mã phải chờ cửa sổ đóng; cửa sổ ngắn để không giữ hàng lệnh lâu.
/// </remarks>
public sealed record LineCommsTimings(TimeSpan ReplyTimeout, TimeSpan BackfillThreshold, TimeSpan LateWindow)
{
    public static readonly LineCommsTimings Default = new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10));
}

/// <summary>
/// Một Node trên một kết nối TCP (kênh LAN). Bóc gói GSAN của Node thành bản ghi GI (Tệp 01 Mục 4: Gateway đọc gói Node),
/// dịch bắt tay A1/A3 thành các bước gia nhập GI, và giao lệnh tới Node: mỗi lệnh gửi một lần, chờ phản hồi cùng mã lệnh,
/// báo tiến trình bằng <see cref="GiCommandResultUp"/>. Khung GSAN không có mã giao dịch nên lệnh của một Node đi tuần tự.
/// Khung từ Node và bước gia nhập từ phần MQTT có thể tới cùng lúc nên trạng thái phiên được bảo vệ bằng khoá.
/// </summary>
public sealed class GsanSession
{
    private const string SensorBlock = "nh";
    private const string PiBlock = "pi";

    private readonly INodeLink _link;
    private readonly IGiSink _sink;
    private readonly NodeSessionTable _table;
    private readonly TimeProvider _time;
    private readonly LineCommsTimings _timings;
    private readonly ILogger<GsanSession> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Channel<GiControlDown> _commands = Channel.CreateUnbounded<GiControlDown>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _closed = new();
    private readonly object _replyGate = new();
    private (byte OpCode, Guid Id, TaskCompletionSource<byte[]> Reply)? _awaiting;
    private (byte OpCode, Guid Id, DateTimeOffset Until)? _timedOut;
    private TaskCompletionSource? _lateClosed;

    public GsanSession(INodeLink link, IGiSink sink, NodeSessionTable table, TimeProvider time, ILogger<GsanSession> logger,
        LineCommsTimings? timings = null)
    {
        _link = link;
        _sink = sink;
        _table = table;
        _time = time;
        _timings = timings ?? LineCommsTimings.Default;
        _logger = logger;
        Address = NodeSessionTable.Normalize(link.RemoteAddress);
    }

    public SessionState State { get; private set; } = SessionState.AwaitingRequest;

    public uint PhysicalId { get; private set; }

    public string PiUid => HardwareUid.FromPhysicalId(PhysicalId);

    public byte NodeId { get; private set; }

    public IPAddress Address { get; }

    public DateTimeOffset? BoundAt { get; private set; }

    public GiLinkFactUp LinkFact(LinkState lan, DateTimeOffset changedAt) =>
        new(NodeId, lan, LinkState.Unknown, changedAt, null, Address.ToString(), PiUid, null, _time.GetUtcNow());

    public async Task OnNodeFrameAsync(WireFrame frame, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            HandleNodeFrame(frame);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Thách đố xác thực từ Station; chấp nhận cả khi đang chờ trả lời (Station có thể gửi lại khi Node chậm).</summary>
    public Task OnChallengeAsync(uint nonce, CancellationToken ct) => UnderGateAsync(async () =>
    {
        if (State is not (SessionState.AwaitingChallenge or SessionState.AwaitingResponse))
        {
            return;
        }

        State = SessionState.AwaitingResponse;
        await _link.SendAsync(NodeCommand.JoinRequest, 0, GsanJoin.EncodeChallenge(nonce), ct);
    }, ct);

    public Task OnAssignAsync(ushort nodeId, CancellationToken ct) => UnderGateAsync(async () =>
    {
        if (State != SessionState.AwaitingAssignment || nodeId is < 1 or > 254)
        {
            return;
        }

        NodeId = (byte)nodeId;
        State = SessionState.AwaitingAck;
        await _link.SendAsync(NodeCommand.WriteConfig, NodeId, GsanJoin.EncodeAssignment(NodeId), ct);
    }, ct);

    /// <summary>Lệnh phát cả tuyến (hợp đồng cũ): gửi bằng Node ID của chính phiên, không theo dõi phản hồi.</summary>
    public Task OnBroadcastAsync(GiBroadcastDown broadcast, CancellationToken ct) => UnderGateAsync(async () =>
    {
        if (State == SessionState.Bound && ResponseKind((NodeCommand)broadcast.OpCode) is not null)
        {
            await _link.SendAsync((NodeCommand)broadcast.OpCode, NodeId, broadcast.Args.ToArray(), ct);
        }
    }, ct);

    /// <summary>Xếp một lệnh vào hàng của Node; false khi phiên đã đóng hoặc chưa gắn.</summary>
    public bool TryEnqueue(GiControlDown command) => State == SessionState.Bound && _commands.Writer.TryWrite(command);

    public void Close()
    {
        if (State == SessionState.Closed) return;
        var wasBound = State == SessionState.Bound;
        State = SessionState.Closed;
        _table.Remove(this);
        _link.Close();
        _commands.Writer.TryComplete();
        _closed.Cancel();

        // Thiết bị nối lại đã thay phiên này: phiên mới đã báo LAN "up", không được báo "down" đè lên.
        var replaced = _table.TryGetByNode(NodeId, out var current) && current != this;
        if (wasBound && !replaced)
        {
            _sink.Emit(LinkFact(LinkState.Down, _time.GetUtcNow()));
        }
    }

    private async Task UnderGateAsync(Func<Task> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await action();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void HandleNodeFrame(WireFrame frame)
    {
        var command = (NodeCommand)frame.Command;
        var now = _time.GetUtcNow();
        switch (State)
        {
            case SessionState.AwaitingRequest when command == NodeCommand.JoinRequest && frame.NodeId == 0
                                                   && GsanJoin.TryDecodeRequest(frame.Payload, out var physicalId):
                PhysicalId = physicalId;
                _table.RegisterPending(this);
                State = SessionState.AwaitingChallenge;
                var (first, count) = _sink.Hello(physicalId, now);
                _sink.Emit(new GiJoinRequestUp(PiUid, null, JoinReason.NewDevice, null, Address.ToString(), first, count, now));
                return;

            case SessionState.AwaitingResponse when command == NodeCommand.JoinRequest
                                                    && GsanJoin.TryDecodeResponse(frame.Payload, out var mac):
                State = SessionState.AwaitingAssignment;
                _sink.Emit(new GiAuthResponseUp(PiUid, mac, now));
                return;

            case SessionState.AwaitingAck when command == NodeCommand.WriteConfig && frame.NodeId == NodeId:
                var ok = GsanJoin.IsAssignmentOk(frame.Payload);
                _sink.Emit(new GiAssignmentResultUp(PiUid, NodeId, ok, now));
                if (!ok)
                {
                    _logger.LogWarning("[Gsan] {Phys:X8} refused node id {Node}", PhysicalId, NodeId);
                    Close();
                    return;
                }

                Bind(now);
                return;

            case SessionState.Bound when frame.NodeId != NodeId:
                _logger.LogWarning("[Gsan] node {Node}: frame claims node {Claimed}, dropped", NodeId, frame.NodeId);
                return;

            case SessionState.Bound when command == NodeCommand.SensorData:
                EmitMeasurement(frame.Payload, now);
                return;

            case SessionState.Bound when command == NodeCommand.KeepAlive && frame.Payload.Length == GsanHeartbeat.Length:
                _sink.Emit(new GiRecordUp(NodeId, PiBlock, RecordKind.BlockState, [new GiValue(0, 0, frame.Payload)],
                    LinkChannel.Lan, RecordPriority.Normal, null, false, now));
                return;

            case SessionState.Bound when ResponseKind(command) is not null:
                OnReply(command, frame.Payload, now);
                return;

            default:
                _logger.LogDebug("[Gsan] {State}: ignoring 0x{Command:X2} from {Address}", State, frame.Command, Address);
                return;
        }
    }

    private void Bind(DateTimeOffset now)
    {
        State = SessionState.Bound;
        BoundAt = now;
        _table.Bind(this);
        _sink.ForgetHello(PhysicalId);
        _sink.Emit(LinkFact(LinkState.Up, now));
        _ = Task.Run(RunCommandsAsync);
        _logger.LogInformation("[Gsan] {Phys:X8} at {Address} bound as node {Node}", PhysicalId, Address, NodeId);
    }

    /// <summary>
    /// A7 thành một bản ghi đo: mỗi TLV cảm biến một giá trị thô, mốc nguồn lấy từ TLV mốc thời gian nếu Node gắn.
    /// Không tự chèn mốc khi thiếu: mốc nhận do Station đóng. Mốc nguồn quá cũ là dữ liệu bù (ĐQĐ 8).
    /// </summary>
    private void EmitMeasurement(byte[] payload, DateTimeOffset now)
    {
        var entries = SensorTlvCodec.Parse(payload);
        var values = entries.Where(e => e.TypeByte != MetaTlv.TypeByte)
            .Select(e => new GiValue(e.TypeByte, e.Seq, e.Value))
            .ToList();
        if (values.Count == 0)
        {
            return;
        }

        DateTimeOffset? source = MetaTlv.TryGetTimestamp(entries, out var at) ? at : null;
        var backfill = source is { } s && s < now - _timings.BackfillThreshold;
        _sink.Emit(new GiRecordUp(NodeId, SensorBlock, RecordKind.Measurement, values, LinkChannel.Lan, RecordPriority.Normal,
            source, backfill, now));
    }

    private void OnReply(NodeCommand command, byte[] payload, DateTimeOffset now)
    {
        lock (_replyGate)
        {
            if (_awaiting is { } waiting && waiting.OpCode == (byte)command)
            {
                waiting.Reply.TrySetResult(payload);
                return;
            }

            if (_timedOut is { } late && late.OpCode == (byte)command && now <= late.Until)
            {
                _timedOut = null;
                _lateClosed?.TrySetResult();
                _sink.Emit(Outcome(late.Id, command, payload, now) with { Late = true });
                return;
            }
        }

        _logger.LogDebug("[Gsan] node {Node}: unsolicited 0x{Command:X2} reply", NodeId, (byte)command);
    }

    /// <summary>Hàng lệnh của Node: gửi đúng một lần, chờ phản hồi trong hạn, không tự gửi lại.</summary>
    private async Task RunCommandsAsync()
    {
        var token = _closed.Token;
        try
        {
            await foreach (var command in _commands.Reader.ReadAllAsync(token))
            {
                try
                {
                    await DeliverAsync(command, token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Lỗi bất ngờ sau khi gửi: Node có thể đã thực hiện. Báo kết cục để Station không chờ mãi, rồi phục vụ lệnh kế tiếp.
                    _logger.LogError(ex, "[Gsan] node {Node}: command {Id} failed", NodeId, command.CommandId);
                    Emit(command.CommandId, GiCommandState.Interrupted, 1);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Gsan] node {Node}: command worker failed", NodeId);
        }

        // Phiên đã đóng: lệnh còn trong hàng chưa từng gửi đi.
        while (_commands.Reader.TryRead(out var pending))
        {
            Emit(pending.CommandId, GiCommandState.Unreachable, 0, reason: UsmsReasons.NoPath);
        }
    }

    private async Task DeliverAsync(GiControlDown command, CancellationToken token)
    {
        await WaitForLateWindowAsync(command, token);
        var now = _time.GetUtcNow();
        if (now >= command.Until)
        {
            Emit(command.CommandId, GiCommandState.Expired, 0);
            return;
        }

        var reply = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_replyGate)
        {
            _awaiting = (command.OpCode, command.CommandId, reply);
        }

        try
        {
            try
            {
                await _link.SendAsync((NodeCommand)command.OpCode, NodeId, command.Args.ToArray(), token);
            }
            catch (Exception ex)
            {
                // Chưa gửi được byte nào lên đường truyền: lệnh chắc chắn chưa tới Node.
                Emit(command.CommandId, GiCommandState.Unreachable, 0, reason: UsmsReasons.NoPath);
                if (ex is OperationCanceledException)
                {
                    throw;
                }

                _logger.LogWarning("[Gsan] node {Node}: send failed ({Error})", NodeId, ex.Message);
                return;
            }

            Emit(command.CommandId, GiCommandState.Sent, 1);
            var deadline = Min(command.Until, now + _timings.ReplyTimeout);
            try
            {
                var payload = await reply.Task.WaitAsync(Max(deadline - _time.GetUtcNow(), TimeSpan.Zero), _time, token);
                _sink.Emit(Outcome(command.CommandId, (NodeCommand)command.OpCode, payload, _time.GetUtcNow()));
            }
            catch (TimeoutException)
            {
                // Báo TIMEOUT và mở cửa sổ phản hồi muộn trong cùng khoá với OnReply: phản hồi tới giữa hai bước không bị mất,
                // và kết quả muộn luôn đi sau TIMEOUT.
                lock (_replyGate)
                {
                    _awaiting = null;
                    Emit(command.CommandId, GiCommandState.Timeout, 1);
                    if (reply.Task.IsCompletedSuccessfully)
                    {
                        _sink.Emit(Outcome(command.CommandId, (NodeCommand)command.OpCode, reply.Task.Result, _time.GetUtcNow()) with { Late = true });
                    }
                    else
                    {
                        _timedOut = (command.OpCode, command.CommandId, _time.GetUtcNow() + _timings.LateWindow);
                        _lateClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Mất kết nối khi lệnh đã gửi: Node có thể đã hoặc chưa thực hiện.
                Emit(command.CommandId, GiCommandState.Interrupted, 1);
                throw;
            }
        }
        finally
        {
            lock (_replyGate)
            {
                _awaiting = null;
            }
        }
    }

    /// <summary>
    /// Lệnh cùng mã với một lệnh vừa TIMEOUT chờ cửa sổ phản hồi muộn đóng (phản hồi muộn tới, hoặc hết cửa sổ),
    /// tối đa tới hạn của chính nó: gửi sớm hơn thì phản hồi muộn của lệnh trước sẽ bị nhận nhầm là của lệnh này.
    /// </summary>
    private async Task WaitForLateWindowAsync(GiControlDown command, CancellationToken token)
    {
        Task closed;
        DateTimeOffset end;
        lock (_replyGate)
        {
            if (_timedOut is not { } late || late.OpCode != command.OpCode || _lateClosed is null)
            {
                return;
            }

            closed = _lateClosed.Task;
            end = Min(late.Until, command.Until);
        }

        var wait = end - _time.GetUtcNow();
        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        try
        {
            await closed.WaitAsync(wait, _time, token);
        }
        catch (TimeoutException)
        {
        }
    }

    /// <summary>
    /// Phản hồi A2 mang cấu hình (thành công); A3/A5/A6 mang 1 byte mã kết quả GSAN, đổi sang mã của Phụ lục A Mục 8.
    /// Byte phản hồi gốc vẫn đi kèm trong <see cref="GiCommandResultUp.Result"/> cho hợp đồng cũ.
    /// </summary>
    private static GiCommandResultUp Outcome(Guid id, NodeCommand command, byte[] payload, DateTimeOffset now)
    {
        if (command == NodeCommand.ReadConfig)
        {
            return new GiCommandResultUp(id, GiCommandState.Done, 1, UsmsResultCodes.Ok, null, payload, LinkChannel.Lan, false, now);
        }

        if (!CommandAck.TryDecode(payload, out var code))
        {
            // Node trả lời nhưng không đọc được: đã có phản hồi nên không phải "chưa rõ"; coi là lỗi thực thi.
            return new GiCommandResultUp(id, GiCommandState.Failed, 1, UsmsResultCodes.ExecutionError, null, payload, LinkChannel.Lan, false, now);
        }

        return code == CommandResultCode.Ok
            ? new GiCommandResultUp(id, GiCommandState.Done, 1, UsmsResultCodes.Ok, null, payload, LinkChannel.Lan, false, now)
            : new GiCommandResultUp(id, GiCommandState.Failed, 1, ResultCode(code), null, payload, LinkChannel.Lan, false, now);
    }

    /// <summary>Mã kết quả GSAN sang mã Phụ lục A Mục 8: tham số sai là 3, mọi lỗi khác của Node là lỗi thực thi 1.</summary>
    public static int ResultCode(CommandResultCode code) => code switch
    {
        CommandResultCode.Ok => UsmsResultCodes.Ok,
        CommandResultCode.InvalidPayload => UsmsResultCodes.BadArgs,
        _ => UsmsResultCodes.ExecutionError
    };

    private void Emit(Guid id, GiCommandState state, int attempts, string? reason = null) =>
        _sink.Emit(new GiCommandResultUp(id, state, attempts, state == GiCommandState.Interrupted ? UsmsResultCodes.Interrupted : null,
            reason, null, attempts > 0 ? LinkChannel.Lan : null, false, _time.GetUtcNow()));

    /// <summary>Lệnh PC được giao cho Node đã gắn (A2/A3/A5/A6), kèm topic phản hồi ở hợp đồng cũ; null với lệnh khác.</summary>
    public static UplinkKind? ResponseKind(NodeCommand command) => command switch
    {
        NodeCommand.ReadConfig or NodeCommand.WriteConfig => UplinkKind.Config,
        NodeCommand.Reset or NodeCommand.Control => UplinkKind.Ack,
        _ => null
    };

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
