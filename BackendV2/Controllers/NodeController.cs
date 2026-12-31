using BackendV2.Auth;
using BackendV2.Data;
using BackendV2.Gateway.Provisioning;
using BackendV2.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class NodeController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly NodeLifecycleService _lifecycle;

        public NodeController(AppDbContext db, NodeLifecycleService lifecycle)
        {
            _db = db;
            _lifecycle = lifecycle;
        }

        [HttpGet]
        public async Task<ActionResult<List<Node>>> GetAll()
        {
            var nodes = await _db.Nodes.ToListAsync();
            return Ok(nodes);
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<Node>> GetById(string id)
        {
            var node = await _db.Nodes.FindAsync(id);
            if (node is null)
            {
                return NotFound();
            }
            return Ok(node);
        }

        /// <summary>
        /// Tạo node hiển thị. Mã của node đã xóa được dùng lại: bản ghi cũ được khôi phục với thông tin mới, camera của lần trước
        /// bị bỏ vì người gọi sẽ khai báo lại.
        /// </summary>
        [HttpPost]
        [Authorize(Policy = Policies.DeviceManagement)]
        public async Task<ActionResult<Node>> Create(Node node, CancellationToken ct)
        {
            var existing = await _db.Nodes.IgnoreQueryFilters().FirstOrDefaultAsync(n => n.Id == node.Id, ct);
            if (existing is { DeletedAt: null })
            {
                return Conflict(new { message = $"Node {node.Id} already exists" });
            }

            if (existing is { NodeByteId: not null })
            {
                return Conflict(new { message = $"Node {node.Id} was removed from its line; its number is never reused" });
            }

            if (existing is null)
            {
                _db.Nodes.Add(node);
            }
            else
            {
                _db.Entry(existing).CurrentValues.SetValues(node); // DeletedAt, DeletedBy không nhận từ JSON nên trở về null.
                _db.Cameras.RemoveRange(await _db.Cameras.Where(c => c.NodeId == node.Id).ToListAsync(ct));
            }

            _db.Audit(User, "node.create", "Node", node.Id, new { node.Name });
            await _db.SaveChangesAsync(ct);
            return CreatedAtAction(nameof(GetById), new { id = node.Id }, node);
        }

        [HttpPut("{id}")]
        [Authorize(Policy = Policies.DeviceManagement)]
        public async Task<IActionResult> Update(string id, Node node)
        {
            if (id != node.Id)
            {
                return BadRequest();
            }

            var existing = await _db.Nodes.FindAsync(id);
            if (existing is null)
            {
                return NotFound();
            }

            existing.Name = node.Name;
            existing.Latitude = node.Latitude;
            existing.Longitude = node.Longitude;
            existing.Description = node.Description;

            await _db.SaveChangesAsync();
            return NoContent();
        }

        /// <summary>Xóa mềm: node biến mất khỏi mọi danh sách và ngừng được nhận dữ liệu, bản ghi và lịch sử vẫn giữ.</summary>
        [HttpDelete("{id}")]
        [Authorize(Policy = Policies.DeviceManagement)]
        public async Task<IActionResult> Delete(string id, CancellationToken ct)
        {
            if (!await _lifecycle.DeleteNodeAsync(id, User.Actor(), ct))
            {
                return NotFound();
            }

            _db.Audit(User, "node.delete", "Node", id);
            await _db.SaveChangesAsync(ct);
            return NoContent();
        }
    }
}
