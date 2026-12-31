using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using BackendV2.Auth;
using BackendV2.Data;
using BackendV2.Gateway;
using BackendV2.Gateway.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WireProtocol;
using WireProtocol.Usms;

namespace BackendV2.Controllers;

public sealed record ActuatorCommand(
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ActuatorTypeByte Type, [Range(1, 255)] byte Ordinal, bool On);

public sealed record ControlRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))] NodePowerState? PowerMode,
    IReadOnlyList<ActuatorCommand>? Actuators);

/// <summary>Lệnh kênh nguồn của một Node tại Gateway.</summary>
public enum NodePowerAction
{
    /// <summary>Ngắt rồi tự cấp lại.</summary>
    Cycle,
    On,

    /// <summary>Ngắt hẳn: Node ngừng giám sát cho tới khi có lệnh cấp lại, nên chỉ quản trị viên được dùng.</summary>
    Off
}

public sealed record NodePowerRequest(
    [Required] [property: JsonConverter(typeof(JsonStringEnumConverter))] NodePowerAction? Action);

public sealed record WriteConfigRequest([Range(100, 3_600_000)] uint? SampleIntervalMs, byte? NodeType);

public sealed record CommandResultView(string Status, int Attempts, string? Result, object? Data = null);

/// <summary>
/// Kết quả lệnh theo hợp đồng v1.0. <c>Status</c>: <c>Completed</c> (đã làm), <c>NotExecuted</c> (chắc chắn chưa làm),
/// <c>Unknown</c> (chưa rõ), <c>Pending</c> (còn đang chờ, chỉ khi tra cứu bằng id), <c>Broadcast</c>.
/// <c>State</c>: trạng thái cuối do Gateway báo (<c>DONE</c>, <c>FAILED</c>...) nếu có, ngược lại là giai đoạn ở Station.
/// </summary>
public sealed record CommandResultV1View(string Status, Guid Id, string State, string? Reason, int? Code, object? Data)
{
    public static CommandResultV1View From(CommandSnapshot s) =>
        new(StatusName(s.Stage), s.Id, s.GatewayState ?? s.Stage.ToString(), s.Reason, s.Code, s.Result);

    public static string StatusName(CommandStage stage) => stage switch
    {
        CommandStage.Succeeded => "Completed",
        CommandStage.NotExecuted => "NotExecuted",
        CommandStage.Unknown => "Unknown",
        _ => "Pending"
    };
}

/// <summary>Op và đối số gửi Gateway ở hợp đồng v1.0 (bảng mã v1), dựng từ cùng DTO của API.</summary>
internal sealed record V1Command(string Op, string Kind, JsonObject? Args);

/// <summary>
/// Lệnh xuống node (A2, A3, A5, A6). <c>nodeId = 255</c> phát cho toàn tuyến (chỉ reset và điều khiển),
/// kết quả kiểm tra lại qua chu kỳ A4 tiếp theo.
/// </summary>
[ApiController]
[Route("api/lines/{lineId:int}/nodes/{nodeId:int}/commands")]
[Authorize(Policy = Policies.DeviceManagement)]
public class NodeCommandsController : ControllerBase
{
    private const ushort GatewayItself = 0;

    private readonly CommandDispatcher _commands;
    private readonly CommandService _v1Commands;
    private readonly bool _isV1;
    private readonly TopologyCache _topology;
    private readonly AppDbContext _db;

    public NodeCommandsController(
        CommandDispatcher commands, CommandService v1Commands, IOptions<ContractOptions> contract, TopologyCache topology, AppDbContext db)
    {
        _commands = commands;
        _v1Commands = v1Commands;
        _isV1 = contract.Value.IsV1;
        _topology = topology;
        _db = db;
    }

    [HttpPost("reset")]
    public Task<IActionResult> Reset(int lineId, int nodeId, CancellationToken ct) =>
        SendAsync(lineId, nodeId, NodeCommand.Reset, [], allowBroadcast: true, "node.reset", null,
            new V1Command("node.reset", UsmsValues.KindCommand, null), ct);

    [HttpPost("control")]
    public Task<IActionResult> Control(int lineId, int nodeId, ControlRequest request, CancellationToken ct)
    {
        var entries = new List<SensorTlvEntry>();
        if (request.PowerMode is { } mode)
        {
            entries.Add(ControlPayload.PowerMode(mode));
        }

        foreach (var a in request.Actuators ?? [])
        {
            entries.Add(ControlPayload.Actuator(a.Type, a.Ordinal, a.On));
        }

        if (entries.Count == 0)
        {
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Nothing to control" }));
        }

        return SendAsync(lineId, nodeId, NodeCommand.Control, SensorTlvCodec.Encode(entries), allowBroadcast: true, "node.control", request,
            new V1Command("node.control", UsmsValues.KindCommand, ControlArgs(request)), ct);
    }

    [HttpGet("config")]
    public async Task<IActionResult> ReadConfig(int lineId, int nodeId, CancellationToken ct)
    {
        var result = await SendAsync(lineId, nodeId, NodeCommand.ReadConfig, [], allowBroadcast: false, null, null,
            new V1Command("config.read", UsmsValues.KindCommand, null), ct);
        if (result is OkObjectResult { Value: CommandResultView { Data: byte[] payload } view })
        {
            var config = NodeConfig.FromEntries(SensorTlvCodec.Parse(payload));
            return Ok(view with
            {
                Result = null,
                Data = new { config.NodeId, config.SampleIntervalMs, config.NodeType, IpAddress = config.IpAddress?.ToString() }
            });
        }

        // Hợp đồng v1.0: kết quả DONE của config.read là {"node_id","sample_interval_ms","node_type","ip"}, khoá thiếu thì bỏ;
        // đổi sang cùng hình dạng dữ liệu như đường cũ.
        if (result is OkObjectResult { Value: CommandResultV1View { Data: JsonObject data } v1 })
        {
            return Ok(v1 with
            {
                Data = new
                {
                    NodeId = data["node_id"]?.GetValue<int>(),
                    SampleIntervalMs = data["sample_interval_ms"]?.GetValue<long>(),
                    NodeType = data["node_type"]?.GetValue<int>(),
                    IpAddress = data["ip"]?.GetValue<string>()
                }
            });
        }

        return result;
    }

    [HttpPut("config")]
    public Task<IActionResult> WriteConfig(int lineId, int nodeId, WriteConfigRequest request, CancellationToken ct)
    {
        var config = new NodeConfig(SampleIntervalMs: request.SampleIntervalMs, NodeType: request.NodeType);
        return SendAsync(lineId, nodeId, NodeCommand.WriteConfig, config.ToBytes(), allowBroadcast: false, "node.config", request,
            new V1Command("config.write", UsmsValues.KindConfig, ConfigArgs(request)), ct);
    }

    /// <summary>
    /// Lệnh nguồn Node (Phụ lục A Mục 8.1): nhắm tới kênh nguồn tại Gateway nên chỉ cần Node đã duyệt và Gateway đang nối, Node không
    /// cần còn sống. Gateway chưa có kênh nguồn trả REJECTED/UNSUPPORTED, kết quả là 409 "chưa thực hiện".
    /// </summary>
    [HttpPost("power")]
    public async Task<IActionResult> Power(int lineId, int nodeId, NodePowerRequest request, CancellationToken ct)
    {
        var action = request.Action!.Value;
        if (!Enum.IsDefined(action))
        {
            return BadRequest(new { message = "Unknown power action" });
        }

        if (action == NodePowerAction.Off && !User.HasPermission(Policies.SystemAdministration))
        {
            return Forbid();
        }

        if (!_isV1)
        {
            return Conflict(new { message = "Power commands need Contract:Mode = V1" });
        }

        if (!_topology.IsActiveLine(lineId) || nodeId is < 1 or > 254 || !_topology.TryGetNode(lineId, (byte)nodeId, out var node))
        {
            return NotFound(new { message = $"Node {nodeId} on line {lineId} not found" });
        }

        var op = $"power.{action.ToString().ToLowerInvariant()}";
        _db.Audit(User, op, "Node", node.NodeId);
        await _db.SaveChangesAsync(ct);
        return await SendOneV1Async(lineId, GatewayItself, new V1Command(op, UsmsValues.KindCommand, new JsonObject { ["target"] = nodeId }), ct);
    }

    private async Task<IActionResult> SendAsync(
        int lineId, int nodeId, NodeCommand command, byte[] payload, bool allowBroadcast, string? auditAction, object? auditValue,
        V1Command v1, CancellationToken ct)
    {
        var isBroadcast = nodeId == GatewayTopics.BroadcastNodeId;
        if (!_topology.IsActiveLine(lineId)
            || nodeId is < 1 or > 255
            || (isBroadcast && !allowBroadcast)
            || (!isBroadcast && !_topology.TryGetNode(lineId, (byte)nodeId, out _)))
        {
            return NotFound(new { message = $"Node {nodeId} on line {lineId} not found" });
        }

        if (auditAction is not null)
        {
            _db.Audit(User, auditAction, "Node", isBroadcast ? $"L{lineId}-all" : DeviceIds.Node(lineId, (byte)nodeId), auditValue);
            await _db.SaveChangesAsync(ct);
        }

        if (_isV1)
        {
            return await SendV1Async(lineId, nodeId, v1, ct);
        }

        var outcome = await _commands.SendAsync(lineId, (byte)nodeId, command, payload, ct);
        // Bản tin xác nhận chỉ có 1 byte mã kết quả; payload thô chỉ có ý nghĩa với phản hồi mang dữ liệu (A2).
        var view = new CommandResultView(
            outcome.Status.ToString(), outcome.Attempts, outcome.Result?.ToString(), outcome.Result is null ? outcome.Payload : null);

        return outcome.Status switch
        {
            CommandStatus.Completed or CommandStatus.Broadcast => Ok(view),
            CommandStatus.Unknown => StatusCode(StatusCodes.Status504GatewayTimeout, view),
            _ => StatusCode(StatusCodes.Status503ServiceUnavailable, view)
        };
    }

    /// <summary>
    /// Hợp đồng v1.0: một lệnh có <c>id</c>; chờ kết cục tới <c>until</c> + 10 s để giữ hình dạng REST cũ (một lời gọi, một kết quả).
    /// Trả 200 Completed; NotExecuted: 409 nếu Gateway từ chối hoặc Node làm không được (REJECTED, FAILED, op/đối số sai), 503 nếu
    /// không tới được (UNREACHABLE, EXPIRED, Gateway offline, mất broker), vì thử lại sau có thể thành công; Unknown: 504 như
    /// đường cũ (người dùng tự quyết gửi lệnh mới, Station không tự gửi lại). Phát cả tuyến (255): mỗi Node đã gắn một lệnh,
    /// không chờ từng kết quả, trả 200 Broadcast kèm danh sách <c>ids</c> (tra bằng <c>GET api/commands/{id}</c>).
    /// </summary>
    private async Task<IActionResult> SendV1Async(int lineId, int nodeId, V1Command command, CancellationToken ct)
    {
        if (nodeId == GatewayTopics.BroadcastNodeId)
        {
            var tickets = new List<CommandTicket>();
            foreach (var node in _topology.NodesOfLine(lineId))
            {
                tickets.Add(await _v1Commands.SendAsync(lineId, node.NodeByteId, command.Op, command.Kind, command.Args, ct));
            }

            var sent = tickets.Where(t => _v1Commands.Get(t.Id) is { Stage: not CommandStage.NotExecuted }).ToList();
            var view = new { status = "Broadcast", ids = sent.Select(t => t.Id), sent = sent.Count, notSent = tickets.Count - sent.Count };
            return tickets.Count > 0 && sent.Count == 0 ? StatusCode(StatusCodes.Status503ServiceUnavailable, view) : Ok(view);
        }

        return await SendOneV1Async(lineId, (ushort)nodeId, command, ct);
    }

    private async Task<IActionResult> SendOneV1Async(int lineId, ushort node, V1Command command, CancellationToken ct)
    {
        var ticket = await _v1Commands.SendAsync(lineId, node, command.Op, command.Kind, command.Args, ct);
        var snapshot = await ticket.Completion.WaitAsync(ct);
        var result = CommandResultV1View.From(snapshot);

        return snapshot.Stage switch
        {
            CommandStage.Succeeded => Ok(result),
            CommandStage.NotExecuted when snapshot.GatewayState is UsmsCommandStates.Rejected or UsmsCommandStates.Failed
                                          || snapshot.Reason == UsmsReasons.BadCommand => StatusCode(StatusCodes.Status409Conflict, result),
            CommandStage.NotExecuted => StatusCode(StatusCodes.Status503ServiceUnavailable, result),
            _ => StatusCode(StatusCodes.Status504GatewayTimeout, result)
        };
    }

    private static JsonObject ControlArgs(ControlRequest request)
    {
        var args = new JsonObject();
        if (request.PowerMode is { } mode)
        {
            args["power"] = mode.ToString().ToLowerInvariant(); // off | sleep | on | busy
        }

        if (request.Actuators is { Count: > 0 } actuators)
        {
            args["actuators"] = new JsonArray(actuators.Select(a => (JsonNode)new JsonObject
            {
                ["type"] = ActuatorName(a.Type),
                ["o"] = a.Ordinal,
                ["on"] = a.On
            }).ToArray());
        }

        return args;
    }

    private static string ActuatorName(ActuatorTypeByte type) => type switch
    {
        ActuatorTypeByte.Speaker => "speaker",
        ActuatorTypeByte.Light => "light",
        ActuatorTypeByte.DoorLock => "door_lock",
        _ => "pump"
    };

    private static JsonObject ConfigArgs(WriteConfigRequest request)
    {
        var args = new JsonObject();
        if (request.SampleIntervalMs is { } interval)
        {
            args["sample_interval_ms"] = interval;
        }

        if (request.NodeType is { } nodeType)
        {
            args["node_type"] = nodeType;
        }

        return args;
    }
}
