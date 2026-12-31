using Station.ServicesV2;
using static Station.Live.Tests.TestData;

namespace Station.Live.Tests;

public class AlertBookTests
{
    [Fact]
    public void New_open_alert_is_raised_and_active()
    {
        var book = new AlertBook();
        var alert = SensorAlert();

        var change = book.Apply(alert);

        Assert.True(change.HasChanges);
        Assert.Equal(alert.Id, Assert.Single(change.Raised).Id);
        Assert.Equal(alert.Id, Assert.Single(book.Active()).Id);
    }

    [Fact]
    public void Same_alert_twice_is_not_raised_again()
    {
        var book = new AlertBook();
        var alert = SensorAlert();
        book.Apply(alert);

        var change = book.Apply(alert);

        Assert.Empty(change.Raised);
        Assert.False(change.HasChanges);
    }

    [Fact]
    public void Resolved_alert_leaves_active_but_stays_in_history()
    {
        var book = new AlertBook();
        var id = Guid.NewGuid();
        book.Apply(SensorAlert(id));

        var change = book.Apply(SensorAlert(id, state: BackendAlertDto.StateResolved));

        Assert.True(change.HasChanges);
        Assert.Empty(book.Active());
        Assert.Equal(id, Assert.Single(book.History()).Id);
    }

    [Theory]
    [InlineData(BackendAlertDto.SeverityHigh, BackendAlertDto.StateOpen)]          // older state
    [InlineData(BackendAlertDto.SeverityMedium, BackendAlertDto.StateAcknowledged)] // older severity
    public void Late_message_does_not_roll_an_alert_back(int severity, int state)
    {
        var book = new AlertBook();
        var id = Guid.NewGuid();
        book.Apply(SensorAlert(id, state: BackendAlertDto.StateAcknowledged));

        var change = book.Apply(SensorAlert(id, severity, state));

        Assert.False(change.HasChanges);
        Assert.Equal(BackendAlertDto.StateAcknowledged, book.Active()[0].State);
    }

    [Fact]
    public void Snapshot_drops_alerts_resolved_while_disconnected()
    {
        var book = new AlertBook();
        book.Apply(SensorAlert());
        var marker = book.Mark();

        var change = book.Resync(marker, []);

        Assert.True(change.HasChanges);
        Assert.Empty(book.Active());
    }

    [Fact]
    public void Snapshot_keeps_alert_received_live_while_it_was_being_fetched()
    {
        var book = new AlertBook();
        var marker = book.Mark();
        var live = SensorAlert();
        book.Apply(live);

        book.Resync(marker, []);

        Assert.Equal(live.Id, Assert.Single(book.Active()).Id);
    }

    [Fact]
    public void Snapshot_raises_only_unknown_unresolved_alerts()
    {
        var book = new AlertBook();
        var known = SensorAlert();
        book.Apply(known);
        var fresh = SensorAlert(minute: 1);
        var done = SensorAlert(state: BackendAlertDto.StateResolved, minute: 2);

        var change = book.Resync(book.Mark(), [known, fresh, done, fresh]);

        Assert.Equal(fresh.Id, Assert.Single(change.Raised).Id);
        Assert.Equal([done.Id, fresh.Id, known.Id], book.History().Select(a => a.Id));
    }

    [Fact]
    public void History_is_capped_but_never_drops_active_alerts()
    {
        var book = new AlertBook(historyLimit: 2);
        var active = SensorAlert(minute: 0);
        book.Apply(active);
        for (var i = 1; i <= 5; i++) book.Apply(SensorAlert(state: BackendAlertDto.StateResolved, minute: i));

        Assert.Equal(3, book.History().Count);
        Assert.Contains(book.History(), a => a.Id == active.Id);
    }
}
