using NodePublisherSim;

// Giả lập LINES NM, mỗi NM có NODES_PER_LINE node, theo giao thức PC - NM (docs/lan-architecture-protocol.md).
// Ví dụ kiểm thử tải: LINES=30 NODES_PER_LINE=30 dotnet run --project NodePublisherSim
// Chế độ gsan (SIM_MODE=gsan hoặc --mode gsan): node giả lập nói GSAN qua TCP với LineGateway thật (GSAN_HOST, GSAN_PORT).
var options = SimOptions.FromEnvironment(args);
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

var nodesPerGateway = options.NodesPerGateway();
var nodeNames = options.NodeNamesPerGateway();

if (options.Mode == SimMode.Gsan)
{
    await RunGsanAsync();
}
else
{
    await RunMqttAsync();
}

async Task RunMqttAsync()
{
    var totalNodes = nodesPerGateway.Sum();
    Console.WriteLine($"[NodePublisherSim] {nodesPerGateway.Count} line(s), {totalNodes} node(s) ({string.Join("+", nodesPerGateway)}) -> {options.BrokerHost}:{options.BrokerPort}");

    var gateways = nodesPerGateway
        .Select((count, i) => new SimulatedGateway(options, options.FirstGatewayIndex + i, count, i < nodeNames.Count ? nodeNames[i] : null))
        .ToList();
    using var control = SimControlServer.TryStart(gateways);
    var runs = gateways.Select(g => g.RunAsync(cts.Token)).ToList();

    var report = ReportAsync(() => gateways.Sum(g => g.Published), () => gateways.Sum(g => g.JoinedNodes), totalNodes);
    await Task.WhenAll(runs);
    await report;
}

async Task RunGsanAsync()
{
    // Chỉ có một LineGateway nên chỉ dùng số node của tuyến đầu tiên.
    var nodeCount = nodesPerGateway[0];
    Console.WriteLine($"[NodePublisherSim] gsan mode: {nodeCount} node(s) -> {options.GsanHost}:{options.GsanPort} (gateway index {options.FirstGatewayIndex})");

    var line = new GsanSimLine(options, options.FirstGatewayIndex, nodeCount, nodeNames.Count > 0 ? nodeNames[0] : null);
    using var control = SimControlServer.TryStart([line]);
    var stagger = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, nodeCount));
    var clients = line.Nodes
        .Select((node, i) => new GsanNodeClient(options, node, options.GsanHost, options.GsanPort, stagger * i))
        .ToList();
    var runs = clients.Select(c => c.RunAsync(cts.Token)).ToList();

    var report = ReportAsync(() => clients.Sum(c => c.Sent), () => clients.Count(c => c.IsJoined), nodeCount);
    await Task.WhenAll(runs);
    await report;
}

Task ReportAsync(Func<long> sent, Func<int> joined, int totalNodes) => Task.Run(async () =>
{
    long last = 0;
    while (!cts.IsCancellationRequested)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), cts.Token).ContinueWith(_ => { });
        var total = sent();
        Console.WriteLine(
            $"[NodePublisherSim] joined {joined()}/{totalNodes} nodes, " +
            $"{(total - last) / 10.0:0.#} msg/s");
        last = total;
    }
});
