using Station.Models;
using Station.ServicesV2;
using static Station.Live.Tests.TestData;

namespace Station.Live.Tests;

public class AlertInboxTests
{
    [Fact]
    public void Pending_is_ordered_by_severity_then_age()
    {
        var inbox = new AlertInbox();

        var raised = inbox.Sync([
            StationAlert("high-new", minute: 5), StationAlert("critical", AlertSeverity.Critical, minute: 9), StationAlert("high-old")]);

        Assert.Equal(["critical", "high-old", "high-new"], inbox.Pending.Select(a => a.Id));
        Assert.Equal(3, raised.Count);
    }

    [Fact]
    public void Low_severity_and_already_acknowledged_alerts_are_not_pending()
    {
        var inbox = new AlertInbox();

        inbox.Sync([StationAlert("low", AlertSeverity.Low), StationAlert("acked", state: AlertState.Acknowledged)]);

        Assert.Empty(inbox.Pending);
    }

    [Fact]
    public void Repeated_sync_does_not_raise_again()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a")]);

        Assert.Empty(inbox.Sync([StationAlert("a")]));
        Assert.Single(inbox.Pending);
    }

    [Fact]
    public void Alert_resolved_elsewhere_leaves_the_inbox()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a")]);

        inbox.Sync([]);

        Assert.Empty(inbox.Pending);
    }

    [Fact]
    public void Dismissed_alert_stays_hidden_until_server_confirms()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a")]);

        inbox.Dismiss(StationAlert("a"));
        inbox.Sync([StationAlert("a")]);

        Assert.Empty(inbox.Pending);
    }

    [Fact]
    public void Failed_acknowledge_puts_the_alert_back()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a")]);

        inbox.Restore("a", inbox.Dismiss(StationAlert("a")));
        inbox.Sync([StationAlert("a")]);

        Assert.Single(inbox.Pending);
    }

    [Fact]
    public void Escalation_after_acknowledge_raises_again()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a", state: AlertState.Acknowledged)]);

        var raised = inbox.Sync([StationAlert("a", AlertSeverity.Critical, AlertState.Acknowledged)]);

        Assert.Equal("a", Assert.Single(raised).Id);
        Assert.Single(inbox.Pending);
    }

    [Fact]
    public void Failed_acknowledge_of_an_escalated_alert_puts_it_back()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a", state: AlertState.Acknowledged)]);
        var escalated = StationAlert("a", AlertSeverity.Critical, AlertState.Acknowledged);
        inbox.Sync([escalated]);

        inbox.Restore("a", inbox.Dismiss(escalated));
        inbox.Sync([escalated]);

        Assert.Single(inbox.Pending);
    }

    [Fact]
    public void Escalation_of_a_pending_alert_raises_again()
    {
        var inbox = new AlertInbox();
        inbox.Sync([StationAlert("a")]);

        Assert.Single(inbox.Sync([StationAlert("a", AlertSeverity.Critical)]));
        Assert.Equal(AlertSeverity.Critical, Assert.Single(inbox.Pending).Severity);
    }
}
