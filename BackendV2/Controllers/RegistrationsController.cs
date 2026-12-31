using System.ComponentModel.DataAnnotations;
using BackendV2.Auth;
using BackendV2.Data;
using BackendV2.Gateway.Provisioning;
using BackendV2.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Controllers;

/// <param name="ReplaceNode">Số hiệu node đang có mà thiết bị này thay thế; bỏ trống thì cấp số mới.</param>
/// <param name="NhUid">Mã mạch Nhúng (<c>requestedNhUid</c>) người duyệt đã xem; yêu cầu đã đổi thì trả 409.</param>
public sealed record ApproveRegistrationRequest([Range(1, 254)] byte? ReplaceNode, string? NhUid = null);

/// <summary><c>Level</c> cho biết quyết định đã tới đâu: Saved, Sent (chờ xác nhận áp), Applied; null khi chưa có quyết định.</summary>
public sealed record RegistrationView(
    Guid Id, int LineId, string PiUid, string? NhUid, string? RequestedNhUid, int JoinReason, int? PreviousNode, string? Ip,
    DateTimeOffset FirstHelloAt, DateTimeOffset LastRequestAt, int HelloCount, bool IsAwaitingDecision, string Decision,
    DateTimeOffset? DecidedAt, string? DecidedBy, string? NodeId, long? DecisionRev, string? Level)
{
    public static RegistrationView From(NodeRegistration r, LineRegistry? line) => new(
        r.Id, r.LineId, r.PiUid, r.NhUid, r.RequestedNhUid, r.JoinReason, r.PreviousNode, r.Ip, r.FirstHelloAt, r.LastRequestAt,
        r.HelloCount, r.IsAwaitingDecision, r.Decision.ToString(), r.DecidedAt, r.DecidedBy, r.NodeId, r.DecisionRev,
        r.Decision == RegistrationDecision.None ? null : NodeRegistry.LevelOf(r, line).ToString());
}

public sealed record LineRegistryView(int LineId, long Rev, long SentRev, long? ReportedRev, DateTimeOffset? ReportedAt, bool NeedsReconcile);

/// <summary>Gia nhập theo danh sách đã duyệt (hợp đồng v1.0): yêu cầu đang chờ, duyệt, từ chối, thu hồi, và mức áp ở Gateway.</summary>
[ApiController]
[Route("api/registrations")]
[Authorize]
public class RegistrationsController(AppDbContext db, NodeLifecycleService lifecycle) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<RegistrationView>>> Get(
        [FromQuery] int? lineId, [FromQuery] bool awaitingOnly = false, CancellationToken ct = default)
    {
        var query = db.NodeRegistrations.AsNoTracking();
        if (lineId is { } line)
        {
            query = query.Where(r => r.LineId == line);
        }

        if (awaitingOnly)
        {
            query = query.Where(r => r.IsAwaitingDecision);
        }

        var registrations = await query.OrderBy(r => r.LineId).ThenBy(r => r.FirstHelloAt).ToListAsync(ct);
        var lines = await db.LineRegistries.AsNoTracking().ToDictionaryAsync(l => l.LineId, ct);
        return registrations.Select(r => RegistrationView.From(r, lines.GetValueOrDefault(r.LineId))).ToList();
    }

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = Policies.DeviceManagement)]
    public Task<ActionResult<RegistrationView>> Approve(Guid id, ApproveRegistrationRequest request, CancellationToken ct) =>
        DecideAsync("registration.approve", () => lifecycle.ApproveAsync(id, request.ReplaceNode, request.NhUid, User.Actor(), ct), ct);

    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = Policies.DeviceManagement)]
    public Task<ActionResult<RegistrationView>> Reject(Guid id, CancellationToken ct) =>
        DecideAsync("registration.reject", () => lifecycle.RejectAsync(id, User.Actor(), ct), ct);

    [HttpPost("{id:guid}/revoke")]
    [Authorize(Policy = Policies.DeviceManagement)]
    public Task<ActionResult<RegistrationView>> Revoke(Guid id, CancellationToken ct) =>
        DecideAsync("registration.revoke", () => lifecycle.RevokeAsync(id, User.Actor(), ct), ct);

    /// <summary>Trạng thái danh sách từng tuyến; <c>NeedsReconcile</c> là đang ngừng đăng, chờ quản trị viên xác nhận.</summary>
    [HttpGet("lines")]
    public async Task<ActionResult<List<LineRegistryView>>> Lines(CancellationToken ct) =>
        await db.LineRegistries.AsNoTracking().OrderBy(l => l.LineId)
            .Select(l => new LineRegistryView(l.LineId, l.Rev, l.SentRev, l.ReportedRev, l.ReportedAt, l.NeedsReconcile))
            .ToListAsync(ct);

    [HttpPost("lines/{lineId:int}/confirm")]
    [Authorize(Policy = Policies.SystemAdministration)]
    public async Task<IActionResult> ConfirmLine(int lineId, CancellationToken ct)
    {
        try
        {
            await lifecycle.ConfirmRegistryAsync(lineId, ct);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }

        db.Audit(User, "registry.confirm", "Line", lineId.ToString());
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<ActionResult<RegistrationView>> DecideAsync(
        string action, Func<Task<NodeRegistration>> decide, CancellationToken ct)
    {
        try
        {
            var registration = await decide();
            db.Audit(User, action, "NodeRegistration", registration.Id.ToString(),
                new { registration.LineId, registration.PiUid, registration.NodeId });
            await db.SaveChangesAsync(ct);
            var line = await db.LineRegistries.AsNoTracking().FirstOrDefaultAsync(l => l.LineId == registration.LineId, ct);
            return RegistrationView.From(registration, line);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}
