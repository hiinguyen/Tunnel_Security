using System.Collections.Concurrent;
using LineGateway.Gi;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>
/// Chiều lên của hợp đồng v1.0 (cây <c>usms/</c>): đổi bản ghi GI theo bảng mã rồi đưa <c>meas</c>/<c>state</c> vào gói
/// <c>data</c> gộp, đăng ngay <c>event</c> (QoS 1, hạn sống 30 s), <c>raw</c> có giới hạn tần suất, <c>join</c> (giữ tới khi
/// thiết bị được gắn, gửi lại mỗi lần nối broker) và <c>node/{node}/link</c> giữ lại (đăng lại toàn bộ sau mỗi lần nối).
/// </summary>
public sealed class UsmsUplink(
    IMqttOut mqtt,
    ILineIdentity identity,
    Sequencer sequencer,
    CodeTableConverter converter,
    DataBatcher batcher,
    DropCounters drops,
    TimeProvider time,
    int rawPerMinute,
    ILogger<UsmsUplink> logger)
{
    public static readonly TimeSpan EventExpiry = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RawExpiry = TimeSpan.FromSeconds(30);

    /// <summary>Cỡ tối đa của byte bản ghi trong một <c>raw</c> (Phụ lục A Mục 5.5, 📐); vượt thì chỉ đếm.</summary>
    public const int MaxRawBytes = 1024;

    /// <summary>
    /// Yêu cầu gia nhập không được chào lại trong khoảng này thì thôi gửi lại (thiết bị đã đi, hoặc ID giả mạo).
    /// Thiết bị còn chờ vẫn chào định kỳ nên luôn được làm mới. Thay bằng "tới khi registry có mục" ở bước B9.
    /// </summary>
    public static readonly TimeSpan JoinTtl = TimeSpan.FromMinutes(10);

    /// <summary>Số yêu cầu gia nhập giữ tối đa, chặn bảng phình khi trên LAN có thiết bị giả mạo nhiều ID.</summary>
    public const int MaxPendingJoins = 256;

    private readonly ConcurrentDictionary<ushort, GiLinkFactUp> _links = new();
    private readonly ConcurrentDictionary<string, GiJoinRequestUp> _joins = new();
    private readonly object _rateGate = new();
    private DateTimeOffset _rateWindow;
    private int _rawInWindow;

    public async Task HandleAsync(GiUp up, CancellationToken ct)
    {
        switch (up)
        {
            case GiRecordUp record:
                await OnRecordAsync(record, ct);
                break;

            case GiLinkFactUp link:
                _links[link.Node] = link;
                await PublishLinkAsync(link, ct);
                break;

            case GiJoinRequestUp join:
                PruneJoins();
                if (_joins.Count >= MaxPendingJoins && !_joins.ContainsKey(join.PiUid))
                {
                    logger.LogWarning("[Usms] more than {Max} pending joins, {Uid} not tracked", MaxPendingJoins, join.PiUid);
                }
                else
                {
                    _joins[join.PiUid] = join;
                }

                await PublishJoinAsync(join, ct);
                break;

            case GiAssignmentResultUp { Accepted: true } assigned:
                _joins.TryRemove(assigned.PiUid, out _);
                break;
        }
    }

    /// <summary>Sau mỗi lần nối broker: đăng lại toàn bộ <c>link</c> và mọi <c>join</c> còn chờ.</summary>
    public async Task RepublishAsync(CancellationToken ct)
    {
        foreach (var link in _links.Values.OrderBy(l => l.Node))
        {
            await PublishLinkAsync(link, ct);
        }

        PruneJoins();
        foreach (var join in _joins.Values)
        {
            await PublishJoinAsync(join, ct);
        }
    }

    private void PruneJoins()
    {
        var cutoff = time.GetUtcNow() - JoinTtl;
        foreach (var stale in _joins.Values.Where(j => j.ReceivedAt < cutoff).ToList())
        {
            _joins.TryRemove(stale.PiUid, out _);
        }
    }

    /// <summary>Định kỳ: đăng lại <c>link</c> để Station không phải dựa hoàn toàn vào bản giữ lại.</summary>
    public async Task RepublishLinksAsync(CancellationToken ct)
    {
        foreach (var link in _links.Values.OrderBy(l => l.Node))
        {
            await PublishLinkAsync(link, ct);
        }
    }

    private async Task OnRecordAsync(GiRecordUp record, CancellationToken ct)
    {
        // ĐQĐ 8: không gửi bù. Bản ghi có mốc nguồn quá cũ bị bỏ và đếm.
        if (record.IsBackfill)
        {
            drops.Add(DropCounters.Backfill);
            return;
        }

        var converted = converter.Convert(record);
        foreach (var item in converted.Data)
        {
            batcher.Add(item);
        }

        if (converted.Events.Count > 0)
        {
            await PublishEventsAsync(converted.Events, ct);
        }

        foreach (var raw in converted.Raw)
        {
            await PublishRawAsync(raw, ct);
        }

        if (converted.NonFinite > 0)
        {
            drops.Add(DropCounters.NonFinite, converted.NonFinite);
        }
    }

    private Task PublishEventsAsync(IReadOnlyList<UsmsItem> items, CancellationToken ct) =>
        PublishAsync(line => new UsmsItemsMessage { CodeTable = converter.Table.Version, Items = [.. items] },
            (station, line) => UsmsTopics.Event(station, line), atLeastOnce: true, retain: false, EventExpiry, items.Count, ct);

    private Task PublishRawAsync(UsmsRawMessage raw, CancellationToken ct)
    {
        if (raw.Bytes.Length > MaxRawBytes)
        {
            drops.Add(DropCounters.RawSize);
            return Task.CompletedTask;
        }

        if (!TakeRawToken())
        {
            drops.Add(DropCounters.RawRate);
            return Task.CompletedTask;
        }

        return PublishAsync(_ => raw, (station, line) => UsmsTopics.Raw(station, line), atLeastOnce: true, retain: false, RawExpiry, 1, ct);
    }

    private Task PublishLinkAsync(GiLinkFactUp link, CancellationToken ct) =>
        PublishAsync(_ => new UsmsLinkMessage
        {
            Lan = Text(link.Lan),
            LanChangedAt = link.LanChangedAt?.ToUnixTimeMilliseconds(),
            Rs485 = Text(link.Rs485),
            Rs485ChangedAt = link.Rs485ChangedAt?.ToUnixTimeMilliseconds(),
            Ip = link.IpAddress,
            UidLan = link.UidSeenOnLan,
            UidRs485 = link.UidSeenOnRs485
        }, (station, line) => UsmsTopics.NodeLink(station, line, link.Node), atLeastOnce: false, retain: true, null, 1, ct);

    /// <summary><c>join</c> QoS 1 không hạn sống; mất broker thì vẫn giữ trong <see cref="_joins"/> để gửi khi nối lại.</summary>
    private Task PublishJoinAsync(GiJoinRequestUp join, CancellationToken ct) =>
        PublishAsync(_ => new UsmsJoinMessage
        {
            PiUid = join.PiUid,
            NhUid = join.NhUid,
            Reason = (int)join.Reason,
            PreviousNode = join.PreviousNode,
            Ip = join.IpAddress,
            FirstHello = join.FirstHello.ToUnixTimeMilliseconds(),
            HelloCount = join.HelloCount
        }, (station, line) => UsmsTopics.Join(station, line), atLeastOnce: true, retain: false, null, 0, ct);

    private async Task PublishAsync<T>(Func<int, T> build, Func<string, int, string> topic, bool atLeastOnce, bool retain,
        TimeSpan? expiry, int dropWeight, CancellationToken ct) where T : UsmsUpMessage
    {
        if (identity is not { LineId: { } line, StationCode: { } station } || !mqtt.IsConnected)
        {
            drops.Add(DropCounters.NoBroker, dropWeight);
            return;
        }

        var message = sequencer.Stamp(build(line), line);
        if (!await mqtt.TryPublishAsync(new MqttOut(topic(station, line), UsmsJson.Serialize(message), atLeastOnce, retain, expiry), ct))
        {
            drops.Add(DropCounters.NoBroker, dropWeight);
            logger.LogDebug("[Usms] {Type} not published (broker unavailable)", typeof(T).Name);
        }
    }

    private bool TakeRawToken()
    {
        lock (_rateGate)
        {
            var now = time.GetUtcNow();
            if (now - _rateWindow >= TimeSpan.FromMinutes(1))
            {
                _rateWindow = now;
                _rawInWindow = 0;
            }

            return ++_rawInWindow <= rawPerMinute;
        }
    }

    private static string Text(LinkState state) => state switch
    {
        LinkState.Up => UsmsValues.Up,
        LinkState.Down => UsmsValues.Down,
        _ => UsmsValues.Unknown
    };
}
