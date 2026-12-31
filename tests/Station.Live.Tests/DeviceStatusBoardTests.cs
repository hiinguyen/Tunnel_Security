using Station.ServicesV2;

namespace Station.Live.Tests;

public class DeviceStatusBoardTests
{
    private static DeviceStatusBoard Connected(params NodeStatusEntry[] nodes)
    {
        var board = new DeviceStatusBoard();
        board.SetConnected(true);
        board.Resync(board.Mark(), nodes);
        return board;
    }

    [Theory]
    [InlineData(Liveness.Online, true)]
    [InlineData(Liveness.Offline, false)]
    [InlineData(Liveness.Unknown, false)]
    public void Node_is_online_only_when_backend_says_so(Liveness state, bool expected) =>
        Assert.Equal(expected, Connected(new NodeStatusEntry("L1-N1", state)).IsOnline("L1-N1"));

    [Fact]
    public void Live_change_updates_the_node_and_reports_it()
    {
        var board = Connected(new NodeStatusEntry("L1-N1", Liveness.Online));

        Assert.True(board.Apply("L1-N1", Liveness.Offline));
        Assert.False(board.Apply("L1-N1", Liveness.Offline));
        Assert.False(board.IsOnline("l1-n1"));
    }

    [Fact]
    public void Nothing_is_online_while_station_is_cut_off_from_the_backend()
    {
        var board = Connected(new NodeStatusEntry("L1-N1", Liveness.Online));

        Assert.True(board.SetConnected(false));

        Assert.False(board.IsOnline("L1-N1"));
    }

    [Fact]
    public void Status_comes_back_after_reconnect()
    {
        var board = Connected(new NodeStatusEntry("L1-N1", Liveness.Offline));
        board.SetConnected(false);
        board.SetConnected(true);
        board.Resync(board.Mark(), [new NodeStatusEntry("L1-N1", Liveness.Online)]);

        Assert.True(board.IsOnline("L1-N1"));
    }

    [Fact]
    public void Change_received_during_the_fetch_wins_over_the_snapshot()
    {
        var board = Connected(new NodeStatusEntry("L1-N1", Liveness.Online));
        var marker = board.Mark();
        board.Apply("L1-N1", Liveness.Offline);

        board.Resync(marker, [new NodeStatusEntry("L1-N1", Liveness.Online)]);

        Assert.False(board.IsOnline("L1-N1"));
    }

    [Fact]
    public void Unknown_node_is_offline() => Assert.False(Connected().IsOnline("L9-N9"));
}
