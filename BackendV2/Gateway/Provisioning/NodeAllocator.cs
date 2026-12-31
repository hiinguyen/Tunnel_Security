using System.Net;
using BackendV2.Data;
using BackendV2.Models;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Gateway.Provisioning;

/// <summary>
/// Cấp số hiệu Node cho cả hai đường gia nhập (A1 ở cây <c>ts/</c> và <c>join</c> ở cây <c>usms/</c>). Mọi thao tác gắn, tách, xóa node
/// chạy trong <see cref="LockAsync"/> để hai đường không cấp trùng một số.
/// </summary>
public sealed class NodeAllocator
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IDisposable> LockAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        return new Releaser(_gate);
    }

    /// <summary>
    /// Số hiệu nhỏ nhất chưa từng dùng trên tuyến. Node đã xóa hoặc đã chuyển tuyến vẫn giữ số của mình, để lịch sử theo
    /// <c>L{k}-N{n}</c> không bao giờ trỏ nhầm sang thiết bị khác.
    /// </summary>
    public async Task<byte> NextFreeAsync(AppDbContext db, int lineId, CancellationToken ct)
    {
        var used = (await db.Nodes.IgnoreQueryFilters().Where(n => n.LineId == lineId && n.NodeByteId != null)
            .Select(n => n.NodeByteId!.Value).ToListAsync(ct)).ToHashSet();
        var free = Enumerable.Range(1, 254).Select(i => (byte)i).FirstOrDefault(i => !used.Contains(i));
        return free != 0 ? free : throw new InvalidOperationException($"Line {lineId} has no free node id; add a new line");
    }

    public static Node NewNode(int lineId, byte nodeByteId, string hardwareId)
    {
        var nodeId = DeviceIds.Node(lineId, nodeByteId);
        return new Node
        {
            Id = nodeId,
            Code = nodeId,
            Name = $"Node {nodeByteId} tuyến {lineId}",
            Description = string.Empty,
            LineId = lineId,
            NodeByteId = nodeByteId,
            HardwareId = hardwareId,
            IpAddress = AddressOf(lineId, nodeByteId).ToString(),
            Status = NodeStatus.Unknown
        };
    }

    /// <summary>Mọi node đều có camera: tạo bản ghi CAM-L{k}-N{n} nếu chưa có và gắn vào node.</summary>
    public static async Task EnsureCameraAsync(AppDbContext db, Node node, CancellationToken ct)
    {
        var cameraId = DeviceIds.Camera(node.LineId!.Value, node.NodeByteId!.Value);
        node.CameraId = cameraId;
        if (await db.Cameras.AnyAsync(c => c.Id == cameraId, ct))
        {
            return;
        }

        db.Cameras.Add(new Camera
        {
            Id = cameraId,
            Name = $"Camera {node.Name}",
            Description = string.Empty,
            NodeId = node.Id,
            Protocol = CameraProtocol.WebSocket,
            StreamUrl = $"/ws/camera/{cameraId}/view",
            Status = CameraStatus.Offline
        });
    }

    /// <summary>Quy hoạch IP theo docs mục 3: node n của tuyến k là 10.k.1.n.</summary>
    public static IPAddress AddressOf(int lineId, byte nodeByteId) => new([10, (byte)lineId, 1, nodeByteId]);

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        private SemaphoreSlim? _gate = gate;

        public void Dispose() => Interlocked.Exchange(ref _gate, null)?.Release();
    }
}
