using BackendV2.Data;
using BackendV2.Gateway.Alerts;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Realtime;
using BackendV2.Models;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Gateway.Provisioning;

/// <summary>
/// Quyết định của người vận hành về thiết bị và node: duyệt, từ chối, thu hồi, xóa. Xóa node và thu hồi thiết bị là một việc:
/// node ngừng được nhận ngay, bản ghi và lịch sử được giữ, số hiệu không cấp lại, và Gateway được báo qua <c>registry</c>.
/// Ném <see cref="KeyNotFoundException"/> khi không tìm thấy, <see cref="InvalidOperationException"/> khi trạng thái không cho phép.
/// </summary>
public sealed class NodeLifecycleService(
    IServiceScopeFactory scopeFactory,
    NodeAllocator allocator,
    RegistryPublisher registry,
    TopologyCache topology,
    DeviceHealthService health,
    IAlertSink alerts,
    RealtimeNotifier notifier,
    TimeProvider time,
    ILogger<NodeLifecycleService> logger)
{
    /// <param name="replaceNode">Số hiệu node mà thiết bị này thay thế (thay mạch); null thì cấp số mới khi thiết bị chưa có node.</param>
    /// <param name="expectedNhUid">Mã mạch Nhúng người duyệt đã xem; khác với yêu cầu mới nhất thì từ chối để họ xem lại. Null thì không so.</param>
    public async Task<NodeRegistration> ApproveAsync(Guid id, byte? replaceNode, string? expectedNhUid, string actor, CancellationToken ct)
    {
        NodeRegistration registration;
        Node node;
        using (await allocator.LockAsync(ct))
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            registration = await FindAsync(db, id, ct);
            if (registration is { Decision: RegistrationDecision.Approved, IsAwaitingDecision: false })
            {
                throw new InvalidOperationException("Device is already approved");
            }

            if (expectedNhUid is not null && expectedNhUid != registration.RequestedNhUid)
            {
                throw new InvalidOperationException("The request changed since it was reviewed, check it again");
            }

            await EnsureNotApprovedElsewhereAsync(db, registration, ct);
            node = await ResolveNodeAsync(db, registration, replaceNode, actor, ct);
            node.HardwareId = registration.PiUid;
            registration.NodeByteId = node.NodeByteId;
            registration.NodeId = node.Id;
            registration.NhUid = registration.RequestedNhUid;
            registration.RejectedNhUid = null;
            Decide(registration, RegistrationDecision.Approved, actor);
            await db.SaveChangesAsync(ct);
            topology.UpsertNode(new NodeEntry(node.LineId!.Value, node.NodeByteId!.Value, node.Id, null));
        }

        registry.RequestPublish(registration.LineId, immediately: false);
        logger.LogInformation("[Registry] L{Line}: {PiUid} approved as {Node} by {Actor}", registration.LineId, registration.PiUid, node.Id, actor);
        await notifier.BroadcastAsync(RealtimeNotifier.NodeJoined,
            new { lineId = registration.LineId, nodeByteId = node.NodeByteId, nodeId = node.Id });
        return registration;
    }

    /// <summary>
    /// Từ chối yêu cầu đang chờ; đúng yêu cầu đó không được hỏi lại. Thiết bị đã duyệt xin thay mạch thì vẫn là đã duyệt với mạch cũ.
    /// </summary>
    public async Task<NodeRegistration> RejectAsync(Guid id, string actor, CancellationToken ct)
    {
        using var allocation = await allocator.LockAsync(ct);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var registration = await FindAsync(db, id, ct);
        if (!registration.IsAwaitingDecision)
        {
            throw new InvalidOperationException("Device is not waiting for a decision");
        }

        if (registration.Decision == RegistrationDecision.Approved)
        {
            registration.RejectedNhUid = registration.RequestedNhUid;
            registration.IsAwaitingDecision = false;
        }
        else
        {
            Decide(registration, RegistrationDecision.Rejected, actor);
        }

        await db.SaveChangesAsync(ct);
        registry.RequestPublish(registration.LineId, immediately: false);
        return registration;
    }

    public async Task<NodeRegistration> RevokeAsync(Guid id, string actor, CancellationToken ct)
    {
        using var allocation = await allocator.LockAsync(ct);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var registration = await FindAsync(db, id, ct);
        if (registration.Decision != RegistrationDecision.Approved)
        {
            throw new InvalidOperationException("Only an approved device can be revoked");
        }

        var node = await db.Nodes.FirstOrDefaultAsync(n => n.Id == registration.NodeId, ct)
                   ?? throw new InvalidOperationException($"Node {registration.NodeId} of this device no longer exists");
        await RemoveAsync(db, node, actor, ct);
        return registration;
    }

    /// <summary>Xóa mềm một node (kèm thu hồi thiết bị của nó). False khi không có node đang dùng nào mang mã này.</summary>
    public async Task<bool> DeleteNodeAsync(string nodeId, string actor, CancellationToken ct)
    {
        using var allocation = await allocator.LockAsync(ct);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Nodes.FirstOrDefaultAsync(n => n.Id == nodeId, ct) is not { } node)
        {
            return false;
        }

        await RemoveAsync(db, node, actor, ct);
        return true;
    }

    /// <summary>
    /// Quản trị viên xác nhận danh sách trong CSDL là đúng sau khi CSDL được phục hồi (Phụ lục A Mục 7): cấp <c>rev</c> lớn hơn số
    /// hiện trường đang áp rồi đăng lại.
    /// </summary>
    public async Task ConfirmRegistryAsync(int lineId, CancellationToken ct)
    {
        using (await allocator.LockAsync(ct))
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var line = await db.LineRegistries.FirstOrDefaultAsync(l => l.LineId == lineId, ct);
            if (line is not { NeedsReconcile: true })
            {
                throw new InvalidOperationException($"Line {lineId} is not waiting for reconciliation");
            }

            line.Rev = NodeRegistry.NextRevision(line);
            line.NeedsReconcile = false;
            await foreach (var registration in db.NodeRegistrations
                               .Where(r => r.LineId == lineId && r.Decision != RegistrationDecision.None).AsAsyncEnumerable().WithCancellation(ct))
            {
                registration.DecisionRev = line.Rev;
            }

            await db.SaveChangesAsync(ct);
        }

        registry.RequestPublish(lineId, immediately: true);
    }

    private static async Task<NodeRegistration> FindAsync(AppDbContext db, Guid id, CancellationToken ct) =>
        await db.NodeRegistrations.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new KeyNotFoundException($"Registration {id} not found");

    private static async Task EnsureNotApprovedElsewhereAsync(AppDbContext db, NodeRegistration registration, CancellationToken ct)
    {
        var other = await db.NodeRegistrations.AsNoTracking().FirstOrDefaultAsync(
            r => r.PiUid == registration.PiUid && r.Id != registration.Id && r.Decision == RegistrationDecision.Approved, ct);
        if (other is not null)
        {
            throw new InvalidOperationException($"Device is approved on line {other.LineId} as {other.NodeId}; revoke it there first");
        }
    }

    private async Task<Node> ResolveNodeAsync(
        AppDbContext db, NodeRegistration registration, byte? replaceNode, string actor, CancellationToken ct)
    {
        var lineId = registration.LineId;
        if (!topology.IsActiveLine(lineId))
        {
            throw new InvalidOperationException($"Line {lineId} is not active");
        }

        if (replaceNode is { } number)
        {
            var target = DeviceIds.Node(lineId, number);
            if (registration.Decision == RegistrationDecision.Approved && registration.NodeId != target)
            {
                throw new InvalidOperationException($"Device already runs {registration.NodeId}; revoke it before it takes over {target}");
            }

            return await TakeOverAsync(db, registration, target, actor, ct);
        }

        if (registration.Decision == RegistrationDecision.Approved
            && await db.Nodes.FirstOrDefaultAsync(n => n.Id == registration.NodeId, ct) is { } current)
        {
            return current; // Chỉ thay mạch Nhúng: node giữ nguyên.
        }

        var node = NodeAllocator.NewNode(lineId, await allocator.NextFreeAsync(db, lineId, ct), registration.PiUid);
        db.Nodes.Add(node);
        await NodeAllocator.EnsureCameraAsync(db, node, ct);
        return node;
    }

    private async Task<Node> TakeOverAsync(
        AppDbContext db, NodeRegistration registration, string nodeId, string actor, CancellationToken ct)
    {
        var node = await db.Nodes.FirstOrDefaultAsync(n => n.Id == nodeId, ct) ?? throw new KeyNotFoundException($"Node {nodeId} not found");
        if (node.PhysicalId is not null)
        {
            throw new InvalidOperationException($"Node {nodeId} still belongs to a device that joined with a key; revoke that device first");
        }

        foreach (var previous in await db.NodeRegistrations
                     .Where(r => r.NodeId == nodeId && r.Id != registration.Id && r.Decision == RegistrationDecision.Approved).ToListAsync(ct))
        {
            Decide(previous, RegistrationDecision.Revoked, actor);
        }

        return node;
    }

    private async Task RemoveAsync(AppDbContext db, Node node, string actor, CancellationToken ct)
    {
        node.DeletedAt = time.GetUtcNow();
        node.DeletedBy = actor;
        node.PhysicalId = null; // Thiết bị gia nhập lại sẽ thành node mới; mã phần cứng vẫn còn ở HardwareId.
        node.Status = NodeStatus.Offline;
        var revoked = await db.NodeRegistrations
            .Where(r => r.NodeId == node.Id && r.Decision == RegistrationDecision.Approved).ToListAsync(ct);
        revoked.ForEach(r => Decide(r, RegistrationDecision.Revoked, actor));
        await db.SaveChangesAsync(ct);

        if (node is { LineId: { } line, NodeByteId: { } nodeByteId })
        {
            topology.RemoveNode(line, nodeByteId);
            health.RemoveNode(line, nodeByteId);
        }

        alerts.Post(new NodeRemoved(node.Id));
        foreach (var lineId in revoked.Select(r => r.LineId).Distinct())
        {
            registry.RequestPublish(lineId, immediately: true);
        }

        logger.LogWarning("[Registry] {Node} removed by {Actor}", node.Id, actor);
    }

    private void Decide(NodeRegistration registration, RegistrationDecision decision, string actor)
    {
        registration.Decision = decision;
        registration.IsAwaitingDecision = false;
        registration.DecidedAt = time.GetUtcNow();
        registration.DecidedBy = actor;
        registration.DecisionRev = null;
    }
}
