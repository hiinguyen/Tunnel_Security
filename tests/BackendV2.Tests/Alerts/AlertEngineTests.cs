using BackendV2.Gateway;
using BackendV2.Gateway.Alerts;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Tests.Alerts;

public class AlertEngineTests
{
    private static readonly NodeEntry Node = new(1, 3, "L1-N3", null);

    private static SensorLevelChanged Level(string kind, ReadingLevel level, byte ordinal = 1) => new(
        $"L1-N3-{kind}-{ordinal}", "L1-N3", 1, 3, kind, ordinal, level, 1, 1, GatewayTestHost.T0);

    private static FieldEventRaised Event(string rule, int? code = null) => new(
        Node, rule, code, rule == AlertRules.Intrusion ? "radar" : null, null, null, rule, GatewayTestHost.T0);

    /// <summary>Thao tác operator đi cùng hàng đợi, nên khi nó xong thì mọi sự kiện gửi trước đã được xử lý.</summary>
    private static Task FlushAsync(AlertEngine engine) => engine.AcknowledgeAsync(Guid.NewGuid(), "test");

    private static Task<List<Alert>> AlertsAsync(GatewayTestHost host) =>
        host.DbAsync(db => db.Alerts.AsNoTracking().OrderBy(a => a.CreatedAt).ToListAsync());

    [Fact]
    public async Task Environment_alert_closes_itself_when_the_value_is_back_to_normal()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();

        engine.Post(Level("temp", ReadingLevel.Critical));
        engine.Post(Level("temp", ReadingLevel.Warning));
        engine.Post(Level("temp", ReadingLevel.Normal));
        await FlushAsync(engine);

        var alert = Assert.Single(await AlertsAsync(host));
        Assert.Equal((AlertState.Resolved, AlertEngine.SystemActor, 1), (alert.State, alert.ResolvedBy, alert.Occurrences));
    }

	[Fact]
	public async Task Radar_alert_stays_open_until_an_operator_closes_it()
	{
		await using var host = await GatewayTestHost.CreateAsync();
		var engine = await host.StartAsync<AlertEngine>();

		engine.Post(Level("radar", ReadingLevel.Warning));
		engine.Post(Level("radar", ReadingLevel.Normal));

		await FlushAsync(engine);

		var alert = Assert.Single(await AlertsAsync(host));

		Assert.Equal(AlertState.Open, alert.State);

		await engine.AcknowledgeAsync(alert.Id, "operator");

		await engine.ResolveAsync(
			alert.Id,
			"operator",
			AlertConclusion.Test,
			"Kiểm thử kết thúc cảnh báo radar");

		alert = Assert.Single(await AlertsAsync(host));

		Assert.Equal(
			(AlertState.Resolved, "operator"),
			(alert.State, alert.ResolvedBy));

		Assert.Equal(AlertConclusion.Test, alert.Conclusion);

		Assert.Equal(
			"Kiểm thử kết thúc cảnh báo radar",
			alert.ResolutionNote);
	}

	[Fact]
    public async Task Security_signals_of_one_node_merge_into_one_alert_that_only_escalates()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();

        engine.Post(Level("radar", ReadingLevel.Warning));
        engine.Post(Event(AlertRules.Intrusion, 2101));
        engine.Post(Event(AlertRules.EdgeAi));
        await FlushAsync(engine);
        await engine.AcknowledgeAsync(engine.Snapshot.Alerts.Single().Id, "operator"); // Buộc ghi cả bộ đếm.

        var alert = Assert.Single(await AlertsAsync(host));
        Assert.Equal((AlertSeverity.Critical, 3), (alert.Severity, alert.Occurrences));
        var incident = await host.DbAsync(db => db.Incidents.SingleAsync());
        Assert.Equal((IncidentType.Intrusion, AlertSeverity.Critical), (incident.Type, incident.Severity));
    }

    [Fact]
    public async Task Merged_counter_is_written_by_the_periodic_save()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();
        engine.Post(Event(AlertRules.Intrusion, 2101));
        engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);

        host.Time.Advance(TimeSpan.FromSeconds(5));
        await FlushAsync(engine);

        Assert.Equal(2, Assert.Single(await AlertsAsync(host)).Occurrences);
    }

    [Fact]
    public async Task Intrusion_after_the_incident_was_closed_opens_a_new_incident_even_if_the_alert_was_left_open()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();
        engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);
        await engine.AcknowledgeAsync(engine.Snapshot.Alerts.Single().Id, "operator");
        await engine.SetIncidentStateAsync(engine.Snapshot.Incidents.Single().Id, IncidentState.Closed, "operator", null);
        Assert.Empty(engine.Snapshot.Incidents);

        engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);

        var incident = Assert.Single(engine.Snapshot.Incidents);
        Assert.Equal(incident.Id, Assert.Single(await AlertsAsync(host)).IncidentId);
    }

    [Fact]
    public async Task Merged_counter_is_written_when_the_station_stops()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();
        engine.Post(Event(AlertRules.Intrusion, 2101));
        engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);

        await host.StopAsync(engine);

        Assert.Equal(2, Assert.Single(await AlertsAsync(host)).Occurrences);
    }

    [Fact]
    public async Task Unclassified_events_are_separate_alerts_per_code()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();

        engine.Post(Event(AlertRules.Unclassified, 9001));
        engine.Post(Event(AlertRules.Unclassified, 9002));
        engine.Post(Event(AlertRules.Unclassified, 9001));
        await FlushAsync(engine);

        Assert.Equal(2, (await AlertsAsync(host)).Count);
        Assert.All(await AlertsAsync(host), a => Assert.Equal(AlertSeverity.High, a.Severity));
    }

    [Fact]
    public async Task Signal_after_the_operator_closed_the_alert_opens_a_new_one()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();
        engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);
		var alertId = engine.Snapshot.Alerts.Single().Id;

		await engine.AcknowledgeAsync(
			alertId, "operator");

		await engine.ResolveAsync(
			alertId,
			"operator",
			AlertConclusion.Test,
			"Kiểm thử tạo lại cảnh báo");

		engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);

        Assert.Equal(2, (await AlertsAsync(host)).Count);
    }

    [Fact]
    public async Task Alert_raised_while_the_database_is_down_is_stored_when_it_is_back()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();
        await host.DbAsync(db => db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Alerts" RENAME TO "Away" """));

        engine.Post(Event(AlertRules.Intrusion, 2101));
        await FlushAsync(engine);
        Assert.Single(engine.Snapshot.Alerts); // Người trực vẫn thấy ngay.

        await host.DbAsync(db => db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Away" RENAME TO "Alerts" """));
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await FlushAsync(engine);

        var alert = Assert.Single(await AlertsAsync(host));
        Assert.Equal(alert.IncidentId, (await host.DbAsync(db => db.Incidents.SingleAsync())).Id);
    }

    [Fact]
    public async Task Removing_a_node_closes_its_conditional_alerts_but_not_security()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var engine = await host.StartAsync<AlertEngine>();
        engine.Post(Level("temp", ReadingLevel.Critical));
        engine.Post(Event(AlertRules.Intrusion, 2101));

        engine.Post(new NodeRemoved("L1-N3"));
        await FlushAsync(engine);

        Assert.Equal([("intrusion", AlertState.Open), ("temp_threshold", AlertState.Resolved)],
            (await AlertsAsync(host)).Select(a => (a.Rule, a.State)).Order());
    }
}
