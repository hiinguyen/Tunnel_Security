using BackendV2.Models;
using WireProtocol;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Health;

/// <summary>Đổi trạng thái của NM (<see cref="NodeByteId"/> null) hoặc node.</summary>
public sealed record HealthTransition(int LineId, byte? NodeByteId, Liveness From, Liveness To, DateTimeOffset At)
{
    public bool IsGateway => NodeByteId is null;
}

public sealed record NodeHealthSnapshot(
    int LineId, byte NodeByteId, Liveness State, DateTimeOffset? LastSeen, KeepAliveStatus? LastStatus);

/// <summary>
/// Dữ kiện kết nối của một Node do Gateway báo (hợp đồng v1.0): chỉ là sự thật Gateway nhìn thấy,
/// không phải kết luận trạng thái (việc H3). <see cref="Lan"/> và <see cref="Rs485"/> là <c>up</c>, <c>down</c> hoặc <c>unknown</c>.
/// </summary>
public sealed record NodeLinkFact(
    string Lan, DateTimeOffset? LanChangedAt, string Rs485, DateTimeOffset? Rs485ChangedAt, string? Ip, DateTimeOffset ReceivedAt);

/// <param name="ProtocolMinor">Phiên bản phụ của hợp đồng Gateway đã báo trong <c>status</c> (để thoả thuận nghĩa mới sau này); null nếu chưa biết.</param>
public sealed record GatewayHealthSnapshot(
    int LineId, Liveness State, DateTimeOffset? LastSeen, string? StatusJson,
    int? ProtocolMinor = null, UsmsLinkStatsMessage? LinkStats = null);

/// <summary>
/// Máy trạng thái sống/chết theo docs mục 4.7, không I/O và không tự khóa (người gọi khóa).
/// Hạn offline của node nằm trong một hàng đợi ưu tiên, mỗi node tối đa một mục, nên mỗi lần
/// <see cref="Tick"/> chỉ xử lý node đến hạn chứ không quét toàn bộ (chi phí không tăng theo số node).
/// </summary>
public sealed class HealthTracker
{
    private readonly TimeSpan _nodeTimeout;
    private readonly TimeSpan? _gatewaySilence;
    private readonly TimeSpan? _brokerLoss;
    private readonly Dictionary<(int LineId, byte NodeByteId), NodeLinkFact> _links = new();
    private bool _brokerLossApplied;
    private readonly Dictionary<int, GatewayHealth> _gateways = new();
    private readonly Dictionary<(int LineId, byte NodeByteId), NodeHealth> _nodes = new();
    private readonly PriorityQueue<(int LineId, byte NodeByteId), DateTimeOffset> _deadlines = new();

    /// <param name="gatewaySilence">
    /// Luật hợp đồng v1.0: Gateway không có bản tin nào quá khoảng này thì tuyến Mất. Null (Legacy) là tắt luật.
    /// </param>
    /// <param name="brokerLoss">
    /// Luật hợp đồng v1.0: Station mất broker quá khoảng này thì mọi tuyến Chưa biết và luật im lặng tạm ngưng. Null là tắt.
    /// </param>
    public HealthTracker(TimeSpan nodeTimeout, TimeSpan? gatewaySilence = null, TimeSpan? brokerLoss = null)
    {
        _nodeTimeout = nodeTimeout;
        _gatewaySilence = gatewaySilence;
        _brokerLoss = brokerLoss;
    }

    public void AddLine(int lineId) => _gateways.TryAdd(lineId, new GatewayHealth());

    public void AddNode(int lineId, byte nodeByteId, DateTimeOffset now)
    {
        AddLine(lineId);
        if (_nodes.TryAdd((lineId, nodeByteId), new NodeHealth()))
        {
            Schedule((lineId, nodeByteId), _nodes[(lineId, nodeByteId)], now + _nodeTimeout);
        }
    }

    public void RemoveNode(int lineId, byte nodeByteId)
    {
        _nodes.Remove((lineId, nodeByteId));
        _links.Remove((lineId, nodeByteId));
    }

    /// <summary>
    /// Đặt lại hạn offline cho mọi node chưa Offline. Gọi khi chính PC vừa kết nối lại broker:
    /// trong lúc PC mất kết nối không có bản tin nào tới, đó không phải lỗi của node.
    /// </summary>
    public void ResetDeadlines(DateTimeOffset now)
    {
        foreach (var (key, node) in _nodes)
        {
            var gatewayOffline = _gateways.TryGetValue(key.LineId, out var gw) && gw.State == Liveness.Offline;

            // Node Unknown không có hạn là node đang bị treo theo tuyến (tuyến Mất hoặc Chưa biết sau khi mất broker):
            // không được làm sống lại hạn khi PC nối lại broker, chỉ khi tuyến báo sống lại.
            var suspendedByGateway = node.State == Liveness.Unknown && node.Deadline is null;
            if (node.State != Liveness.Offline && !gatewayOffline && !suspendedByGateway)
            {
                Schedule(key, node, now + _nodeTimeout);
            }
        }
    }

    public void RemoveLine(int lineId)
    {
        _gateways.Remove(lineId);
        foreach (var key in _nodes.Keys.Where(k => k.LineId == lineId).ToList())
        {
            _nodes.Remove(key);
        }

        foreach (var key in _links.Keys.Where(k => k.LineId == lineId).ToList())
        {
            _links.Remove(key);
        }
    }

    public IReadOnlyList<HealthTransition> NodeSeen(int lineId, byte nodeByteId, DateTimeOffset now, KeepAliveStatus? status)
    {
        AddNode(lineId, nodeByteId, now);
        var node = _nodes[(lineId, nodeByteId)];
        node.LastSeen = now;
        node.LastStatus = status ?? node.LastStatus;
        Schedule((lineId, nodeByteId), node, now + _nodeTimeout);

        return node.State == Liveness.Online
            ? []
            : [Move(lineId, nodeByteId, node, Liveness.Online, now)];
    }

    public IReadOnlyList<HealthTransition> GatewayState(int lineId, bool online, DateTimeOffset now) =>
        SetGateway(lineId, online ? Liveness.Online : Liveness.Offline, now);

    /// <summary>
    /// Có bản tin usms từ Gateway (không phải <c>offline</c>): làm lại cửa sổ im lặng; tuyến đang Mất hoặc Chưa biết thì sống lại,
    /// vì một Gateway vừa gửi bản tin thì chắc chắn còn sống.
    /// </summary>
    public IReadOnlyList<HealthTransition> GatewayTraffic(int lineId, DateTimeOffset now)
    {
        AddLine(lineId);
        _gateways[lineId].SilenceSince = now;
        return SetGateway(lineId, Liveness.Online, now);
    }

    /// <summary>
    /// Luật im lặng: tuyến chưa Mất mà quá <c>gatewaySilence</c> không có bản tin nào thì Mất (node của tuyến thành Chưa biết).
    /// Tạm ngưng khi Station đang mất broker. Tuyến chưa từng nghe thấy tính cửa sổ từ lần kiểm đầu tiên.
    /// </summary>
    public IReadOnlyList<HealthTransition> TickSilence(DateTimeOffset now)
    {
        if (_gatewaySilence is not { } silence || _brokerLossApplied)
        {
            return [];
        }

        var transitions = new List<HealthTransition>();
        foreach (var (lineId, gateway) in _gateways.ToList())
        {
            gateway.SilenceSince ??= now;
            if (gateway.State != Liveness.Offline && now - gateway.SilenceSince.Value >= silence)
            {
                transitions.AddRange(SetGateway(lineId, Liveness.Offline, now));
            }
        }

        return transitions;
    }

    /// <summary>
    /// Theo dõi sự thật kết nối broker của Station (gọi định kỳ). Mất quá <c>brokerLoss</c> thì mọi tuyến Chưa biết (một lần cho
    /// mỗi lần mất) và luật im lặng tạm ngưng; khi nối lại, cửa sổ im lặng của mọi tuyến bắt đầu lại từ lúc nối lại,
    /// nên luật chỉ có hiệu lực sau một cửa sổ đầy đủ.
    /// </summary>
    public IReadOnlyList<HealthTransition> ObserveBroker(bool connected, DateTimeOffset since, DateTimeOffset now)
    {
        if (_brokerLoss is not { } loss)
        {
            return [];
        }

        if (connected)
        {
            if (_brokerLossApplied)
            {
                _brokerLossApplied = false;
                foreach (var gateway in _gateways.Values)
                {
                    gateway.SilenceSince = now;
                }
            }

            return [];
        }

        if (_brokerLossApplied || now - since < loss)
        {
            return [];
        }

        _brokerLossApplied = true;
        var transitions = new List<HealthTransition>();
        foreach (var lineId in _gateways.Keys.ToList())
        {
            transitions.AddRange(SetGateway(lineId, Liveness.Unknown, now));
        }

        return transitions;
    }

    private IReadOnlyList<HealthTransition> SetGateway(int lineId, Liveness target, DateTimeOffset now)
    {
        AddLine(lineId);
        var gateway = _gateways[lineId];
        var online = target == Liveness.Online;
        if (online)
        {
            gateway.LastSeen = now;
        }

        if (gateway.State == target)
        {
            return [];
        }

        var transitions = new List<HealthTransition> { new(lineId, null, gateway.State, target, now) };
        gateway.State = target;

        foreach (var (key, node) in _nodes.Where(n => n.Key.LineId == lineId))
        {
            if (!online && node.State != Liveness.Unknown)
            {
                // NM mất kết nối: không biết node còn sống hay không, và không được tính hạn offline.
                transitions.Add(Move(key.LineId, key.NodeByteId, node, Liveness.Unknown, now));
                node.Deadline = null;
            }
            else if (online && node.State == Liveness.Unknown)
            {
                Schedule(key, node, now + _nodeTimeout);
            }
        }

        return transitions;
    }

    public void GatewayStatus(int lineId, string statusJson, DateTimeOffset now, int? protocolMinor = null)
    {
        AddLine(lineId);
        _gateways[lineId].StatusJson = statusJson;
        _gateways[lineId].LastSeen = now;
        _gateways[lineId].ProtocolMinor = protocolMinor ?? _gateways[lineId].ProtocolMinor;
    }

    public void GatewayLinkStats(int lineId, UsmsLinkStatsMessage stats, DateTimeOffset now)
    {
        AddLine(lineId);
        _gateways[lineId].LinkStats = stats;
        _gateways[lineId].LastSeen = now;
    }

    public void NodeLink(int lineId, byte nodeByteId, NodeLinkFact fact) => _links[(lineId, nodeByteId)] = fact;

    public NodeLinkFact? LinkOf(int lineId, byte nodeByteId) => _links.GetValueOrDefault((lineId, nodeByteId));

    public IReadOnlyList<(int LineId, byte NodeByteId, NodeLinkFact Fact)> NodeLinks() =>
        _links.Select(l => (l.Key.LineId, l.Key.NodeByteId, l.Value))
            .OrderBy(l => l.LineId).ThenBy(l => l.NodeByteId)
            .ToList();

    public IReadOnlyList<HealthTransition> Tick(DateTimeOffset now)
    {
        var transitions = new List<HealthTransition>();
        while (_deadlines.TryPeek(out var key, out var due) && due <= now)
        {
            _deadlines.Dequeue();
            if (!_nodes.TryGetValue(key, out var node))
            {
                continue;
            }

            node.QueuedAt = null;
            if (node.Deadline is not { } deadline)
            {
                continue;
            }

            if (deadline > now)
            {
                Schedule(key, node, deadline);
                continue;
            }

            node.Deadline = null;
            var gatewayOffline = _gateways.TryGetValue(key.LineId, out var gw) && gw.State == Liveness.Offline;
            if (!gatewayOffline && node.State != Liveness.Offline)
            {
                transitions.Add(Move(key.LineId, key.NodeByteId, node, Liveness.Offline, now));
            }
        }

        return transitions;
    }

    public IReadOnlyList<GatewayHealthSnapshot> Gateways() =>
        _gateways.Select(g => new GatewayHealthSnapshot(
                g.Key, g.Value.State, g.Value.LastSeen, g.Value.StatusJson, g.Value.ProtocolMinor, g.Value.LinkStats))
            .OrderBy(g => g.LineId)
            .ToList();

    public IReadOnlyList<NodeHealthSnapshot> Nodes() =>
        _nodes.Select(n => new NodeHealthSnapshot(n.Key.LineId, n.Key.NodeByteId, n.Value.State, n.Value.LastSeen, n.Value.LastStatus))
            .OrderBy(n => n.LineId).ThenBy(n => n.NodeByteId)
            .ToList();

    private void Schedule((int LineId, byte NodeByteId) key, NodeHealth node, DateTimeOffset deadline)
    {
        node.Deadline = deadline;
        if (node.QueuedAt is null)
        {
            _deadlines.Enqueue(key, deadline);
            node.QueuedAt = deadline;
        }
    }

    private static HealthTransition Move(int lineId, byte nodeByteId, NodeHealth node, Liveness to, DateTimeOffset now)
    {
        var transition = new HealthTransition(lineId, nodeByteId, node.State, to, now);
        node.State = to;
        return transition;
    }

    private sealed class GatewayHealth
    {
        public Liveness State = Liveness.Unknown;
        public DateTimeOffset? LastSeen;
        public string? StatusJson;
        public int? ProtocolMinor;
        public UsmsLinkStatsMessage? LinkStats;

        /// <summary>Lúc bắt đầu cửa sổ im lặng: bản tin gần nhất, lúc Station nối lại broker, hoặc lần kiểm đầu tiên.</summary>
        public DateTimeOffset? SilenceSince;
    }

    private sealed class NodeHealth
    {
        public Liveness State = Liveness.Unknown;
        public DateTimeOffset? LastSeen;
        public KeepAliveStatus? LastStatus;

        /// <summary>Hạn offline hiện tại; null khi không tính hạn (đã offline hoặc NM mất kết nối).</summary>
        public DateTimeOffset? Deadline;

        /// <summary>Thời điểm của mục đang nằm trong hàng đợi, null nếu node không có mục nào.</summary>
        public DateTimeOffset? QueuedAt;
    }
}
