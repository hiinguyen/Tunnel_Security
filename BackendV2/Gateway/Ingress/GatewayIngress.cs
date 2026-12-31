using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using BackendV2.Gateway.Alerts;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Ingestion;
using BackendV2.Gateway.Mqtt;
using BackendV2.Gateway.Provisioning;
using BackendV2.Models;
using Microsoft.Extensions.Options;
using WireProtocol;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace BackendV2.Gateway.Ingress;

/// <summary>
/// Cửa vào Phần 1 của Station cho hợp đồng v1.0 (Kế hoạch refactor Mục 2.2, B5), là <see cref="IMqttMessageHandler"/> khi
/// <c>Contract:Mode = V1</c>. Mỗi bản tin <c>usms/{station}/gw/{gw}/...</c> đi qua: tuyến phải đang hoạt động, phong bì v1.0
/// (<see cref="EnvelopeParser"/>), bỏ bản lặp QoS 1 (<see cref="DuplicateFilter"/>), rồi tới từng mục. Mốc nhận đóng đúng một
/// lần ở đầu <see cref="HandleAsync"/>; <c>ts</c> của phong bì và <c>t</c> của mục không bao giờ làm mốc đo.
/// Không ghép đôi, không chờ, không sắp lại thứ tự: nơi dùng chậm không chặn nơi khác (hàng đợi nằm ở
/// <c>MqttConnectionService</c>). Mọi kết cục có bộ đếm riêng (<see cref="IngressCounters"/>).
/// Phần cây <c>ts/</c> còn dùng tới B9/B11 (gia nhập Node chưa gắn, cấp tuyến, trạng thái Gateway cũ) giao cho bộ xử lý cũ.
/// </summary>
public sealed class GatewayIngress : IMqttMessageHandler
{
    private const int MaxPayloadBytes = 1 << 20;
    private const int MaxWarningKeys = 10_000;
    private const int MaxLoggedText = 32;

    /// <summary>Đủ cho một khung GSAN dài nhất (nội dung 16 KiB); phần dài hơn bị cắt để Gateway lỗi không làm đầy RAM và đĩa.</summary>
    private const int MaxStoredRawBytes = 17 * 1024;
    private static readonly TimeSpan WarningInterval = TimeSpan.FromMinutes(1);

    private readonly TopologyCache _topology;
    private readonly IGatewayHealth _health;
    private readonly IMeasurementIngestion _ingestion;
    private readonly ICommandStateSink _commands;
    private readonly IAlertSink _alerts;
    private readonly IRawPacketSink _rawPackets;
    private readonly IRegistrySink _registry;
    private readonly ILegacyMessageHandler _legacy;
    private readonly IngressCounters _counters;
    private readonly DuplicateFilter _duplicates;
    private readonly string _station;
    private readonly TimeProvider _time;
    private readonly ILogger<GatewayIngress> _logger;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastWarning = new();

    public GatewayIngress(
        TopologyCache topology,
        IGatewayHealth health,
        IMeasurementIngestion ingestion,
        ICommandStateSink commands,
        IAlertSink alerts,
        IRawPacketSink rawPackets,
        IRegistrySink registry,
        ILegacyMessageHandler legacy,
        IngressCounters counters,
        DuplicateFilter duplicates,
        IOptions<StationOptions> station,
        TimeProvider time,
        ILogger<GatewayIngress> logger)
    {
        _topology = topology;
        _health = health;
        _ingestion = ingestion;
        _commands = commands;
        _alerts = alerts;
        _rawPackets = rawPackets;
        _registry = registry;
        _legacy = legacy;
        _counters = counters;
        _duplicates = duplicates;
        _station = station.Value.Id;
        _time = time;
        _logger = logger;
    }

    public async Task HandleAsync(string topic, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (!topic.StartsWith(UsmsTopics.Root + "/", StringComparison.Ordinal))
        {
            await _legacy.HandleAsync(topic, payload, ct);
            return;
        }

        var receivedAt = _time.GetUtcNow(); // Mốc nhận: đóng một lần, đồng hồ PC.
        if (!UsmsTopics.TryParse(topic, out var address))
        {
            _counters.Increment(IngressOutcome.UnknownKind);
            WarnThrottled(receivedAt, $"topic:{topic}", "[Ingress] Ignoring unexpected topic {Topic}", Truncate(topic, 128));
            return;
        }

        if (address.Station != _station)
        {
            _counters.Increment(IngressOutcome.WrongStation);
            WarnThrottled(receivedAt, $"station:{address.Station}", "[Ingress] Ignoring traffic for station {Station}, this is {Own}",
                address.Station, _station);
            return;
        }

        // Chiều xuống (cmd, registry) do chính Station đăng, quay lại qua wildcard: bỏ qua, không phải bản tin lỗi.
        if (!UsmsTopics.IsUplink(address.Kind))
        {
            return;
        }

        if (!_topology.IsActiveLine(address.Gateway))
        {
            _counters.Increment(IngressOutcome.UnknownGateway);
            WarnThrottled(receivedAt, $"line:{address.Gateway}", "[Ingress] Ignoring traffic from gateway {Line} which is not provisioned",
                address.Gateway);
            return;
        }

        await HandleUplinkAsync(address, payload, receivedAt);
    }

    private async Task HandleUplinkAsync(UsmsTopicAddress address, ReadOnlyMemory<byte> payload, DateTimeOffset receivedAt)
    {
        var gw = address.Gateway;
        if (payload.Length > MaxPayloadBytes || !EnvelopeParser.TryOpen(payload, out var document))
        {
            _health.OnGatewayTraffic(gw); // Có byte từ Gateway tới: còn sống, dù không đọc được.
            Drop(receivedAt, IngressOutcome.Undecodable, gw, address.Kind, "not a JSON object");
            return;
        }

        using (document)
        {
            var root = document!.RootElement;
            var isOfflineStatus = address.Kind == UsmsTopicKind.Status && IsOfflineState(root);

            // LWT {"state":"offline"} không có khoá chung (Phụ lục A Mục 4); chỉ được nhận trên topic status.
            if (isOfflineStatus && !EnvelopeParser.HasAnyCommonKey(root))
            {
                _counters.Increment(IngressOutcome.Accepted);
                _health.OnGatewayState(gw, false);
                return;
            }

            if (!isOfflineStatus)
            {
                _health.OnGatewayTraffic(gw);
            }

            var outcome = EnvelopeParser.Validate(root, gw, out var info);
            if (outcome != EnvelopeOutcome.Ok)
            {
                DropEnvelope(receivedAt, outcome, root, gw, address.Kind);
                return;
            }

            if (_duplicates.IsDuplicate(gw, info.Boot, info.Seq, receivedAt))
            {
                _counters.Increment(IngressOutcome.Duplicate);
                return;
            }
        }

        await DispatchAsync(address, payload, receivedAt);
    }

    private async Task DispatchAsync(UsmsTopicAddress address, ReadOnlyMemory<byte> payload, DateTimeOffset receivedAt)
    {
        var gw = address.Gateway;
        switch (address.Kind)
        {
            case UsmsTopicKind.Data or UsmsTopicKind.Event when TryRead(payload, out UsmsItemsMessage? items, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                await HandleItemsAsync(gw, items!, receivedAt);
                break;

            case UsmsTopicKind.Status when TryRead(payload, out UsmsStatusMessage? status, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                HandleStatus(gw, status!, receivedAt);
                break;

            case UsmsTopicKind.NodeLink when TryRead(payload, out UsmsLinkMessage? link, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                HandleNodeLink(gw, address.Node!.Value, link!, receivedAt);
                break;

            case UsmsTopicKind.LinkStats when TryRead(payload, out UsmsLinkStatsMessage? stats, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                _health.OnLinkStats(gw, stats!, receivedAt);
                break;

            case UsmsTopicKind.Raw when TryRead(payload, out UsmsRawMessage? raw, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                HandleRaw(gw, raw!, receivedAt);
                break;

            case UsmsTopicKind.Join when TryRead(payload, out UsmsJoinMessage? join, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                HandleJoin(gw, join!, receivedAt);
                break;

            case UsmsTopicKind.CommandState when TryRead(payload, out UsmsCommandStateMessage? state, receivedAt, address):
                _counters.Increment(IngressOutcome.Accepted);
                _commands.OnCommandState(gw, state!);
                break;
        }
    }

    // ---- mục của data và event ----

    private async Task HandleItemsAsync(int gw, UsmsItemsMessage message, DateTimeOffset receivedAt)
    {
        foreach (var item in message.Items ?? [])
        {
            if (item is null)
            {
                continue;
            }

            // Node không có trong danh sách đã duyệt (kể cả số hiệu > 255, chưa có chỗ trong mô hình hiện tại): bỏ riêng mục đó.
            if (item.Node > byte.MaxValue || !_topology.TryGetNode(gw, (byte)item.Node, out var node))
            {
                _counters.Increment(IngressOutcome.UnapprovedNode);
                WarnThrottled(receivedAt, $"unapproved:{gw}:{item.Node}",
                    "[Ingress] L{Line}: item from node {Node} which is not approved, dropped", gw, item.Node);
                continue;
            }

            switch (item.Kind)
            {
                case UsmsValues.Measurement:
                    await HandleMeasurementAsync(node, item, receivedAt);
                    break;

                case UsmsValues.State:
                    HandleState(node, item, receivedAt);
                    break;

                case UsmsValues.Event or UsmsValues.EdgeAi:
                    HandleEvent(node, item, receivedAt);
                    break;

                default:
                    _counters.Increment(IngressOutcome.UnknownKind);
                    WarnThrottled(receivedAt, $"kind:{gw}:{Truncate(item.Kind, MaxLoggedText)}",
                        "[Ingress] {Node}: unknown item kind '{Kind}', dropped", node.NodeId, Truncate(item.Kind, MaxLoggedText));
                    break;
            }
        }
    }

    private async Task HandleMeasurementAsync(NodeEntry node, UsmsItem item, DateTimeOffset receivedAt)
    {
        var measurements = new List<DecodedMeasurement>();
        foreach (var m in item.Measures ?? [])
        {
            if (m is null)
            {
                continue;
            }

            if (!CodeTable.Default.TryGetQuantity(m.Code, out var quantity)
                || !SensorFrameDecoder.Profiles.TryGetValue(quantity.Name, out var profile))
            {
                _counters.Increment(IngressOutcome.UnknownCode);
                WarnThrottled(receivedAt, $"code:{node.LineId}:{m.Code}",
                    "[Ingress] {Node}: unknown quantity code {Code}, value dropped", node.NodeId, m.Code);
                continue;
            }

            if (!double.IsFinite(m.Value))
            {
                _counters.Increment(IngressOutcome.BadValue);
                WarnThrottled(receivedAt, $"finite:{node.NodeId}", "[Ingress] {Node}: non-finite value, sensor may be faulty", node.NodeId);
                continue;
            }

            measurements.Add(new DecodedMeasurement(
                quantity.Name, quantity.Tlv, m.Ordinal, m.Value, profile.Description, m.Detail?.ToJsonString()));
        }

        _health.OnNodeSeen(node.LineId, node.NodeByteId);
        if (measurements.Count > 0)
        {
            await _ingestion.HandleItemsAsync(node, measurements, MeasuredAt(item, receivedAt));
        }
    }

    /// <summary>Mốc nguồn <c>ts_src</c> chỉ dùng khi hợp lý (cùng quy tắc khung A7), ngoài ra là mốc nhận của PC.</summary>
    private static DateTimeOffset MeasuredAt(UsmsItem item, DateTimeOffset receivedAt)
    {
        if (item.SourceTs is { } millis && TryFromMillis(millis, out var source)
            && source >= receivedAt - SensorFrameDecoder.MaxBacklog && source <= receivedAt + SensorFrameDecoder.MaxClockSkew)
        {
            return source;
        }

        return receivedAt;
    }

    private static bool TryFromMillis(long millis, out DateTimeOffset at)
    {
        const long MinMillis = -62_135_596_800_000;
        const long MaxMillis = 253_402_300_799_999;
        at = default;
        if (millis is < MinMillis or > MaxMillis)
        {
            return false;
        }

        at = UsmsJson.FromMillis(millis);
        return true;
    }

    /// <summary>
    /// Mục <c>state</c> (khối <c>pi</c>, nhịp tim Node): <c>st</c> = <c>{"pwr","err","cpu_temp"}</c>, đưa vào sức khoẻ như A4.
    /// Pin không có trên đường này nên là NaN ("không biết", như node không có pin).
    /// </summary>
    private void HandleState(NodeEntry node, UsmsItem item, DateTimeOffset receivedAt)
    {
        KeepAliveStatus? status = null;
        if (item.State is null)
        {
            _counters.Increment(IngressOutcome.Undecodable);
            WarnThrottled(receivedAt, $"state:{node.NodeId}", "[Ingress] {Node}: state item without 'st'", node.NodeId);
        }
        else if (TryParseState(item.State, out var parsed))
        {
            status = parsed;
        }
        else
        {
            _counters.Increment(IngressOutcome.UnknownCode);
            WarnThrottled(receivedAt, $"state:{node.NodeId}", "[Ingress] {Node}: unreadable state item, power/error ignored", node.NodeId);
        }

        _health.OnNodeSeen(node.LineId, node.NodeByteId, status);
    }

    private static bool TryParseState(JsonObject st, out KeepAliveStatus? status)
    {
        status = null;
        if (st["pwr"] is not JsonValue pwr || !pwr.TryGetValue<string>(out var power) || !TryParsePower(power, out var state))
        {
            return false;
        }

        var errors = 0;
        if (st["err"] is { } err && (err is not JsonValue value || !value.TryGetValue(out errors) || errors is < 0 or > byte.MaxValue))
        {
            return false;
        }

        status = new KeepAliveStatus(float.NaN, state, (NodeErrorFlags)(byte)errors, []);
        return true;
    }

    private static bool TryParsePower(string? text, out NodePowerState state)
    {
        (var known, state) = text switch
        {
            "off" => (true, NodePowerState.Off),
            "sleep" => (true, NodePowerState.Sleep),
            "on" => (true, NodePowerState.On),
            "busy" => (true, NodePowerState.Busy),
            _ => (false, default)
        };
        return known;
    }

    /// <summary>
    /// <c>evt</c> và <c>ai</c>: phân loại rồi giao cho cảnh báo. Mốc của tín hiệu theo cùng quy tắc với số đo.
    /// </summary>
    private void HandleEvent(NodeEntry node, UsmsItem item, DateTimeOffset receivedAt)
    {
        _counters.Increment(IngressOutcome.Event);
        _health.OnNodeSeen(node.LineId, node.NodeByteId);
        if (item.Kind == UsmsValues.Event)
        {
            _logger.LogInformation("[Ingress] {Node}: event code={Code} blk={Block} args={Args}",
                node.NodeId, item.Code, Truncate(item.Block, MaxLoggedText), item.Args?.ToJsonString());
        }
        else
        {
            _logger.LogInformation("[Ingress] {Node}: ai event blk={Block} ai={Ai}",
                node.NodeId, Truncate(item.Block, MaxLoggedText), item.Ai?.ToJsonString());
        }

        if (FieldEventClassifier.Classify(node, item, MeasuredAt(item, receivedAt)) is { } signal)
        {
            _alerts.Post(signal);
        }
    }

    // ---- status, link, raw, join ----

    private void HandleStatus(int gw, UsmsStatusMessage status, DateTimeOffset receivedAt)
    {
        switch (status.State)
        {
            case UsmsValues.Online:
                _health.OnGatewayState(gw, true);
                _health.OnGatewayStatus(gw, status);
                if (status.RegistryRevision is { } revision)
                {
                    _registry.OnReportedRevision(gw, revision, receivedAt);
                }

                break;

            case UsmsValues.Offline:
                _health.OnGatewayState(gw, false);
                break;

            default:
                _counters.Increment(IngressOutcome.Undecodable);
                WarnThrottled(receivedAt, $"state:{gw}", "[Ingress] L{Line}: unknown gateway state '{State}'", gw, Truncate(status.State, MaxLoggedText));
                break;
        }
    }

    private void HandleNodeLink(int gw, ushort node, UsmsLinkMessage link, DateTimeOffset receivedAt)
    {
        if (node > byte.MaxValue || !_topology.TryGetNode(gw, (byte)node, out _))
        {
            _counters.Increment(IngressOutcome.UnapprovedNode);
            WarnThrottled(receivedAt, $"unapproved:{gw}:{node}",
                "[Ingress] L{Line}: link fact of node {Node} which is not approved, dropped", gw, node);
            return;
        }

        _health.OnNodeLink(gw, (byte)node, link, receivedAt);
    }

    private void HandleRaw(int gw, UsmsRawMessage raw, DateTimeOffset receivedAt)
    {
        var counter = IngressOutcome.Raw(raw.Reason);
        _counters.Increment(counter);

        _rawPackets.Enqueue(new RawPacket
        {
            ReceivedAt = receivedAt.UtcDateTime,
            LineId = gw,
            Node = raw.Node,
            CodeTable = raw.CodeTable,
            Reason = counter["raw:".Length..],
            Bytes = raw.Bytes is { Length: > MaxStoredRawBytes } large ? large[..MaxStoredRawBytes] : raw.Bytes ?? []
        });
        WarnThrottled(receivedAt, $"raw:{gw}:{raw.Node}:{counter}",
            "[Ingress] L{Line}: raw bytes from node {Node}, reason {Reason}, {Length} bytes",
            gw, raw.Node, counter["raw:".Length..], raw.Bytes?.Length ?? 0);
    }

    private void HandleJoin(int gw, UsmsJoinMessage join, DateTimeOffset receivedAt)
    {
        _counters.Increment(IngressOutcome.Join);
        _logger.LogInformation("[Ingress] L{Line}: join request pi_uid={PiUid} nh_uid={NhUid} reason={Reason} ip={Ip} hello={Hello}",
            gw, Truncate(join.PiUid, MaxLoggedText), Truncate(join.NhUid, MaxLoggedText), join.Reason, Truncate(join.Ip, MaxLoggedText), join.HelloCount);
        _registry.OnJoin(gw, join, receivedAt);
    }

    // ---- loại bỏ và cảnh báo ----

    private void DropEnvelope(DateTimeOffset receivedAt, EnvelopeOutcome outcome, JsonElement root, int gw, UsmsTopicKind kind)
    {
        switch (outcome)
        {
            case EnvelopeOutcome.VersionMismatch:
                _counters.Increment(IngressOutcome.VersionMismatch);
                var version = root.TryGetProperty("v", out var v) && v.ValueKind == JsonValueKind.String
                    ? Truncate(v.GetString(), 16)
                    : null;
                WarnThrottled(receivedAt, $"version:{gw}",
                    "[Ingress] L{Line}: lệch phiên bản hợp đồng, Gateway gửi v={Version}, Station hiểu {Supported}; bản tin bị bỏ",
                    gw, version, UsmsVersion.Current);
                break;

            case EnvelopeOutcome.MissingKey:
                Drop(receivedAt, IngressOutcome.MissingKey, gw, kind, "missing common key (v, gw, boot, seq, ts)");
                break;

            case EnvelopeOutcome.GatewayMismatch:
                Drop(receivedAt, IngressOutcome.GatewayMismatch, gw, kind, "gw in payload differs from gw in topic");
                break;

            default:
                Drop(receivedAt, IngressOutcome.Undecodable, gw, kind, "common key has the wrong type");
                break;
        }
    }

    private void Drop(DateTimeOffset receivedAt, string outcome, int gw, UsmsTopicKind kind, string reason)
    {
        _counters.Increment(outcome);
        WarnThrottled(receivedAt, $"{outcome}:{gw}:{kind}", "[Ingress] L{Line} {Kind}: dropped ({Outcome}): {Reason}", gw, kind, outcome, reason);
    }

    private bool TryRead<T>(ReadOnlyMemory<byte> payload, out T? message, DateTimeOffset receivedAt, UsmsTopicAddress address)
        where T : class
    {
        if (UsmsJson.TryDeserialize(payload.Span, out message, out var error))
        {
            return true;
        }

        Drop(receivedAt, IngressOutcome.Undecodable, address.Gateway, address.Kind, Truncate(error, 80) ?? "unreadable");
        return false;
    }

    private static bool IsOfflineState(JsonElement root) =>
        root.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String
        && state.GetString() == UsmsValues.Offline;

    private static string? Truncate(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

    private void WarnThrottled(DateTimeOffset now, string key, string message, params object?[] args)
    {
        if (_lastWarning.TryGetValue(key, out var last) && now - last < WarningInterval)
        {
            return;
        }

        // Khoá có thể chứa chuỗi do Gateway gửi tới: giới hạn kích thước để không phình vô hạn.
        if (_lastWarning.Count >= MaxWarningKeys)
        {
            _lastWarning.Clear();
        }

        _lastWarning[key] = now;
#pragma warning disable CA2254 // Template được truyền từ chỗ gọi, luôn là hằng số.
        _logger.LogWarning(message, args);
#pragma warning restore CA2254
    }
}
