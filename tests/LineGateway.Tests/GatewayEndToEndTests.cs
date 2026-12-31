using System.Text.Json;
using System.Text.Json.Nodes;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.Tests;

/// <summary>
/// Đầu cuối trong tiến trình: LineGateway thật (cùng cách dựng với Program.cs) nói MQTT v5 với một broker thật nhúng trong test,
/// còn Node GSAN giả lập nối qua TCP. Station được giả bằng một client MQTT (cấp tuyến, gia nhập Node, đọc mọi chủ đề, gửi lệnh).
/// </summary>
public class GatewayEndToEndTests
{
    private static readonly string StatusTopic = UsmsTopics.Status(GatewayE2eHarness.StationCode, GatewayE2eHarness.LineId);
    private static readonly string DataTopic = UsmsTopics.Data(GatewayE2eHarness.StationCode, GatewayE2eHarness.LineId);
    private static readonly string LinkTopic = UsmsTopics.NodeLink(GatewayE2eHarness.StationCode, GatewayE2eHarness.LineId, GatewayE2eHarness.AssignedNodeId);

    [Fact]
    public async Task v1_gateway_end_to_end_publishes_status_link_data_runs_commands_and_goes_offline_on_stop()
    {
        await using var e2e = await GatewayE2eHarness.StartAsync(ContractMode.V1);
        await e2e.StartNodeAsync();

        // 1. status giữ lại: online và đủ khoá chung của Phụ lục A Mục 4.
        var (statusBytes, statusRetained) = await e2e.ReadRetainedAsync(StatusTopic);
        Assert.True(statusRetained);
        using var status = JsonDocument.Parse(statusBytes);
        Assert.Equal(UsmsValues.Online, status.RootElement.GetProperty("state").GetString());
        AssertCommonKeys(status.RootElement);

        // 2. link của Node 7 giữ lại: LAN up và có địa chỉ IP.
        await e2e.WaitUntilAsync(() => e2e.Messages(LinkTopic).Count > 0, "node 7 link");
        var (linkBytes, linkRetained) = await e2e.ReadRetainedAsync(LinkTopic);
        Assert.True(linkRetained);
        var link = Deserialize<UsmsLinkMessage>(linkBytes);
        Assert.Equal(UsmsValues.Up, link.Lan);
        Assert.False(string.IsNullOrEmpty(link.Ip));

        // 3. data có mục đo của Node 7.
        await e2e.WaitUntilAsync(() => e2e.Parse<UsmsItemsMessage>(DataTopic).Any(HasMeasurementOfNode7), "meas item of node 7 on data");

        // 4. Ở V1 không có dữ liệu Node nào trên cây cũ (chỉ gia nhập Node 0 còn ở đó).
        Assert.DoesNotContain(e2e.Snapshot(), m => m.Topic.StartsWith($"ts/{GatewayE2eHarness.LineId}/n/{GatewayE2eHarness.AssignedNodeId}/", StringComparison.Ordinal));

        // 5. Lệnh điều khiển: SENT rồi DONE (lần thử 1); gửi lại cùng id thì đăng lại DONE nhưng Node chỉ nhận một lần.
        var control = Command(GatewayE2eHarness.AssignedNodeId, "node.control", new JsonObject { ["power"] = "on" });
        await e2e.PublishCommandAsync(control);
        await e2e.WaitUntilAsync(() => e2e.States(control.Id).Any(s => s.State == UsmsCommandStates.Done), "control DONE");
        var states = e2e.States(control.Id);
        var sent = states.FindIndex(s => s.State == UsmsCommandStates.Sent);
        var done = states.FindIndex(s => s.State == UsmsCommandStates.Done);
        Assert.True(sent >= 0 && sent < done, "SENT must precede DONE");
        Assert.Equal(1, states[done].Attempts);
        Assert.Equal(1, e2e.Proxy.DownlinkCount((byte)NodeCommand.Control, GatewayE2eHarness.AssignedNodeId));

        await e2e.PublishCommandAsync(control);
        await e2e.WaitUntilAsync(() => e2e.States(control.Id).Count(s => s.State == UsmsCommandStates.Done) == 2, "DONE republished");
        Assert.Single(e2e.States(control.Id), s => s.State == UsmsCommandStates.Sent);
        Assert.Equal(1, e2e.Proxy.DownlinkCount((byte)NodeCommand.Control, GatewayE2eHarness.AssignedNodeId));

        // 6. config.read trả về cấu hình hiện tại của Node trong result.
        var read = Command(GatewayE2eHarness.AssignedNodeId, "config.read", null);
        await e2e.PublishCommandAsync(read);
        await e2e.WaitUntilAsync(() => e2e.States(read.Id).Any(s => s.State == UsmsCommandStates.Done), "config.read DONE");
        var config = e2e.States(read.Id).First(s => s.State == UsmsCommandStates.Done);
        Assert.Equal(e2e.Node.SampleIntervalMs, config.Result?["sample_interval_ms"]?.GetValue<uint>());

        // 7. Node 9 không có phiên: UNREACHABLE với lý do NO_PATH.
        var lost = Command(9, "node.control", new JsonObject { ["power"] = "on" });
        await e2e.PublishCommandAsync(lost);
        await e2e.WaitUntilAsync(() => e2e.States(lost.Id).Any(s => s.State == UsmsCommandStates.Unreachable), "node 9 UNREACHABLE");
        Assert.Equal(UsmsReasons.NoPath, e2e.States(lost.Id).First(s => s.State == UsmsCommandStates.Unreachable).Reason);

        // Mọi bản tin chiều lên của cây v1.0 cùng một boot, seq tăng nghiêm ngặt theo thứ tự tới.
        var stamped = e2e.Snapshot().Where(m => m.Topic.StartsWith(UsmsTopics.GatewayPrefix(GatewayE2eHarness.StationCode, GatewayE2eHarness.LineId), StringComparison.Ordinal))
            .Select(m => JsonDocument.Parse(m.Payload).RootElement)
            .Where(r => r.TryGetProperty("seq", out _))
            .Select(r => (Boot: r.GetProperty("boot").GetInt64(), Seq: r.GetProperty("seq").GetInt64()))
            .ToList();
        Assert.True(stamped.Count >= 8, $"expected status, link, data and cmd/state messages, got {stamped.Count}");
        Assert.Single(stamped.Select(s => s.Boot).Distinct());
        Assert.Equal(stamped.Select(s => s.Seq).OrderBy(s => s), stamped.Select(s => s.Seq));
        Assert.Equal(stamped.Count, stamped.Select(s => s.Seq).Distinct().Count());

        // 8. Dừng Gateway: báo offline trên status giữ lại.
        var before = e2e.Messages(StatusTopic).Count;
        await e2e.StopGatewayAsync();
        await e2e.WaitUntilAsync(() => e2e.Json(StatusTopic).Skip(before).Any(IsOffline), "live offline status");
        var (offlineBytes, offlineRetained) = await e2e.ReadRetainedAsync(StatusTopic);
        Assert.True(offlineRetained);
        using var offline = JsonDocument.Parse(offlineBytes);
        Assert.True(IsOffline(offline));
    }

    [Fact]
    public async Task dual_gateway_publishes_node_data_on_both_the_usms_and_the_legacy_tree()
    {
        await using var e2e = await GatewayE2eHarness.StartAsync(ContractMode.Dual);
        await e2e.StartNodeAsync();

        var legacyData = GatewayTopics.NodeUplink(GatewayE2eHarness.LineId, GatewayE2eHarness.AssignedNodeId, UplinkKind.Data);
        await e2e.WaitUntilAsync(() => e2e.Parse<UsmsItemsMessage>(DataTopic).Any(HasMeasurementOfNode7), "meas item of node 7 on usms data");
        await e2e.WaitUntilAsync(() => e2e.Messages(legacyData).Count > 0, "node 7 data on the legacy tree");

        Assert.True(WireFrameCodec.TryDecode(e2e.Messages(legacyData)[0].Payload, out var frame, out var error), error);
        Assert.Equal(((byte)NodeCommand.SensorData, GatewayE2eHarness.AssignedNodeId), (frame!.Command, frame.NodeId));
    }

    private static UsmsCommandMessage Command(ushort node, string op, JsonObject? args) => new()
    {
        Id = Guid.NewGuid(),
        Node = node,
        Op = op,
        Args = args,
        Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        Until = DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeMilliseconds()
    };

    private static bool HasMeasurementOfNode7(UsmsItemsMessage data) =>
        data.Items.Any(i => i.Kind == UsmsValues.Measurement && i.Node == GatewayE2eHarness.AssignedNodeId && i.Measures is { Count: > 0 });

    private static bool IsOffline(JsonDocument message) =>
        message.RootElement.TryGetProperty("state", out var state) && state.GetString() == UsmsValues.Offline;

    private static void AssertCommonKeys(JsonElement message)
    {
        Assert.Equal(UsmsVersion.Current, message.GetProperty("v").GetString());
        Assert.Equal(GatewayE2eHarness.LineId, message.GetProperty("gw").GetInt32());
        Assert.True(message.GetProperty("boot").GetInt64() > 0);
        Assert.True(message.GetProperty("seq").GetInt64() >= 0);
        Assert.True(message.GetProperty("ts").GetInt64() > 0);
    }

    private static T Deserialize<T>(byte[] payload) where T : class
    {
        Assert.True(UsmsJson.TryDeserialize<T>(payload, out var message, out var error), error);
        return message!;
    }
}
