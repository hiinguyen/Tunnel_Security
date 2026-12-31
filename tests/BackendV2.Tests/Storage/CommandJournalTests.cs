using System.Text.Json.Nodes;
using BackendV2.Data;
using BackendV2.Gateway.Commands;
using BackendV2.Gateway.Health;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.EntityFrameworkCore;
using WireProtocol.Usms;

namespace BackendV2.Tests.Storage;

public class CommandJournalTests
{
    private static CommandSnapshot Saved(Guid id) => new(
        id, 1, 3, "node.reset", UsmsValues.KindCommand, CommandStage.Saved, null, 0, null, null, null,
        GatewayTestHost.T0, GatewayTestHost.T0.AddSeconds(30), null);

    [Fact]
    public async Task Outcome_is_stored_and_survives_a_restart()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var journal = await host.StartAsync<CommandJournal>();
        var id = Guid.NewGuid();
        await journal.CreateAsync(Saved(id), new JsonObject { ["x"] = 1 }, CancellationToken.None);
        journal.Update(Saved(id) with
        {
            Stage = CommandStage.Succeeded, GatewayState = "DONE", Attempts = 2, Result = new JsonObject { ["ok"] = true },
            FinishedAt = GatewayTestHost.T0.AddSeconds(1)
        });
        await host.StopAsync(journal); // Dừng phải ghi nốt phần còn trong hàng đợi.

        await journal.StartAsync(CancellationToken.None);
        await journal.StopAsync(CancellationToken.None);

        var found = (await journal.FindAsync(id, CancellationToken.None))!;
        Assert.Equal((CommandStage.Succeeded, "DONE", 2), (found.Stage, found.GatewayState, found.Attempts));
        Assert.True(found.Result!["ok"]!.GetValue<bool>());
        Assert.Equal(GatewayTestHost.T0.AddSeconds(1), found.FinishedAt);
        Assert.Equal("""{"x":1}""", await host.DbAsync(db => db.Commands.Select(c => c.ArgsJson).SingleAsync()));
    }

    [Fact]
    public async Task Command_pending_when_the_station_stopped_is_unknown_after_the_restart()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var journal = host.Get<CommandJournal>();
        var id = Guid.NewGuid();
        await journal.CreateAsync(Saved(id), null, CancellationToken.None);

        await host.StartAsync<CommandJournal>();

        var found = (await journal.FindAsync(id, CancellationToken.None))!;
        Assert.Equal((CommandStage.Unknown, CommandService.ReasonStationRestarted), (found.Stage, found.Reason));
        Assert.NotNull(found.FinishedAt);
        Assert.Empty(host.Publisher.Messages); // Không bao giờ tự gửi lại.
    }

    [Fact]
    public async Task Outcome_is_stored_even_when_the_station_stops_before_the_background_loop_ran()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var journal = host.Get<CommandJournal>();
        var id = Guid.NewGuid();
        await journal.CreateAsync(Saved(id), null, CancellationToken.None);
        journal.Update(Saved(id) with { Stage = CommandStage.Succeeded, FinishedAt = GatewayTestHost.T0 });

        await journal.StopAsync(CancellationToken.None);

        Assert.Equal(CommandStage.Succeeded, (await journal.FindAsync(id, CancellationToken.None))!.Stage);
    }

    [Fact]
    public async Task Stored_outcome_is_never_replaced()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var journal = await host.StartAsync<CommandJournal>();
        var id = Guid.NewGuid();
        await journal.CreateAsync(Saved(id), null, CancellationToken.None);
        journal.Update(Saved(id) with { Stage = CommandStage.Unknown, FinishedAt = GatewayTestHost.T0 });
        journal.Update(Saved(id) with { Stage = CommandStage.Succeeded, FinishedAt = GatewayTestHost.T0 });
        await host.StopAsync(journal);

        Assert.Equal(CommandStage.Unknown, (await journal.FindAsync(id, CancellationToken.None))!.Stage);
    }

    [Fact]
    public async Task Service_and_journal_together_keep_the_result_after_a_restart()
    {
        await using var host = await GatewayTestHost.CreateAsync();
        var journal = await host.StartAsync<CommandJournal>();
        host.Get<DeviceHealthService>().OnGatewayState(1, true);
        var service = host.Get<CommandService>();

        var ticket = await service.SendAsync(1, 3, "node.reset", UsmsValues.KindCommand, null, CancellationToken.None);
        service.OnCommandState(1, new UsmsCommandStateMessage { Id = ticket.Id, State = "DONE", Attempts = 1, Gateway = 1 });
        await host.StopAsync(journal);

        var record = await host.DbAsync(db => db.Commands.SingleAsync());
        Assert.Equal((ticket.Id, CommandStage.Succeeded, 1), (record.Id, record.Stage, record.Attempts));
    }
}
