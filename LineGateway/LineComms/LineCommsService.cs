using System.Collections.Concurrent;
using System.Threading.Channels;
using LineGateway.Gi;
using WireProtocol.Usms;

namespace LineGateway.LineComms;

/// <summary>
/// Truyền thông tuyến nhìn từ phần MQTT: hiện thực GI trên các phiên GSAN (kênh LAN). Về lâu dài đội nhúng thay bằng
/// truyền thông tuyến của họ (thêm RS485 qua mạch Nhúng Gateway); phần MQTT không phải đổi vì chỉ dùng <see cref="IGatewayInterface"/>.
/// Hàng đợi chiều lên giới hạn số bản ghi dữ liệu: đầy thì bỏ và đếm (Tệp 06 Mục 2.3), không chặn vòng đọc của Node.
/// Sự thật điều khiển (kết quả lệnh, kết nối, gia nhập) không bao giờ bị bỏ: số lượng của chúng tự giới hạn theo số lệnh và Node,
/// còn mất một kết quả cuối thì Station không bao giờ biết kết cục lệnh.
/// </summary>
public sealed class LineCommsService : IGatewayInterface, IGiSink
{
    public const int DefaultCapacity = 10_000;

    /// <summary>Số thiết bị đang chào tối đa được đếm; vượt thì quên các lần chào cũ (thiết bị giả mạo ID không làm phình bộ nhớ).</summary>
    public const int MaxTrackedHellos = 1_024;

    private readonly NodeSessionTable _table;
    private readonly TimeProvider _time;
    private readonly ILogger<LineCommsService> _logger;
    private readonly Channel<GiUp> _uplink;
    private readonly ConcurrentDictionary<uint, (DateTimeOffset First, int Count)> _hellos = new();
    private readonly int _capacity;
    private long _dropped;
    private long _pendingData;

    public LineCommsService(NodeSessionTable table, TimeProvider time, ILogger<LineCommsService> logger, int capacity = DefaultCapacity)
    {
        _table = table;
        _time = time;
        _logger = logger;
        _capacity = capacity;
        _uplink = Channel.CreateUnbounded<GiUp>(new UnboundedChannelOptions { SingleReader = true });
        Uplink = new CountingReader(this, _uplink.Reader);
    }

    public ChannelReader<GiUp> Uplink { get; }

    public bool IsHealthy => true;

    public long DroppedUplink => Interlocked.Read(ref _dropped);

    public (int Bound, int Pending) Counts => (_table.Bound.Count, _table.PendingCount);

    public IReadOnlyList<GiLinkFactUp> CurrentLinks() =>
        _table.Bound.Select(s => s.LinkFact(LinkState.Up, s.BoundAt ?? _time.GetUtcNow())).ToList();

    public void Emit(GiUp up)
    {
        if (up is GiRecordUp)
        {
            if (Interlocked.Increment(ref _pendingData) > _capacity)
            {
                Interlocked.Decrement(ref _pendingData);
                Interlocked.Increment(ref _dropped);
                return;
            }
        }

        _uplink.Writer.TryWrite(up);
    }

    public (DateTimeOffset First, int Count) Hello(uint physicalId, DateTimeOffset now)
    {
        if (_hellos.Count >= MaxTrackedHellos && !_hellos.ContainsKey(physicalId))
        {
            _logger.LogWarning("[LineComms] more than {Max} devices greeting without binding, forgetting older hellos", MaxTrackedHellos);
            _hellos.Clear();
        }

        return _hellos.AddOrUpdate(physicalId, _ => (now, 1), (_, h) => (h.First, h.Count + 1));
    }

    public void ForgetHello(uint physicalId) => _hellos.TryRemove(physicalId, out _);

    public async ValueTask SendAsync(GiDown message, CancellationToken ct)
    {
        switch (message)
        {
            case GiControlDown command:
                if (command.Args.Length > WireProtocol.FrameStreamReader.DefaultMaxPayload)
                {
                    Unreachable(command, UsmsReasons.TooBig);   // không vừa một khung GSAN
                    return;
                }

                if (command.Node is >= 1 and <= 254 && _table.TryGetByNode((byte)command.Node, out var session) && session.TryEnqueue(command))
                {
                    return;
                }

                Unreachable(command, UsmsReasons.NoPath);
                return;

            case GiBroadcastDown broadcast:
                foreach (var bound in _table.Bound)
                {
                    await bound.OnBroadcastAsync(broadcast, ct);
                }

                return;

            case GiAuthChallengeDown challenge when PendingSession(challenge.PiUid) is { } joining:
                await joining.OnChallengeAsync(challenge.Nonce, ct);
                return;

            case GiAssignNodeDown assign when PendingSession(assign.PiUid) is { } joining:
                await joining.OnAssignAsync(assign.Node, ct);
                return;

            default:
                _logger.LogDebug("[LineComms] {Message} has no target session, dropped", message.GetType().Name);
                return;
        }
    }

    private void Unreachable(GiControlDown command, string reason) =>
        Emit(new GiCommandResultUp(command.CommandId, GiCommandState.Unreachable, 0, null, reason, null, null, false, _time.GetUtcNow()));

    private GsanSession? PendingSession(string piUid) =>
        HardwareUid.TryParse(piUid, out var physicalId) && _table.TryGetPending(physicalId, out var session) ? session : null;

    /// <summary>Đọc hàng đợi chiều lên và trả chỗ cho bản ghi dữ liệu đã được lấy ra.</summary>
    private sealed class CountingReader(LineCommsService owner, ChannelReader<GiUp> inner) : ChannelReader<GiUp>
    {
        public override Task Completion => inner.Completion;

        public override bool TryRead(out GiUp item)
        {
            if (!inner.TryRead(out item!))
            {
                return false;
            }

            if (item is GiRecordUp)
            {
                Interlocked.Decrement(ref owner._pendingData);
            }

            return true;
        }

        public override ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default) =>
            inner.WaitToReadAsync(cancellationToken);
    }
}
