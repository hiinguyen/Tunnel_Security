using System.ComponentModel.DataAnnotations;
using BackendV2.Auth;
using BackendV2.Data;
using BackendV2.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Controllers;

/// <summary>Gói lạ đã lưu (byte gốc dạng base64), mới nhất trước, để đội nhúng truy nguyên bảng mã lệch hoặc khung hỏng.</summary>
[ApiController]
[Route("api/raw-packets")]
[Authorize(Policy = Policies.DeviceManagement)]
public class RawPacketsController(TimeSeriesDbContext db) : ControllerBase
{
    private const int MaxLimit = 1000;

    [HttpGet]
    public async Task<ActionResult<List<RawPacket>>> Get(
        [FromQuery] int? lineId, [FromQuery] int? node, [FromQuery, Range(1, MaxLimit)] int limit = 100, CancellationToken ct = default)
    {
        var query = db.RawPackets.AsNoTracking();
        if (lineId is { } line)
        {
            query = query.Where(p => p.LineId == line);
        }

        if (node is { } n)
        {
            query = query.Where(p => p.Node == n);
        }

        return await query.OrderByDescending(p => p.ReceivedAt).Take(limit).ToListAsync(ct);
    }
}
