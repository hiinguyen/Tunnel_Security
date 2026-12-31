using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using LineGateway.LineComms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using MQTTnet.Server;
using NodePublisherSim;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.Tests;

/// <summary>Một bản tin Station giả nhận được từ broker, theo thứ tự tới.</summary>
internal sealed record Received(string Topic, byte[] Payload);

/// <summary>
/// Bộ dựng đầu cuối trong tiến trình: broker MQTT thật (MQTTnet.Server) + LineGateway thật (cùng <c>AddLineGateway</c> với Program.cs)
/// + "Station giả" (client MQTT v5) trả lời cấp tuyến và gia nhập Node + Node GSAN giả lập nối qua một proxy TCP đếm khung.
/// </summary>
internal sealed class GatewayE2eHarness : IAsyncDisposable
{
    public const int LineId = 1;
    public const byte AssignedNodeId = 7;
    public const string StationCode = "ST-01";
    public const string HardwareId = "e2e-gateway-01";

    private const uint Nonce = 0xCAFEF00D;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    private readonly string _stateDirectory = Path.Combine(Path.GetTempPath(), "line-gateway-e2e-" + Guid.NewGuid().ToString("N"));
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(15));
    private readonly CapturingLoggerProvider _logs = new();
    private readonly List<Received> _received = [];
    private readonly Channel<Received> _replies = Channel.CreateUnbounded<Received>();
    private readonly SimOptions _simOptions = GsanNodeClientTests.TestSimOptions();
    private MqttServer? _broker;
    private IMqttClient? _station;
    private Task? _stationWorker;
    private IHost? _host;
    private GsanTrafficProxy? _proxy;
    private Task? _nodeRun;
    private bool _hostStopped;

    private GatewayE2eHarness()
    {
    }

    public int BrokerPort { get; private set; }

    public SimulatedNode Node { get; private set; } = null!;

    public CancellationToken Token => _cts.Token;

    public GsanTrafficProxy Proxy => _proxy!;

    /// <summary>Dựng broker, Station giả và Gateway rồi chờ Gateway báo online; chưa khởi động Node.</summary>
    public static async Task<GatewayE2eHarness> StartAsync(ContractMode mode)
    {
        var harness = new GatewayE2eHarness();
        try
        {
            await harness.StartCoreAsync(mode);
            return harness;
        }
        catch
        {
            await harness.DisposeAsync();
            throw;
        }
    }

    private async Task StartCoreAsync(ContractMode mode)
    {
        Directory.CreateDirectory(_stateDirectory);
        BrokerPort = FreeTcpPort();
        _broker = new MqttServerFactory().CreateMqttServer(
            new MqttServerOptionsBuilder().WithDefaultEndpoint().WithDefaultEndpointPort(BrokerPort).Build());
        await _broker.StartAsync();

        await StartStationAsync();

        _host = BuildHost(mode);
        await _host.StartAsync(CancellationToken.None);

        // Chỉ khi Gateway đã online mới cho Node vào, để bản chào gia nhập đầu tiên không rơi vào lúc chưa có broker.
        var onlineTopic = mode == ContractMode.Legacy ? GatewayTopics.GatewayState(LineId) : UsmsTopics.Status(StationCode, LineId);
        await WaitUntilAsync(() => mode == ContractMode.Legacy
            ? Messages(onlineTopic).Any(m => Encoding.UTF8.GetString(m.Payload) == "online")
            : Json(onlineTopic).Any(d => d.RootElement.TryGetProperty("state", out var s) && s.GetString() == UsmsValues.Online),
            "gateway online on " + onlineTopic);

        var gsan = _host.Services.GetServices<IHostedService>().OfType<GsanServer>().Single();
        _proxy = new GsanTrafficProxy(gsan.LocalPort);
        _proxy.Start();
    }

    /// <summary>Khởi động Node GSAN giả lập (qua proxy đếm khung) và chờ nó được gắn Node ID.</summary>
    public async Task StartNodeAsync()
    {
        var physicalId = SimOptions.PhysicalId(_simOptions.FirstGatewayIndex, 1);
        var key = DeviceKey(physicalId);
        Node = new SimulatedNode(1, physicalId, key, seed: 1);
        _nodeRun = new GsanNodeClient(_simOptions, Node, "127.0.0.1", _proxy!.Port).RunAsync(_cts.Token);
        await WaitUntilAsync(() => Node.NodeId == AssignedNodeId, "node joined as N" + AssignedNodeId);
    }

    private byte[] DeviceKey(uint physicalId) =>
        JoinProtocol.DeriveDeviceKey(Encoding.UTF8.GetBytes(_simOptions.DeviceSecret), physicalId);

    private IHost BuildHost(ContractMode mode)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = _stateDirectory });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["LineGateway:HardwareId"] = HardwareId,
            ["LineGateway:StatePath"] = Path.Combine(_stateDirectory, "state.json"),
            ["LineGateway:MqttHost"] = "127.0.0.1",
            ["LineGateway:MqttPort"] = BrokerPort.ToString(),
            ["LineGateway:MqttUseTls"] = "false",
            ["LineGateway:ProvisionPassword"] = "e2e-provision-password",
            ["LineGateway:ContractMode"] = mode.ToString(),
            ["LineGateway:StationCode"] = StationCode,
            ["LineGateway:GsanPort"] = "0",
            ["LineGateway:VideoPort"] = "0",
            ["LineGateway:MetaPort"] = "0",
            ["LineGateway:CameraIngestBaseUrl"] = "ws://127.0.0.1:1/ws/camera"
        });
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddProvider(_logs);
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(10));
        builder.Services.AddLineGateway(builder.Configuration);
        return builder.Build();
    }

    // ---- Station giả ----

    private async Task StartStationAsync()
    {
        _station = new MqttClientFactory().CreateMqttClient();
        _station.ApplicationMessageReceivedAsync += e =>
        {
            var message = new Received(e.ApplicationMessage.Topic, e.ApplicationMessage.Payload.ToArray());
            lock (_received) _received.Add(message);
            _replies.Writer.TryWrite(message);
            return Task.CompletedTask;
        };

        var options = new MqttClientOptionsBuilder().WithClientId("e2e-station").WithTcpServer("127.0.0.1", BrokerPort)
            .WithProtocolVersion(MqttProtocolVersion.V500).WithCleanStart(true).Build();
        var login = await _station.ConnectAsync(options, CancellationToken.None);
        Assert.Equal(MqttClientConnectResultCode.Success, login.ResultCode);

        // Hai bộ lọc rời nhau để mỗi bản tin chỉ tới một lần: cây cũ (gồm cấp tuyến và gia nhập) và cây v1.0 của trạm.
        await _station.SubscribeAsync("ts/#", MqttQualityOfServiceLevel.AtLeastOnce, CancellationToken.None);
        await _station.SubscribeAsync($"{UsmsTopics.Root}/{StationCode}/gw/+/#", MqttQualityOfServiceLevel.AtLeastOnce, _cts.Token);

        // Trả lời trong một tác vụ riêng: đăng QoS 1 ngay trong handler nhận có thể làm kẹt vòng nhận của client.
        _stationWorker = Task.Run(() => AnswerAsync(_cts.Token), CancellationToken.None);
    }

    private async Task AnswerAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var message in _replies.Reader.ReadAllAsync(ct))
            {
                if (message.Topic == GatewayTopics.ProvisionRequest(HardwareId))
                {
                    // Không kèm username/password: Gateway giữ tài khoản cấp tuyến để nối.
                    await PublishAsync(GatewayTopics.ProvisionResponse(HardwareId),
                        Encoding.UTF8.GetBytes($$"""{"status":"approved","lineId":{{LineId}},"stationCode":"{{StationCode}}"}"""), ct);
                }
                else if (message.Topic == GatewayTopics.Join(LineId))
                {
                    await AnswerJoinAsync(message.Payload, ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    /// <summary>A1 yêu cầu (4 byte) thì gửi thách đố; A1 trả lời (8 byte) đúng MAC thì cấp Node ID (A3).</summary>
    private async Task AnswerJoinAsync(byte[] payload, CancellationToken ct)
    {
        if (!WireFrameCodec.TryDecode(payload, out var frame, out _) || !JoinProtocol.TryDecodeUplink(frame!.Payload, out var join))
        {
            return;
        }

        var down = GatewayTopics.NodeDownlink(LineId, GatewayTopics.UnassignedNodeId);
        if (join.Mac is null)
        {
            await PublishAsync(down, WireFrameCodec.Encode((byte)NodeCommand.JoinRequest, 0,
                JoinProtocol.EncodeChallenge(join.PhysicalId, Nonce)), ct);
        }
        else if (JoinProtocol.VerifyMac(DeviceKey(join.PhysicalId), Nonce, join.Mac.Value))
        {
            await PublishAsync(down, WireFrameCodec.Encode((byte)NodeCommand.WriteConfig, 0,
                NodeAssignment.Encode(join.PhysicalId, AssignedNodeId)), ct);
        }
    }

    public Task PublishAsync(string topic, byte[] payload, CancellationToken ct) =>
        _station!.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(topic).WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build(), ct);

    public Task PublishCommandAsync(UsmsCommandMessage command) =>
        PublishAsync(UsmsTopics.Command(StationCode, LineId), UsmsJson.Serialize(command), _cts.Token);

    // ---- Quan sát ----

    public List<Received> Snapshot()
    {
        lock (_received) return [.. _received];
    }

    public List<Received> Messages(string topic) => Snapshot().Where(m => m.Topic == topic).ToList();

    public List<JsonDocument> Json(string topic) => Messages(topic).Select(m => JsonDocument.Parse(m.Payload)).ToList();

    public List<T> Parse<T>(string topic) where T : class => Messages(topic).Select(m =>
    {
        Assert.True(UsmsJson.TryDeserialize<T>(m.Payload, out var parsed, out var error), error);
        return parsed!;
    }).ToList();

    public List<UsmsCommandStateMessage> States(Guid id) =>
        Parse<UsmsCommandStateMessage>(UsmsTopics.CommandState(StationCode, LineId)).Where(s => s.Id == id).ToList();

    /// <summary>Đọc bản giữ lại của một chủ đề bằng một client mới đăng ký (broker giao bản giữ lại kèm cờ Retain).</summary>
    public async Task<(byte[] Payload, bool Retain)> ReadRetainedAsync(string topic)
    {
        using var reader = new MqttClientFactory().CreateMqttClient();
        var first = new TaskCompletionSource<(byte[], bool)>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.ApplicationMessageReceivedAsync += e =>
        {
            first.TrySetResult((e.ApplicationMessage.Payload.ToArray(), e.ApplicationMessage.Retain));
            return Task.CompletedTask;
        };
        await reader.ConnectAsync(new MqttClientOptionsBuilder().WithClientId("e2e-reader-" + Guid.NewGuid().ToString("N"))
            .WithTcpServer("127.0.0.1", BrokerPort).WithProtocolVersion(MqttProtocolVersion.V500).Build(), _cts.Token);
        await reader.SubscribeAsync(topic, MqttQualityOfServiceLevel.AtLeastOnce, _cts.Token);
        var result = await first.Task.WaitAsync(TimeSpan.FromSeconds(5), _cts.Token);
        await reader.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), _cts.Token);
        return result;
    }

    /// <summary>Chờ điều kiện đúng bằng vòng hỏi ngắn; hết hạn thì ném lỗi kèm nhật ký cảnh báo của Gateway để dễ tìm nguyên nhân.</summary>
    public async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        try
        {
            while (!condition())
            {
                await Task.Delay(PollInterval, _cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"timed out waiting for: {what}\ntopics seen: "
                                       + string.Join(", ", Snapshot().Select(m => m.Topic).Distinct())
                                       + "\ngateway log:\n" + _logs.Dump());
        }
    }

    /// <summary>Dừng host (như systemd stop) để thử báo offline; có thể gọi một lần.</summary>
    public async Task StopGatewayAsync()
    {
        _hostStopped = true;
        await _host!.StopAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_nodeRun is not null)
        {
            await _nodeRun;
        }

        if (_stationWorker is not null)
        {
            try
            {
                await _stationWorker;
            }
            catch (OperationCanceledException)
            {
            }
        }

        if (_host is not null)
        {
            if (!_hostStopped)
            {
                // Tắt phải xong gọn trong hạn: tắt treo là lỗi thật (bản tin offline không tới, systemd phải giết tiến trình).
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _host.StopAsync(stop.Token);
            }

            _host.Dispose();
        }

        _proxy?.Dispose();
        _station?.Dispose();
        if (_broker is not null)
        {
            await _broker.StopAsync();
            _broker.Dispose();
        }

        try
        {
            Directory.Delete(_stateDirectory, recursive: true);
        }
        catch (IOException)
        {
        }

        _cts.Dispose();
    }

    private static int FreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>Ghi lại cảnh báo và lỗi của Gateway, chỉ để in khi một lần chờ hết hạn.</summary>
    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _lines = [];

        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

        public string Dump()
        {
            lock (_lines) return string.Join('\n', _lines);
        }

        public void Dispose()
        {
        }

        private sealed class Capture(CapturingLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel))
                {
                    lock (owner._lines) owner._lines.Add($"{DateTime.Now:HH:mm:ss.fff} {logLevel} {category}: {formatter(state, exception)} {exception?.Message}");
                }
            }
        }
    }
}

/// <summary>
/// Proxy TCP giữa Node giả lập và GsanServer: chuyển nguyên byte và đếm các khung GSAN chiều xuống (Gateway tới Node),
/// để test biết Node thật sự nhận bao nhiêu lệnh mà không phải sửa Node giả lập.
/// </summary>
internal sealed class GsanTrafficProxy : IDisposable
{
    private readonly int _gatewayPort;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly List<(byte Command, byte NodeId)> _downlink = [];
    private Task? _accept;

    public GsanTrafficProxy(int gatewayPort) => _gatewayPort = gatewayPort;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start()
    {
        _listener.Start();
        _accept = Task.Run(AcceptAsync);
    }

    public int DownlinkCount(byte command, byte nodeId)
    {
        lock (_downlink) return _downlink.Count(f => f.Command == command && f.NodeId == nodeId);
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var node = await _listener.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => RelayAsync(node), CancellationToken.None);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RelayAsync(TcpClient node)
    {
        using var nodeSide = node;
        using var gateway = new TcpClient();
        try
        {
            await gateway.ConnectAsync(IPAddress.Loopback, _gatewayPort, _cts.Token);
            var up = PumpAsync(nodeSide.GetStream(), gateway.GetStream(), reader: null);
            var down = PumpAsync(gateway.GetStream(), nodeSide.GetStream(), new FrameStreamReader(FrameFormat.Gsan));
            await Task.WhenAny(up, down);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private async Task PumpAsync(NetworkStream from, NetworkStream to, FrameStreamReader? reader)
    {
        var buffer = new byte[4096];
        while (true)
        {
            var read = await from.ReadAsync(buffer, _cts.Token);
            if (read == 0)
            {
                return;
            }

            if (reader is not null)
            {
                reader.Append(buffer.AsSpan(0, read));
                while (reader.TryRead(out var frame))
                {
                    lock (_downlink) _downlink.Add((frame!.Command, frame.NodeId));
                }
            }

            await to.WriteAsync(buffer.AsMemory(0, read), _cts.Token);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        try
        {
            _accept?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }

        _cts.Dispose();
    }
}
