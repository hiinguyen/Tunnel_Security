using System.Text.Json;
using System.Text.Json.Nodes;
using BackendV2.Gateway;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Mqtt;
using BackendV2.Tests.Ingress;
using BackendV2.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using WireProtocol.Usms;

namespace BackendV2.Tests;

/// <summary>B8, phần Station: một lần đăng, theo cmd/state, ba kết cục (Phụ lục A Mục 8).</summary>
public class CommandServiceTests
{
    private readonly FakeMqttPublisher _publisher = new();
    private readonly FakeHealth _health = new();
    private readonly FakeCommandJournal _journal = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
    private readonly CommandService _service;

    public CommandServiceTests() => _service = Create(new GatewayOptions());

    private CommandService Create(GatewayOptions options) => new(
        _publisher, _health, _journal, Options.Create(options), Options.Create(new StationOptions { Id = "ST-01" }), _time,
        NullLogger<CommandService>.Instance);

    private static UsmsCommandStateMessage State(Guid id, string st, bool late = false, string? reason = null, int? code = null,
        JsonNode? result = null, int? attempts = null) => new() { Id = id, State = st, Attempts = attempts, Late = late, Reason = reason, Code = code, Result = result, Gateway = 1 };

    private static UsmsCommandMessage ReadCommand(PublishedMessage message) =>
        JsonSerializer.Deserialize<UsmsCommandMessage>(message.Payload, UsmsJson.Options)!;

    // ---- đăng một lần ----

    [Fact]
    public async Task Publishes_exactly_one_qos1_not_retained_cmd_with_expiry_equal_to_the_remaining_time()
    {
        var ticket = await _service.SendAsync(1, 3, "node.control", UsmsValues.KindCommand,
            new JsonObject { ["power"] = "on" }, CancellationToken.None);

        var message = Assert.Single(_publisher.Messages);
        Assert.Equal("usms/ST-01/gw/1/cmd", message.Topic);
        Assert.Equal(MqttQos.AtLeastOnce, message.Qos);
        Assert.False(message.Retain);
        Assert.Equal(TimeSpan.FromSeconds(30), message.Expiry);

        var command = ReadCommand(message);
        Assert.Equal(ticket.Id, command.Id);
        Assert.Equal((ushort)3, command.Node);
        Assert.Equal("nh", command.Block);
        Assert.Equal("cmd", command.Kind);
        Assert.Equal("node.control", command.Op);
        Assert.Equal("on", command.Args!["power"]!.GetValue<string>());
        Assert.Equal(_time.GetUtcNow().AddSeconds(30).ToUnixTimeMilliseconds(), command.Until);
        Assert.Equal(_time.GetUtcNow().ToUnixTimeMilliseconds(), command.Ts);
        Assert.Equal(UsmsVersion.Current, command.Version);
    }

    [Fact]
    public async Task Config_write_uses_kind_cfg_and_the_block_of_the_code_table()
    {
        await _service.SendAsync(2, 5, "config.write", UsmsValues.KindConfig,
            new JsonObject { ["sample_interval_ms"] = 500 }, CancellationToken.None);

        var command = ReadCommand(Assert.Single(_publisher.Messages));
        Assert.Equal("cfg", command.Kind);
        Assert.Equal("config.write", command.Op);
        Assert.Equal(500, command.Args!["sample_interval_ms"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(30, 30)]
    [InlineData(1, 1)]
    [InlineData(500, 110)]
    [InlineData(0, 30)]
    [InlineData(-5, 30)]
    public async Task Ttl_comes_from_config_and_is_clamped_to_110_seconds(int configured, int expectedSeconds)
    {
        var service = Create(new GatewayOptions { CommandTtlSeconds = configured });

        var ticket = await service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), Assert.Single(_publisher.Messages).Expiry);
        Assert.Equal(_time.GetUtcNow().AddSeconds(expectedSeconds), service.Get(ticket.Id)!.Until);
    }

    [Fact]
    public async Task Never_publishes_the_same_id_twice_whatever_happens_afterwards()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        // Gateway đăng SENT, rồi trạng thái cuối bị đăng lặp (QoS 1), rồi thời gian trôi qua hạn.
        _service.OnCommandState(1, State(ticket.Id, "SENT"));
        _service.OnCommandState(1, State(ticket.Id, "TIMEOUT"));
        _service.OnCommandState(1, State(ticket.Id, "TIMEOUT"));
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Single(_publisher.Messages);
        Assert.Equal(CommandStage.Unknown, (await ticket.Completion).Stage);

        // Hai lệnh khác nhau luôn có id khác nhau.
        var second = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        Assert.NotEqual(ticket.Id, second.Id);
        Assert.Equal(2, _publisher.Messages.Select(m => ReadCommand(m).Id).Distinct().Count());
    }

    [Fact]
    public async Task Publish_failure_is_not_retried()
    {
        _publisher.Connected = false;

        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        _publisher.Connected = true;
        _time.Advance(TimeSpan.FromMinutes(5));

        var snapshot = await ticket.Completion;
        Assert.Equal(CommandStage.NotExecuted, snapshot.Stage);
        Assert.Equal(CommandService.ReasonBrokerUnavailable, snapshot.Reason);
        Assert.Empty(_publisher.Messages);
    }

    [Fact]
    public async Task Offline_gateway_means_not_executed_without_publishing()
    {
        _health.GatewayOnline = false;

        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        var snapshot = await ticket.Completion;
        Assert.Equal(CommandStage.NotExecuted, snapshot.Stage);
        Assert.Equal(CommandService.ReasonGatewayOffline, snapshot.Reason);
        Assert.Empty(_publisher.Messages);
        Assert.Equal(CommandStage.NotExecuted, _service.Get(ticket.Id)!.Stage); // Tra cứu được bằng id.
    }

    [Fact]
    public async Task Unknown_op_is_not_executed_locally()
    {
        var ticket = await _service.SendAsync(1, 3, "nope.nothing", UsmsValues.KindCommand, null, CancellationToken.None);

        var snapshot = await ticket.Completion;
        Assert.Equal(CommandStage.NotExecuted, snapshot.Stage);
        Assert.Equal(UsmsReasons.BadCommand, snapshot.Reason);
        Assert.Empty(_publisher.Messages);
    }

    // ---- tiến trình và ánh xạ ba kết cục ----

    [Fact]
    public async Task Stage_goes_from_sent_to_the_final_outcome()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        Assert.Equal(CommandStage.Sent, _service.Get(ticket.Id)!.Stage);
        Assert.False(ticket.Completion.IsCompleted);

        _service.OnCommandState(1, State(ticket.Id, "SENT"));
        Assert.Equal(CommandStage.Sent, _service.Get(ticket.Id)!.Stage);
        Assert.False(ticket.Completion.IsCompleted);

        _service.OnCommandState(1, State(ticket.Id, "DONE"));
        Assert.Equal(CommandStage.Succeeded, (await ticket.Completion).Stage);
    }

    [Theory]
    [InlineData("DONE", CommandStage.Succeeded)]
    [InlineData("FAILED", CommandStage.NotExecuted)]
    [InlineData("REJECTED", CommandStage.NotExecuted)]
    [InlineData("UNREACHABLE", CommandStage.NotExecuted)]
    [InlineData("EXPIRED", CommandStage.NotExecuted, 0)]
    [InlineData("EXPIRED", CommandStage.Unknown, 1)]
    [InlineData("EXPIRED", CommandStage.Unknown)]
    [InlineData("TIMEOUT", CommandStage.Unknown)]
    [InlineData("INTERRUPTED", CommandStage.Unknown)]
    public async Task Gateway_final_state_maps_to_one_of_three_outcomes(string st, CommandStage expected, int? attempts = null)
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        _service.OnCommandState(1, State(ticket.Id, st, reason: "SOME_REASON", code: 7, attempts: attempts));

        var snapshot = await ticket.Completion;
        Assert.Equal(expected, snapshot.Stage);
        Assert.Equal(st, snapshot.GatewayState);
        Assert.Equal("SOME_REASON", snapshot.Reason);
        Assert.Equal(7, snapshot.Code);
        Assert.True(snapshot.IsFinal);
        Assert.NotNull(snapshot.FinishedAt);
    }

    [Fact]
    public async Task Done_keeps_the_result_payload()
    {
        var ticket = await _service.SendAsync(1, 3, "config.read", UsmsValues.KindCommand, null, CancellationToken.None);
        var result = new JsonObject { ["node_id"] = 3, ["sample_interval_ms"] = 1000 };

        _service.OnCommandState(1, State(ticket.Id, "DONE", result: result));

        var snapshot = await ticket.Completion;
        Assert.Equal(1000, snapshot.Result!["sample_interval_ms"]!.GetValue<int>());
    }

    [Fact]
    public async Task No_final_state_by_until_plus_10_seconds_is_unknown()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        _service.OnCommandState(1, State(ticket.Id, "SENT"));

        _time.Advance(TimeSpan.FromSeconds(30 + 10 - 1));
        Assert.False(ticket.Completion.IsCompleted);
        Assert.Equal(CommandStage.Sent, _service.Get(ticket.Id)!.Stage);

        _time.Advance(TimeSpan.FromSeconds(1));
        var snapshot = await ticket.Completion;

        Assert.Equal(CommandStage.Unknown, snapshot.Stage);
        Assert.Equal(CommandService.ReasonNoFinalState, snapshot.Reason);
        Assert.Single(_publisher.Messages); // Chỉ một lần đăng, không gửi lại.
    }

    [Theory]
    [InlineData("DONE", "TIMEOUT", CommandStage.Succeeded)]
    [InlineData("FAILED", "DONE", CommandStage.NotExecuted)]
    [InlineData("TIMEOUT", "DONE", CommandStage.Unknown)]
    public async Task Later_state_never_changes_an_outcome_already_decided(string first, string second, CommandStage expected)
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        _service.OnCommandState(1, State(ticket.Id, first));

        _service.OnCommandState(1, State(ticket.Id, second));
        _service.OnCommandState(1, State(ticket.Id, second, late: true));

        Assert.Equal(expected, (await ticket.Completion).Stage);
        Assert.Equal(expected, _service.Get(ticket.Id)!.Stage);
        Assert.Equal(first, _service.Get(ticket.Id)!.GatewayState);
    }

    [Fact]
    public async Task Late_after_the_station_timer_decided_unknown_does_not_change_the_outcome()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(40));
        Assert.Equal(CommandStage.Unknown, (await ticket.Completion).Stage);

        _service.OnCommandState(1, State(ticket.Id, "DONE", late: true));
        _service.OnCommandState(1, State(ticket.Id, "DONE"));

        Assert.Equal(CommandStage.Unknown, _service.Get(ticket.Id)!.Stage);
    }

    [Fact]
    public async Task State_for_an_unknown_id_or_another_gateway_is_ignored()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        _service.OnCommandState(1, State(Guid.NewGuid(), "DONE")); // Lệnh từ trước khi Station khởi động lại.
        _service.OnCommandState(2, State(ticket.Id, "DONE"));      // Tuyến khác không được kết thúc lệnh của tuyến này.

        Assert.False(ticket.Completion.IsCompleted);
    }

    [Fact]
    public async Task Unrecognized_state_string_is_ignored()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        _service.OnCommandState(1, State(ticket.Id, "BANANA"));

        Assert.False(ticket.Completion.IsCompleted);
    }

    // ---- lưu kết quả để tra cứu ----

    [Fact]
    public async Task Finished_commands_are_kept_about_ten_minutes()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        _service.OnCommandState(1, State(ticket.Id, "DONE"));

        _time.Advance(TimeSpan.FromMinutes(9));
        Assert.NotNull(_service.Get(ticket.Id));

        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(_service.Get(ticket.Id));
    }

    [Fact]
    public async Task Commands_pruned_from_memory_are_still_found_in_the_journal()
    {
        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        _service.OnCommandState(1, State(ticket.Id, "DONE"));
        _time.Advance(TimeSpan.FromDays(1));

        Assert.Null(_service.Get(ticket.Id));
        Assert.Equal(CommandStage.Succeeded, (await _service.FindAsync(ticket.Id, CancellationToken.None))!.Stage);
    }

    [Fact]
    public async Task Command_is_stored_before_it_is_published()
    {
        var publishedWhenStored = -1;
        _journal.OnCreate = () => publishedWhenStored = _publisher.Messages.Count;

        await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        Assert.Equal(0, publishedWhenStored);
        Assert.Single(_publisher.Messages);
    }

    [Fact]
    public async Task Command_that_cannot_be_stored_is_not_published()
    {
        _journal.FailWith = new InvalidOperationException("database down");

        var ticket = await _service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        var snapshot = await ticket.Completion;
        Assert.Equal((CommandStage.NotExecuted, CommandService.ReasonStoreUnavailable), (snapshot.Stage, snapshot.Reason));
        Assert.Empty(_publisher.Messages);
    }

    [Fact]
    public async Task Unknown_id_is_not_found()
    {
        Assert.Null(_service.Get(Guid.NewGuid()));
        Assert.Null(await _service.FindAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Gateway_in_the_published_topic_follows_the_line()
    {
        await _service.SendAsync(12, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);

        Assert.Equal("usms/ST-01/gw/12/cmd", Assert.Single(_publisher.Messages).Topic);
    }
}
