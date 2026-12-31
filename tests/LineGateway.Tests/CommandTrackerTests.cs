using LineGateway.Gi;
using LineGateway.MqttPart;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using WireProtocol;
using WireProtocol.Codes;
using WireProtocol.Usms;

namespace LineGateway.Tests;

public class CommandTrackerTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("command-tracker-");
    private readonly FakeTimeProvider _time = new(TestClock.Start);
    private readonly FakeMqttOut _mqtt = new();
    private readonly FakeLineIdentity _identity = new();
    private readonly FakeGatewayInterface _gi = new();
    private readonly DropCounters _drops = new();
    private readonly Sequencer _sequencer;
    private readonly CodeTableConverter _converter = new(CodeTable.Default);

    public CommandTrackerTests() => _sequencer = new Sequencer(boot: 9, _time);

    public void Dispose() => _dir.Delete(recursive: true);

    private string StorePath => Path.Combine(_dir.FullName, "mqtt-state.json");

    private DurableStore OpenStore() => new(StorePath, NullLogger<DurableStore>.Instance);

    private CommandTracker NewTracker(DurableStore? store = null, FakeGatewayInterface? gi = null) =>
        new(_mqtt, _identity, _sequencer, _converter, gi ?? _gi, store ?? OpenStore(), _drops, _time, NullLogger<CommandTracker>.Instance);

    private UsmsCommandMessage Cmd(string op = "node.reset", ushort node = 7, TimeSpan? until = null, string kind = UsmsValues.KindCommand) => new()
    {
        Id = Guid.NewGuid(), Node = node, Op = op, Kind = kind, Until = (_time.GetUtcNow() + (until ?? TimeSpan.FromSeconds(30))).ToUnixTimeMilliseconds()
    };

    private static byte[] Payload(UsmsCommandMessage command) => UsmsJson.Serialize(command);

    private Task Receive(CommandTracker tracker, UsmsCommandMessage command) => tracker.OnCommandAsync(Payload(command), default);

    private GiCommandResultUp Result(Guid id, GiCommandState state, int attempts = 1, int? code = null, string? reason = null,
        byte[]? result = null, LinkChannel? channel = LinkChannel.Lan, bool late = false) =>
        new(id, state, attempts, code, reason, result, channel, late, _time.GetUtcNow());

    private List<UsmsCommandStateMessage> States() =>
        _mqtt.On(TestIds.Topic("cmd/state")).Select(FakeMqttOut.Parse<UsmsCommandStateMessage>).ToList();

    private static List<GiControlDown> Delivered(FakeGatewayInterface gi) => gi.Sent.OfType<GiControlDown>().ToList();

    // ---- Nhận lệnh, loại trùng ----

    [Fact]
    public async Task Valid_command_is_resolved_and_handed_to_gi_once_without_publishing_a_state_yet()
    {
        var tracker = NewTracker();
        var command = Cmd("node.reset", node: 7);

        await Receive(tracker, command);

        var down = Assert.Single(Delivered(_gi));
        Assert.Equal((command.Id, (ushort)7, (byte)0xA5), (down.CommandId, down.Node, down.OpCode));
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(command.Until), down.Until);
        Assert.Empty(_mqtt.Sent);   // SENT do truyền thông tuyến báo qua GI, không phải phần MQTT tự bịa
    }

    [Fact]
    public async Task Same_command_id_twice_reaches_gi_once_and_the_second_time_the_final_state_is_republished()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0), default);
        Assert.Single(States());

        await Receive(tracker, command);

        Assert.Single(Delivered(_gi));
        var states = States();
        Assert.Equal(2, states.Count);
        Assert.All(states, s => Assert.Equal((command.Id, UsmsCommandStates.Done), (s.Id, s.State)));
        Assert.NotEqual(states[0].Seq, states[1].Seq);   // bản đăng lại là bản tin mới, không phải bản lặp QoS 1
    }

    [Fact]
    public async Task Duplicate_while_the_command_is_still_in_flight_is_ignored_not_resent_and_not_published()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);

        await Receive(tracker, command);

        Assert.Single(Delivered(_gi));
        Assert.Empty(_mqtt.Sent);
    }

    [Fact]
    public async Task Duplicate_after_sent_is_still_not_redelivered()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Sent), default);

        await Receive(tracker, command);

        Assert.Single(Delivered(_gi));
        Assert.Equal(UsmsCommandStates.Sent, Assert.Single(States()).State);
    }

    [Fact]
    public async Task Command_id_is_forgotten_after_the_remember_window_and_a_stale_copy_is_neither_delivered_nor_published()
    {
        var tracker = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(30));
        await Receive(tracker, command);
        _time.Advance(CommandTracker.RememberFor + TimeSpan.FromSeconds(1));

        await Receive(tracker, command);

        // Id đã quên nên là lệnh mới, nhưng until đã qua từ lâu: EXPIRED, không giao; Station đã kết luận "chưa rõ" nên không đăng.
        Assert.Single(Delivered(_gi));
        Assert.Empty(_mqtt.Sent);
    }

    // ---- Kiểm lệnh: hạn, bảng mã ----

    [Fact]
    public async Task Until_in_the_past_is_EXPIRED_with_att_0_and_nothing_goes_to_gi()
    {
        var tracker = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(-2));

        await Receive(tracker, command);

        Assert.Empty(_gi.Sent);
        var state = Assert.Single(States());
        Assert.Equal((command.Id, UsmsCommandStates.Expired, 0, null), (state.Id, state.State, state.Attempts, state.Reason));
    }

    [Fact]
    public async Task Until_exactly_now_counts_as_expired()
    {
        var tracker = NewTracker();

        await Receive(tracker, Cmd(until: TimeSpan.Zero));

        Assert.Empty(_gi.Sent);
        Assert.Equal(UsmsCommandStates.Expired, Assert.Single(States()).State);
    }

    [Fact]
    public async Task Expired_long_ago_is_remembered_but_not_published_because_station_already_gave_up()
    {
        var tracker = NewTracker();
        var command = Cmd(until: -(CommandTracker.StateGrace + TimeSpan.FromSeconds(1)));

        await Receive(tracker, command);

        Assert.Empty(_mqtt.Sent);   // Phụ lục A Mục 8: quá until + 10 s Station đã ghi "chưa rõ"
        Assert.Empty(_gi.Sent);
        await Receive(tracker, command);
        Assert.Empty(_gi.Sent);
    }

    [Theory]
    [InlineData("siren.set", 7, UsmsReasons.BadCommand)]
    [InlineData("node.reset", 0, UsmsReasons.Unsupported)]
    [InlineData("node.reset", 300, UsmsReasons.BadCommand)]
    [InlineData("node.control", 7, UsmsReasons.BadCommand)]   // thiếu args
    public async Task Unresolvable_command_is_REJECTED_with_the_reason_and_never_reaches_gi(string op, ushort node, string reason)
    {
        var tracker = NewTracker();
        var command = Cmd(op, node);

        await Receive(tracker, command);

        Assert.Empty(_gi.Sent);
        var state = Assert.Single(States());
        Assert.Equal((command.Id, UsmsCommandStates.Rejected, reason, 0), (state.Id, state.State, state.Reason, state.Attempts));
    }

    [Fact]
    public async Task Rejected_command_republishes_the_same_rejection_when_the_id_returns()
    {
        var tracker = NewTracker();
        var command = Cmd("siren.set");
        await Receive(tracker, command);

        await Receive(tracker, command);

        Assert.Equal([UsmsCommandStates.Rejected, UsmsCommandStates.Rejected], States().Select(s => s.State));
        Assert.Empty(_gi.Sent);
    }

    [Fact]
    public async Task Unusable_payloads_are_dropped_and_counted_as_bad_command()
    {
        var tracker = NewTracker();
        var noId = Cmd();
        noId.Id = Guid.Empty;
        var wrongMajor = Cmd();
        wrongMajor.Version = "2.0";

        await tracker.OnCommandAsync("not json"u8.ToArray(), default);
        await tracker.OnCommandAsync("null"u8.ToArray(), default);
        await Receive(tracker, noId);
        await Receive(tracker, wrongMajor);

        Assert.Equal(4, _drops.Get(DropCounters.BadCommand));
        Assert.Empty(_gi.Sent);
        Assert.Empty(_mqtt.Sent);
    }

    [Fact]
    public async Task A_newer_minor_version_is_accepted()
    {
        var tracker = NewTracker();
        var command = Cmd();
        command.Version = "1.7";

        await Receive(tracker, command);

        Assert.Single(Delivered(_gi));
    }

    // ---- Kết quả từ GI ----

    [Fact]
    public async Task Gi_unreachable_is_published_as_UNREACHABLE_NO_PATH()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Unreachable, attempts: 0, reason: UsmsReasons.NoPath, channel: null), default);

        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Unreachable, UsmsReasons.NoPath, 0, null), (state.State, state.Reason, state.Attempts, state.Channel));
        Assert.True(UsmsCommandStates.IsFinal(state.State));
    }

    [Fact]
    public async Task Sent_is_published_as_not_final_without_latency()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Sent), default);

        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Sent, 1, null), (state.State, state.Attempts, state.LatencyMs));
    }

    [Fact]
    public async Task Done_with_an_A2_reply_carries_the_decoded_config_as_result_with_latency_and_channel()
    {
        var tracker = NewTracker();
        var command = Cmd("config.read");
        await Receive(tracker, command);
        _time.Advance(TimeSpan.FromMilliseconds(280));
        var reply = new NodeConfig(NodeId: 7, SampleIntervalMs: 1000, NodeType: 2).ToBytes();

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0, result: reply), default);

        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Done, 1, 0, 280L, "lan", false),
            (state.State, state.Attempts, state.Code, state.LatencyMs, state.Channel, state.Late));
        Assert.Equal("{\"node_id\":7,\"sample_interval_ms\":1000,\"node_type\":2}", state.Result!.ToJsonString());
    }

    [Fact]
    public async Task Done_for_a_command_without_data_has_no_result_key()
    {
        var tracker = NewTracker();
        var command = Cmd("node.reset");
        await Receive(tracker, command);

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0, result: [0]), default);

        Assert.Null(Assert.Single(States()).Result);
    }

    [Fact]
    public async Task Failed_keeps_the_node_code_and_reason()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Failed, code: UsmsResultCodes.ExecutionError), default);

        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Failed, 1, (string?)null), (state.State, state.Code, state.Reason));
    }

    [Fact]
    public async Task Result_for_an_unknown_command_is_ignored()
    {
        var tracker = NewTracker();

        await tracker.OnResultAsync(Result(Guid.NewGuid(), GiCommandState.Done, code: 0), default);

        Assert.Empty(_mqtt.Sent);
    }

    [Fact]
    public async Task A_second_non_late_result_after_the_final_state_is_ignored()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0), default);

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Failed, code: 1), default);

        Assert.Equal([UsmsCommandStates.Done], States().Select(s => s.State));
    }

    [Fact]
    public async Task Late_result_is_published_flagged_late_but_does_not_overwrite_the_stored_final_state()
    {
        var store = OpenStore();
        var tracker = NewTracker(store);
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Timeout), default);

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0, late: true), default);

        var states = States();
        Assert.Equal([UsmsCommandStates.Timeout, UsmsCommandStates.Done], states.Select(s => s.State));
        Assert.Equal([false, true], states.Select(s => s.Late));
        Assert.Equal(UsmsCommandStates.Timeout, Assert.Single(OpenStore().Commands).State);   // bản trên đĩa vẫn là TIMEOUT

        await Receive(tracker, command);   // gặp lại id: đăng lại kết cục thật, không phải bản trễ
        Assert.Equal((UsmsCommandStates.Timeout, false), (States()[2].State, States()[2].Late));
        Assert.Single(Delivered(_gi));
    }

    [Fact]
    public async Task A_late_result_does_not_make_the_already_published_final_state_go_out_again_on_reconnect()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Timeout), default);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0, late: true), default);
        var before = _mqtt.Sent.Count;

        await tracker.FlushAsync(default);

        Assert.Equal(before, _mqtt.Sent.Count);   // UsmsCommandStates.IsFinal: sau trạng thái cuối không đăng gì thêm (trừ bản late)
    }

    // ---- Message Expiry, QoS ----

    [Fact]
    public async Task Command_state_is_qos1_not_retained_and_lives_for_the_remaining_time_of_the_command_plus_the_station_grace()
    {
        var tracker = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(30));
        await Receive(tracker, command);
        _time.Advance(TimeSpan.FromSeconds(5));

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0), default);

        var sent = Assert.Single(_mqtt.Sent);
        Assert.Equal(TestIds.Topic("cmd/state"), sent.Topic);
        Assert.True(sent.AtLeastOnce);
        Assert.False(sent.Retain);
        // Spec: "hạn còn lại của lệnh" (25 s); Station chờ tới until + 10 s nên mã cộng thêm tối đa StateGrace.
        Assert.InRange(sent.Expiry!.Value, TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(25) + CommandTracker.StateGrace);
        var message = FakeMqttOut.Parse<UsmsCommandStateMessage>(sent);
        Assert.Equal(("1.0", TestIds.Line, 9L), (message.Version, message.Gateway, message.Boot));
    }

    // ---- Mất broker: giữ lại cmd/state còn hạn ----

    [Fact]
    public async Task States_unsent_while_disconnected_are_published_once_on_flush()
    {
        _mqtt.IsConnected = false;
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0), default);
        Assert.Empty(_mqtt.Sent);

        _mqtt.IsConnected = true;
        await tracker.FlushAsync(default);
        await tracker.FlushAsync(default);

        var state = Assert.Single(States());
        Assert.Equal((command.Id, UsmsCommandStates.Done), (state.Id, state.State));
    }

    [Fact]
    public async Task Failed_publish_while_connected_keeps_the_state_pending_for_the_next_flush()
    {
        _mqtt.Succeeds = false;
        var tracker = NewTracker();
        var command = Cmd("siren.set");
        await Receive(tracker, command);
        Assert.Empty(_mqtt.Sent);

        _mqtt.Succeeds = true;
        await tracker.FlushAsync(default);

        Assert.Equal(UsmsCommandStates.Rejected, Assert.Single(States()).State);
    }

    [Fact]
    public async Task Flush_does_not_publish_a_state_whose_command_expired_more_than_the_grace_ago()
    {
        _mqtt.IsConnected = false;
        var tracker = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(5));
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Timeout), default);

        _time.Advance(TimeSpan.FromSeconds(5) + CommandTracker.StateGrace + TimeSpan.FromSeconds(1));
        _mqtt.IsConnected = true;
        await tracker.FlushAsync(default);

        Assert.Empty(_mqtt.Sent);
    }

    // ---- Lưu bền và khởi động lại ----

    [Fact]
    public async Task Accepted_command_is_persisted_with_its_deadline_and_remember_window()
    {
        var tracker = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(30));

        await Receive(tracker, command);

        var stored = Assert.Single(OpenStore().Commands);
        Assert.Equal(command.Id, stored.Id);
        Assert.Null(stored.State);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(command.Until), stored.Until);
        Assert.Equal(TestClock.Start + CommandTracker.RememberFor, stored.RememberUntil);
    }

    [Fact]
    public async Task Restart_with_a_command_in_flight_publishes_INTERRUPTED_with_code_2()
    {
        var first = NewTracker();
        var command = Cmd("node.control", kind: UsmsValues.KindCommand);
        command.Args = System.Text.Json.Nodes.JsonNode.Parse("{\"power\":\"on\"}")!.AsObject();
        await Receive(first, command);
        await first.OnResultAsync(Result(command.Id, GiCommandState.Sent), default);
        _mqtt.Clear();

        var restarted = NewTracker(OpenStore(), gi: new FakeGatewayInterface());
        Assert.Empty(_mqtt.Sent);   // ctor không đăng; việc đó thuộc FlushAsync sau khi nối broker
        await restarted.FlushAsync(default);

        var state = Assert.Single(States());
        Assert.Equal((command.Id, UsmsCommandStates.Interrupted, (int?)UsmsResultCodes.Interrupted, (string?)null, 1),
            (state.Id, state.State, state.Code, state.Reason, state.Attempts));
        await restarted.FlushAsync(default);
        Assert.Single(States());
    }

    [Fact]
    public async Task Restart_before_any_gi_result_also_reports_INTERRUPTED_with_att_0()
    {
        var first = NewTracker();
        var command = Cmd();
        await Receive(first, command);

        await NewTracker(OpenStore()).FlushAsync(default);

        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Interrupted, 0), (state.State, state.Attempts));
    }

    [Fact]
    public async Task After_a_restart_the_interrupted_command_is_not_redelivered_when_the_broker_replays_it()
    {
        var first = NewTracker();
        var command = Cmd();
        await Receive(first, command);
        var secondGi = new FakeGatewayInterface();
        var restarted = NewTracker(OpenStore(), secondGi);
        await restarted.FlushAsync(default);

        await Receive(restarted, command);

        Assert.Empty(secondGi.Sent);
        Assert.Equal([UsmsCommandStates.Interrupted, UsmsCommandStates.Interrupted], States().Select(s => s.State));
    }

    [Fact]
    public async Task The_interrupted_state_itself_survives_a_second_restart()
    {
        var first = NewTracker();
        var command = Cmd();
        await Receive(first, command);
        var second = NewTracker(OpenStore());
        await second.FlushAsync(default);
        _mqtt.Clear();

        var third = NewTracker(OpenStore());
        await third.FlushAsync(default);
        Assert.Empty(_mqtt.Sent);   // đã báo rồi, không báo lại

        var gi = new FakeGatewayInterface();
        await Receive(NewTracker(OpenStore(), gi), command);
        Assert.Empty(gi.Sent);
        Assert.Equal(UsmsCommandStates.Interrupted, Assert.Single(States()).State);
    }

    [Fact]
    public async Task Restart_keeps_a_final_state_for_republishing_but_does_not_announce_it_again()
    {
        var first = NewTracker();
        var command = Cmd();
        await Receive(first, command);
        await first.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0), default);
        _mqtt.Clear();
        var secondGi = new FakeGatewayInterface();

        var restarted = NewTracker(OpenStore(), secondGi);
        await restarted.FlushAsync(default);
        Assert.Empty(_mqtt.Sent);

        await Receive(restarted, command);
        Assert.Empty(secondGi.Sent);
        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Done, 1, 0), (state.State, state.Attempts, state.Code));
    }

    [Fact]
    public async Task Restart_after_the_command_deadline_does_not_report_interrupted_but_still_never_redelivers()
    {
        var first = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(5));
        await Receive(first, command);
        _time.Advance(TimeSpan.FromSeconds(10));
        var secondGi = new FakeGatewayInterface();

        var restarted = NewTracker(OpenStore(), secondGi);
        await restarted.FlushAsync(default);
        await Receive(restarted, command);

        Assert.Empty(_mqtt.Sent);
        Assert.Empty(secondGi.Sent);
    }

    [Fact]
    public async Task Entries_past_their_remember_window_are_not_restored()
    {
        var first = NewTracker();
        var command = Cmd(until: TimeSpan.FromSeconds(5));
        await Receive(first, command);
        _time.Advance(CommandTracker.RememberFor + TimeSpan.FromSeconds(1));

        var restarted = NewTracker(OpenStore());

        Assert.Empty(OpenStore().Commands);   // Restore ghi lại bảng đã dọn
        await restarted.FlushAsync(default);
        Assert.Empty(_mqtt.Sent);
    }

    [Fact]
    public void Store_file_with_only_a_boot_counter_does_not_break_the_tracker()
    {
        File.WriteAllText(StorePath, "{\"boot\":7}");

        var exception = Record.Exception(() => NewTracker());

        Assert.Null(exception);
    }

    // ---- Sửa sau review ----

    [Fact]
    public async Task Structure_and_code_table_are_checked_before_the_deadline()
    {
        var tracker = NewTracker();
        var command = Cmd("siren.set", until: TimeSpan.FromSeconds(-1));

        await Receive(tracker, command);

        var state = Assert.Single(States());
        Assert.Equal((UsmsCommandStates.Rejected, UsmsReasons.BadCommand), (state.State, state.Reason));
    }

    [Fact]
    public async Task Late_result_missed_while_disconnected_is_sent_once_on_reconnect_without_replacing_the_final_state()
    {
        var tracker = NewTracker();
        var command = Cmd();
        await Receive(tracker, command);
        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Timeout), default);
        _mqtt.IsConnected = false;

        await tracker.OnResultAsync(Result(command.Id, GiCommandState.Done, code: 0, late: true), default);
        _mqtt.IsConnected = true;
        await tracker.FlushAsync(default);
        await tracker.FlushAsync(default);

        var states = States();
        Assert.Equal([UsmsCommandStates.Timeout, UsmsCommandStates.Done], states.Select(s => s.State));
        Assert.True(states[1].Late);
    }
}
