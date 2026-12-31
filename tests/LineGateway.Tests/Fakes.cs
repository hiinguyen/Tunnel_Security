using System.Net;
using LineGateway;
using LineGateway.Gi;
using LineGateway.LineComms;
using WireProtocol;

namespace LineGateway.Tests;

/// <summary>Ghi lại mọi bản ghi GI chiều lên mà phiên phát ra.</summary>
internal sealed class FakeGiSink : IGiSink
{
    private readonly List<GiUp> _emitted = [];
    private readonly Dictionary<uint, (DateTimeOffset First, int Count)> _hellos = [];

    public void Emit(GiUp up)
    {
        lock (_emitted) _emitted.Add(up);
    }

    public (DateTimeOffset First, int Count) Hello(uint physicalId, DateTimeOffset now)
    {
        lock (_hellos)
        {
            var next = _hellos.TryGetValue(physicalId, out var seen) ? (seen.First, seen.Count + 1) : (now, 1);
            _hellos[physicalId] = next;
            return next;
        }
    }

    public void ForgetHello(uint physicalId)
    {
        lock (_hellos) _hellos.Remove(physicalId);
    }

    /// <summary>Bản sao an toàn luồng, cho test đọc khi tác vụ lệnh của phiên còn đang ghi.</summary>
    public List<GiUp> Snapshot()
    {
        lock (_emitted) return [.. _emitted];
    }

    public List<T> Of<T>() where T : GiUp => Snapshot().OfType<T>().ToList();

    public List<GiCommandResultUp> Results(Guid id) => Of<GiCommandResultUp>().Where(r => r.CommandId == id).ToList();
}

internal sealed class FakeLink(string ip) : INodeLink
{
    private readonly List<(NodeCommand Command, byte Node, byte[] Payload)> _sent = [];

    public IPAddress RemoteAddress { get; } = IPAddress.Parse(ip);
    public bool Closed { get; private set; }

    public List<(NodeCommand Command, byte Node, byte[] Payload)> Sent
    {
        get { lock (_sent) return [.. _sent]; }
    }

    public Task SendAsync(NodeCommand command, byte nodeId, byte[] payload, CancellationToken ct)
    {
        lock (_sent) _sent.Add((command, nodeId, payload));
        return Task.CompletedTask;
    }

    public void Close() => Closed = true;
}

internal sealed class FakeSink : ICameraSink
{
    public List<(byte Node, byte[] Jpeg)> Frames { get; } = [];
    public List<(byte Node, string Json)> Detections { get; } = [];

    public void PostFrame(byte nodeId, byte[] jpeg) { lock (Frames) Frames.Add((nodeId, jpeg)); }

    public void PostDetections(byte nodeId, string json) { lock (Detections) Detections.Add((nodeId, json)); }
}

internal static class TestSessions
{
    /// <summary>Đưa một phiên ở địa chỉ <paramref name="ip"/> tới trạng thái Bound với Node ID cho trước.</summary>
    public static async Task<GsanSession> BindAsync(NodeSessionTable table, string ip, byte nodeId, uint phys = 0x01020304,
        IGiSink? sink = null, TimeProvider? time = null, INodeLink? link = null)
    {
        var session = new GsanSession(link ?? new FakeLink(ip), sink ?? new FakeGiSink(), table, time ?? TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<GsanSession>.Instance);
        await session.OnNodeFrameAsync(new WireFrame(0xA1, 0, GsanJoin.EncodeRequest(phys)), default);
        await session.OnChallengeAsync(1, default);
        await session.OnNodeFrameAsync(new WireFrame(0xA1, 0, GsanJoin.EncodeResponse(2)), default);
        await session.OnAssignAsync(nodeId, default);
        await session.OnNodeFrameAsync(new WireFrame(0xA3, nodeId, GsanJoin.AssignmentOk), default);
        return session;
    }

    /// <summary>Chờ điều kiện do tác vụ nền của phiên tạo ra (đồng hồ thật, tối đa 5 s).</summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(5, cts.Token);
        }
    }
}
