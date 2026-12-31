using BackendV2.Gateway.Alerts;
using BackendV2.Gateway.Ingestion;
using BackendV2.Gateway.Ingress;
using Microsoft.Extensions.Logging;
using WireProtocol;
using WireProtocol.Usms;

namespace BackendV2.Tests.Ingress;

public class GatewayIngressTests
{
    private readonly IngressRig _rig = new();

    private static string MeasItem(int node, string measures, string extra = "") =>
        $$"""{"k":"meas","node":{{node}},"blk":"nh","t":5,"ch":"lan"{{extra}},"m":[{{measures}}]}""";

    private static string Items(params string[] items) => $"\"items\":[{string.Join(",", items)}]";

    private Task SendDataAsync(string body, long boot = 1, long seq = 1, string v = "1.0", int gw = 1) =>
        _rig.SendAsync(IngressRig.Topic("data", gw), IngressRig.Envelope(body, boot, seq, gw, v));

    // ---- B5: loại trùng, phiên bản, khoá chung ----

    [Fact]
    public async Task Duplicate_gw_boot_seq_within_60s_is_dropped_and_counted()
    {
        var body = Items(MeasItem(3, """{"c":3,"o":1,"val":28.4}"""));

        await SendDataAsync(body, boot: 17, seq: 40213);
        _rig.Time.Advance(TimeSpan.FromSeconds(59));
        await SendDataAsync(body, boot: 17, seq: 40213);

        Assert.Single(_rig.Ingestion.Calls);
        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.Accepted));
        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.Duplicate));
    }

    [Fact]
    public async Task Same_key_after_the_window_is_accepted_again()
    {
        var body = Items(MeasItem(3, """{"c":3,"o":1,"val":28.4}"""));

        await SendDataAsync(body, seq: 5);
        _rig.Time.Advance(TimeSpan.FromSeconds(61));
        await SendDataAsync(body, seq: 5);

        Assert.Equal(2, _rig.Ingestion.Calls.Count);
        Assert.Equal(0, _rig.Counters.Get(IngressOutcome.Duplicate));
    }

    [Fact]
    public async Task New_boot_clears_the_memory_of_that_gateway()
    {
        var body = Items(MeasItem(3, """{"c":3,"o":1,"val":28.4}"""));

        await SendDataAsync(body, boot: 17, seq: 1);
        await SendDataAsync(body, boot: 18, seq: 1); // Gateway khởi động lại, seq về 0 rồi 1 lại.

        Assert.Equal(2, _rig.Ingestion.Calls.Count);
        Assert.Equal(0, _rig.Counters.Get(IngressOutcome.Duplicate));
    }

    [Fact]
    public async Task Version_2_0_is_dropped_with_a_throttled_version_mismatch_warning()
    {
        var body = Items(MeasItem(3, """{"c":3,"o":1,"val":28.4}"""));

        await SendDataAsync(body, seq: 1, v: "2.0");
        await SendDataAsync(body, seq: 2, v: "2.0");

        Assert.Empty(_rig.Ingestion.Calls);
        Assert.Equal(2, _rig.Counters.Get(IngressOutcome.VersionMismatch));
        var warning = Assert.Single(_rig.Logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("lệch phiên bản"));
        Assert.Contains("2.0", warning.Message);

        _rig.Time.Advance(TimeSpan.FromMinutes(2));
        await SendDataAsync(body, seq: 3, v: "2.0");
        Assert.Equal(2, _rig.Logger.Entries.Count(e => e.Message.Contains("lệch phiên bản")));
    }

    [Fact]
    public async Task Higher_minor_version_is_accepted()
    {
        await SendDataAsync(Items(MeasItem(3, """{"c":3,"o":1,"val":1}""")), v: "1.7");

        Assert.Single(_rig.Ingestion.Calls);
        Assert.Equal(0, _rig.Counters.Get(IngressOutcome.VersionMismatch));
    }

    [Fact]
    public async Task Unknown_keys_are_ignored()
    {
        const string body = """
            "future":{"a":1},"ct":1,"items":[{"k":"meas","node":3,"blk":"nh","t":5,"zzz":true,"m":[{"c":3,"o":1,"val":28.4,"extra":9}]}]
            """;

        await SendDataAsync(body);

        Assert.Single(_rig.Ingestion.Calls);
        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.Accepted));
    }

    [Theory]
    [InlineData("""{"gw":1,"boot":1,"seq":1,"ts":1,"items":[]}""")]
    [InlineData("""{"v":"1.0","boot":1,"seq":1,"ts":1,"items":[]}""")]
    [InlineData("""{"v":"1.0","gw":1,"seq":1,"ts":1,"items":[]}""")]
    [InlineData("""{"v":"1.0","gw":1,"boot":1,"ts":1,"items":[]}""")]
    [InlineData("""{"v":"1.0","gw":1,"boot":1,"seq":1,"items":[]}""")]
    [InlineData("""{"state":"offline"}""")]
    public async Task Missing_common_key_is_counted_and_dropped(string json)
    {
        await _rig.SendAsync(IngressRig.Topic("data"), json);

        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.MissingKey));
        Assert.Empty(_rig.Ingestion.Calls);
    }

    [Fact]
    public async Task Gateway_in_payload_must_equal_the_gateway_in_the_topic()
    {
        await _rig.SendAsync(IngressRig.Topic("data", gw: 1), IngressRig.Envelope(Items(), gw: 2));

        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.GatewayMismatch));
    }

    [Fact]
    public async Task Broken_json_is_undecodable()
    {
        await _rig.SendAsync(IngressRig.Topic("data"), "{not json");
        await _rig.SendAsync(IngressRig.Topic("data"), "[1,2]");

        Assert.Equal(2, _rig.Counters.Get(IngressOutcome.Undecodable));
    }

    [Fact]
    public async Task Line_that_is_not_provisioned_is_counted_as_unknown_gateway()
    {
        await _rig.SendAsync(IngressRig.Topic("data", gw: 9), IngressRig.Envelope(Items(), gw: 9));

        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.UnknownGateway));
        Assert.Empty(_rig.Health.Traffic);
    }

    [Fact]
    public async Task Topic_of_another_station_is_counted_as_wrong_station()
    {
        await _rig.SendAsync("usms/OTHER/gw/1/data", IngressRig.Envelope(Items()));

        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.WrongStation));
    }

    [Fact]
    public async Task Our_own_downlink_topics_are_ignored_without_counting()
    {
        await _rig.SendAsync(IngressRig.Topic("cmd"), """{"v":"1.0","ts":1,"id":"6f1c2c6e-6a51-4c51-9b7b-0a9e2b7d4a10"}""");
        await _rig.SendAsync(IngressRig.Topic("registry"), """{"v":"1.0","ts":1,"rev":1,"items":[]}""");

        Assert.Empty(_rig.Counters.Snapshot());
    }

    [Fact]
    public async Task Legacy_topics_are_delegated_to_the_legacy_router()
    {
        await _rig.SendAsync("ts/1/n/0/up/join", "x");
        await _rig.SendAsync("ts/prov/hw-9/req", "{}");
        await _rig.SendAsync("ts/1/gw/state", "offline");

        Assert.Equal(["ts/1/n/0/up/join", "ts/prov/hw-9/req", "ts/1/gw/state"], _rig.Legacy.Topics);
    }

    // ---- B5: mốc nhận ----

    [Fact]
    public async Task Receive_time_is_stamped_once_and_gateway_ts_is_not_used()
    {
        _rig.Time.AutoAdvanceAmount = TimeSpan.FromSeconds(1); // mỗi lần đọc đồng hồ nhích 1 s: đọc hai lần sẽ lộ ra.
        var json = IngressRig.Envelope(
            Items(MeasItem(3, """{"c":3,"o":1,"val":28.4}"""), MeasItem(7, """{"c":4,"o":1,"val":71}""")),
            ts: 946_684_800_000); // 2000-01-01, rõ ràng không phải giờ nhận.

        await _rig.SendAsync(IngressRig.Topic("data"), json);

        Assert.Equal(2, _rig.Ingestion.Calls.Count);
        var first = _rig.Ingestion.Calls[0].MeasuredAt;
        Assert.Equal(first, _rig.Ingestion.Calls[1].MeasuredAt);
        Assert.InRange(first, IngressRig.T0, IngressRig.T0 + TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Source_time_is_used_only_when_plausible()
    {
        var received = IngressRig.T0;
        var plausible = received - TimeSpan.FromSeconds(5);
        var future = received + SensorFrameDecoder.MaxClockSkew + TimeSpan.FromSeconds(1);
        var ancient = received - SensorFrameDecoder.MaxBacklog - TimeSpan.FromSeconds(1);

        await SendDataAsync(Items(MeasItem(3, """{"c":3,"o":1,"val":1}""", $",\"ts_src\":{plausible.ToUnixTimeMilliseconds()}")), seq: 1);
        await SendDataAsync(Items(MeasItem(3, """{"c":3,"o":1,"val":1}""", $",\"ts_src\":{future.ToUnixTimeMilliseconds()}")), seq: 2);
        await SendDataAsync(Items(MeasItem(3, """{"c":3,"o":1,"val":1}""", $",\"ts_src\":{ancient.ToUnixTimeMilliseconds()}")), seq: 3);
        await SendDataAsync(Items(MeasItem(3, """{"c":3,"o":1,"val":1}""")), seq: 4);

        Assert.Equal(plausible, _rig.Ingestion.Calls[0].MeasuredAt);
        Assert.Equal(received, _rig.Ingestion.Calls[1].MeasuredAt);
        Assert.Equal(received, _rig.Ingestion.Calls[2].MeasuredAt);
        Assert.Equal(received, _rig.Ingestion.Calls[3].MeasuredAt);
    }

    // ---- B5: mục ----

    [Fact]
    public async Task Item_of_an_unapproved_node_is_dropped_and_counted_but_other_items_are_accepted()
    {
        var body = Items(
            MeasItem(99, """{"c":3,"o":1,"val":1}"""),
            MeasItem(3, """{"c":3,"o":1,"val":28.4}"""),
            MeasItem(300, """{"c":3,"o":1,"val":1}"""));

        await SendDataAsync(body);

        Assert.Equal(2, _rig.Counters.Get(IngressOutcome.UnapprovedNode));
        var call = Assert.Single(_rig.Ingestion.Calls);
        Assert.Equal("L1-N3", call.Node.NodeId);
        Assert.Equal([(1, (byte)3, (KeepAliveStatus?)null)], _rig.Health.NodeSeen);
    }

    [Fact]
    public async Task Measures_are_mapped_through_the_code_table_to_decoded_measurements()
    {
        var body = Items(MeasItem(3, """{"c":3,"o":1,"val":28.4},{"c":4,"o":1,"val":71},{"c":5,"o":2,"val":2,"d":[{"x":1}]}"""));

        await SendDataAsync(body);

        var measurements = Assert.Single(_rig.Ingestion.Calls).Measurements;
        Assert.Equal(["temp", "hum", "radar"], measurements.Select(m => m.Kind));
        Assert.Equal([(byte)3, (byte)3, (byte)4], measurements.Select(m => m.TypeByte));
        Assert.Equal([(byte)1, (byte)1, (byte)2], measurements.Select(m => m.Ordinal));
        Assert.Equal(SensorFrameDecoder.Profiles["temp"].Description, measurements[0].Description);
        Assert.Null(measurements[0].DetailJson);
        Assert.Contains("\"x\":1", measurements[2].DetailJson);
    }

    [Fact]
    public async Task Unknown_quantity_code_is_counted_and_the_known_ones_still_go_through()
    {
        await SendDataAsync(Items(MeasItem(3, """{"c":999,"o":1,"val":1},{"c":3,"o":1,"val":28.4}""")));

        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.UnknownCode));
        Assert.Equal(["temp"], Assert.Single(_rig.Ingestion.Calls).Measurements.Select(m => m.Kind));
    }

    [Fact]
    public async Task State_item_feeds_node_health_with_power_and_error_flags()
    {
        var body = Items("""{"k":"state","node":3,"blk":"pi","t":5,"st":{"cpu_temp":54.2,"pwr":"busy","err":5}}""");

        await SendDataAsync(body);

        var seen = Assert.Single(_rig.Health.NodeSeen);
        Assert.Equal((1, (byte)3), (seen.Line, seen.Node));
        Assert.Equal(NodePowerState.Busy, seen.Status!.State);
        Assert.Equal(NodeErrorFlags.SensorFault | NodeErrorFlags.LowBattery, seen.Status.Errors);
        Assert.True(float.IsNaN(seen.Status.BatteryPercent));
        Assert.Empty(seen.Status.Peripherals);
        Assert.Empty(_rig.Ingestion.Calls);
    }

    [Fact]
    public async Task Event_and_ai_items_become_alert_signals_and_unknown_kind_is_only_counted()
    {
        var body = Items(
            """{"k":"evt","node":3,"blk":"nh","t":5,"code":2101,"args":{"zone":1}}""",
            """{"k":"ai","node":7,"blk":"ai","t":5,"ai":{"det":"a1","phase":"start"}}""",
            """{"k":"weird","node":3,"blk":"nh","t":5}""");

        await _rig.SendAsync(IngressRig.Topic("event"), IngressRig.Envelope(body));

        Assert.Equal(2, _rig.Counters.Get(IngressOutcome.Event));
        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.UnknownKind));
        Assert.Contains(_rig.Logger.Entries, e => e.Level == LogLevel.Information && e.Message.Contains("2101"));
        Assert.Equal([("L1-N3", "intrusion"), ("L1-N7", "edge_ai")],
            _rig.Alerts.Events.Cast<FieldEventRaised>().Select(e => (e.Node.NodeId, e.Rule)));
    }

    // ---- B7: status, LWT, link, linkstats ----

    [Fact]
    public async Task Lwt_offline_without_common_keys_is_accepted_on_the_status_topic_only()
    {
        await _rig.SendAsync(IngressRig.Topic("status"), """{"state":"offline"}""");

        Assert.Equal([(1, false)], _rig.Health.GatewayStates);
        Assert.Empty(_rig.Health.Traffic); // LWT không phải bằng chứng còn sống.

        // Cùng payload trên topic khác không phải LWT: thiếu khoá chung, không đổi trạng thái Gateway.
        await _rig.SendAsync(IngressRig.Topic("event"), """{"state":"offline"}""");

        Assert.Equal([(1, false)], _rig.Health.GatewayStates);
        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.MissingKey));
    }

    [Fact]
    public async Task Online_status_marks_gateway_online_and_keeps_the_minor_version()
    {
        await _rig.SendAsync(IngressRig.Topic("status"),
            IngressRig.Envelope("""
                "state":"online","sw":"1.4.0","ct":1,"up_s":86400,"gi":"ok","m2":"unknown","nodes":5,"join_pending":0
                """.Trim(), v: "1.3"));

        Assert.Equal([(1, true)], _rig.Health.GatewayStates);
        var (line, status) = Assert.Single(_rig.Health.Statuses);
        Assert.Equal(1, line);
        Assert.Equal("1.4.0", status.Software);
        Assert.Equal(86400, status.UptimeSeconds);
        Assert.Equal(5, status.Nodes);
        Assert.Equal("1.3", status.Version);
        Assert.Equal([1], _rig.Health.Traffic);
    }

    [Fact]
    public async Task Offline_status_with_envelope_marks_gateway_offline_without_counting_as_traffic()
    {
        await _rig.SendAsync(IngressRig.Topic("status"), IngressRig.Envelope("\"state\":\"offline\""));

        Assert.Equal([(1, false)], _rig.Health.GatewayStates);
        Assert.Empty(_rig.Health.Traffic);
        Assert.Empty(_rig.Health.Statuses);
    }

    [Fact]
    public async Task Any_message_from_an_active_gateway_counts_as_traffic_even_if_dropped_later()
    {
        await SendDataAsync(Items(), v: "2.0");
        await _rig.SendAsync(IngressRig.Topic("data"), "{broken");

        Assert.Equal([1, 1], _rig.Health.Traffic);
    }

    [Fact]
    public async Task Node_link_keeps_the_latest_fact_for_approved_nodes_only()
    {
        const string link = """
            "lan":"up","lan_at":1766299990000,"rs485":"unknown","ip":"10.0.1.12"
            """;
        await _rig.SendAsync(IngressRig.Topic("node/3/link"), IngressRig.Envelope(link));
        await _rig.SendAsync(IngressRig.Topic("node/99/link"), IngressRig.Envelope(link, seq: 2));

        var (line, node, message, at) = Assert.Single(_rig.Health.Links);
        Assert.Equal((1, (byte)3), (line, node));
        Assert.Equal("up", message.Lan);
        Assert.Equal("10.0.1.12", message.Ip);
        Assert.Equal(1766299990000, message.LanChangedAt);
        Assert.Equal(IngressRig.T0, at);
        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.UnapprovedNode));
    }

    [Fact]
    public async Task Linkstats_are_kept_per_gateway()
    {
        await _rig.SendAsync(IngressRig.Topic("linkstats"),
            IngressRig.Envelope("\"win_s\":60,\"nodes\":[{\"node\":3,\"rec\":3600,\"both\":0.98}]"));

        var (line, stats) = Assert.Single(_rig.Health.LinkStats);
        Assert.Equal(1, line);
        Assert.Equal(3600, stats.Nodes.Single().Records);
    }

    // ---- B10: raw, join, cmd/state ----

    [Fact]
    public async Task Raw_is_stored_counted_by_reason_and_warned_with_node_reason_and_length()
    {
        await _rig.SendAsync(IngressRig.Topic("raw"),
            IngressRig.Envelope("\"node\":3,\"ct\":1,\"reason\":\"UNKNOWN_TYPE\",\"bytes\":\"fgEEAAAAAEA=\""));
        await _rig.SendAsync(IngressRig.Topic("raw"),
            IngressRig.Envelope("\"node\":3,\"reason\":\"made-up-reason\",\"bytes\":\"AA==\"", seq: 2));

        Assert.Equal(1, _rig.Counters.Get("raw:UNKNOWN_TYPE"));
        Assert.Equal(1, _rig.Counters.Get("raw:other")); // Lý do lạ không được tạo bộ đếm mới (tránh phình vô hạn).
        var warning = Assert.Single(_rig.Logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("UNKNOWN_TYPE"));
        Assert.Contains("3", warning.Message);
        Assert.Contains("8", warning.Message); // 8 byte sau khi giải base64.
        Assert.Equal([("UNKNOWN_TYPE", 8), ("other", 1)], _rig.RawPackets.Packets.Select(p => (p.Reason, p.Bytes.Length)));
        Assert.All(_rig.RawPackets.Packets, p => Assert.Equal((1, 3), (p.LineId, p.Node)));
    }

    [Fact]
    public async Task Oversized_raw_bytes_are_cut_before_they_are_queued()
    {
        await _rig.SendAsync(IngressRig.Topic("raw"),
            IngressRig.Envelope($"\"node\":3,\"reason\":\"BAD_CRC\",\"bytes\":\"{Convert.ToBase64String(new byte[100_000])}\""));

        Assert.Equal(17 * 1024, Assert.Single(_rig.RawPackets.Packets).Bytes.Length);
    }

    [Fact]
    public async Task Join_is_counted_logged_and_handed_to_the_registry()
    {
        await _rig.SendAsync(IngressRig.Topic("join"),
            IngressRig.Envelope("\"pi_uid\":\"PI-00A1B2\",\"nh_uid\":\"NH-7731\",\"reason\":1,\"first\":1,\"hello\":4"));

        Assert.Equal(1, _rig.Counters.Get(IngressOutcome.Join));
        Assert.Contains(_rig.Logger.Entries, e => e.Level == LogLevel.Information && e.Message.Contains("PI-00A1B2"));
        var (line, join, at) = Assert.Single(_rig.Registry.Joins);
        Assert.Equal((1, "PI-00A1B2", "NH-7731", IngressRig.T0), (line, join.PiUid, join.NhUid, at));
    }

    [Fact]
    public async Task Status_with_reg_rev_reports_the_applied_registry_revision()
    {
        await _rig.SendAsync(IngressRig.Topic("status"), IngressRig.Envelope("\"state\":\"online\",\"reg_rev\":12"));
        await _rig.SendAsync(IngressRig.Topic("status"), IngressRig.Envelope("\"state\":\"online\"", seq: 2));

        Assert.Equal([(1, 12L)], _rig.Registry.Reported);
    }

    [Fact]
    public async Task Command_state_is_forwarded_to_the_command_service()
    {
        var id = Guid.NewGuid();
        await _rig.SendAsync(IngressRig.Topic("cmd/state"),
            IngressRig.Envelope($"\"id\":\"{id}\",\"st\":\"DONE\",\"att\":1,\"code\":0,\"late\":false"));

        var (line, state) = Assert.Single(_rig.Commands.Received);
        Assert.Equal(1, line);
        Assert.Equal(id, state.Id);
        Assert.Equal("DONE", state.State);
    }
}
