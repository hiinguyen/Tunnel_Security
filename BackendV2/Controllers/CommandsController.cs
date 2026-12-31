using BackendV2.Auth;
using BackendV2.Gateway.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendV2.Controllers;

/// <summary>Tra cứu một lệnh theo <c>id</c> (hợp đồng v1.0): kể cả lệnh cũ và lệnh trước khi Station khởi động lại.</summary>
[ApiController]
[Route("api/commands")]
[Authorize(Policy = Policies.DeviceManagement)]
public class CommandsController : ControllerBase
{
    private readonly CommandService _commands;

    public CommandsController(CommandService commands)
    {
        _commands = commands;
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CommandResultV1View>> Get(Guid id, CancellationToken ct) =>
        await _commands.FindAsync(id, ct) is { } snapshot ? Ok(CommandResultV1View.From(snapshot)) : NotFound(new { message = $"Command {id} not found" });
}
