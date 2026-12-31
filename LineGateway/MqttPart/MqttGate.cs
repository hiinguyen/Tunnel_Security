using System.Buffers;
using System.Text.Json;
using System.Threading.Channels;
using LineGateway.Mqtt;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using WireProtocol;
using WireProtocol.Usms;

namespace LineGateway.MqttPart;

/// <summary>Broker từ chối tài khoản của tuyến (mật khẩu đổi hoặc tuyến đã gỡ): phải xin cấp tuyến lại.</summary>
internal sealed class LineCredentialsRejectedException(MqttClientConnectResultCode code)
    : Exception($"line credentials rejected by broker: {code}");

/// <summary>
/// Cửa MQTT (Tệp 06 Mục 1.1): xin cấp tuyến, nối broker bằng MQTT v5 với phiên bền và keepalive 10 s (📐), đặt LWT,
/// đăng ký chủ đề chiều xuống theo chế độ hợp đồng, nối lại có giãn cách, và không xếp hàng khi mất broker.
/// Bản tin chiều xuống được chuyển sang một hàng riêng để bên xử lý được phép đăng QoS 1 mà không chặn vòng nhận của client.
/// </summary>
public sealed class MqttGate : BackgroundService, IMqttOut, ILineIdentity
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectionPoll = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);
    private static readonly ReadOnlyMemory<byte> ContentTypeJsonBytes = System.Text.Encoding.UTF8.GetBytes(UsmsJson.ContentTypeJson);

    private readonly LineGatewayOptions _options;
    private readonly LineCredentialsStore _store;
    private readonly ILogger<MqttGate> _logger;
    private readonly List<Func<CancellationToken, Task>> _onConnected = [];
    private readonly List<(Func<string, bool> Match, Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> Handle)> _handlers = [];
    private readonly Channel<(string Topic, byte[] Payload)> _downlink;
    private IMqttClient? _client;

    public MqttGate(IOptions<LineGatewayOptions> options, DropCounters drops, ILogger<MqttGate> logger)
    {
        _options = options.Value;
        _store = new LineCredentialsStore(_options.StatePath);
        _logger = logger;
        _downlink = Channel.CreateBounded<(string, byte[])>(
            new BoundedChannelOptions(1_000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true },
            dropped =>
            {
                drops.Add(DropCounters.DownlinkFull);
                _logger.LogWarning("[Mqtt] downlink queue full, dropped message on {Topic}", dropped.Item1);
            });
    }

    public int? LineId { get; private set; }

    public string? StationCode { get; private set; }

    public ContractMode Mode => _options.ContractMode;

    public bool IsConnected => _client is { IsConnected: true } && LineId is not null;

    private string HardwareId => string.IsNullOrWhiteSpace(_options.HardwareId)
        ? File.ReadAllText("/etc/machine-id").Trim()
        : _options.HardwareId;

    public void OnConnected(Func<CancellationToken, Task> callback) => _onConnected.Add(callback);

    /// <summary>Đăng ký nơi xử lý bản tin chiều xuống có chủ đề thoả <paramref name="match"/>.</summary>
    public void OnMessage(Func<string, bool> match, Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> handle) =>
        _handlers.Add((match, handle));

    public async Task<bool> TryPublishAsync(MqttOut message, CancellationToken ct)
    {
        if (_client is not { IsConnected: true } client)
        {
            return false;
        }

        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(message.Topic)
            .WithPayload(message.Payload)
            .WithQualityOfServiceLevel(message.AtLeastOnce ? MqttQualityOfServiceLevel.AtLeastOnce : MqttQualityOfServiceLevel.AtMostOnce)
            .WithRetainFlag(message.Retain);
        if (message.Expiry is { } expiry)
        {
            builder = builder.WithMessageExpiryInterval((uint)Math.Max(1, Math.Ceiling(expiry.TotalSeconds)));
        }

        if (message.Topic.StartsWith(UsmsTopics.Root + "/", StringComparison.Ordinal))
        {
            builder = builder.WithUserProperty(UsmsJson.ContentTypeProperty, ContentTypeJsonBytes);
        }

        // Không truyền token của bên gọi xuống client: huỷ giữa lúc đang ghi để lại nửa gói trên luồng TCP, mọi bản tin sau
        // (kể cả "offline" lúc tắt) không bao giờ được broker xác nhận. Mỗi lần đăng có hạn riêng; quá hạn là đường đã hỏng.
        using var timeout = new CancellationTokenSource(PublishTimeout);
        try
        {
            var result = await client.PublishAsync(builder.Build(), timeout.Token);
            return result.IsSuccess;
        }
        catch (Exception ex) when (ex is MQTTnet.Exceptions.MqttCommunicationException or InvalidOperationException or OperationCanceledException)
        {
            _logger.LogDebug("[Mqtt] publish to {Topic} failed: {Error}", message.Topic, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Tuỳ chọn kết nối của tuyến. Mỗi kết nối chỉ có một Last Will: ở Dual và V1 nó nằm trên <c>status</c> (Kế hoạch B7),
    /// vì Station ở V1 không đọc cây cũ; chỉ chế độ Legacy giữ LWT trên <c>ts/{line}/gw/state</c>.
    /// </summary>
    public static MqttClientOptions BuildLineOptions(LineGatewayOptions options, string clientId, int line, string station,
        string? username, string? password)
    {
        var builder = new MqttClientOptionsBuilder()
            .WithClientId(clientId)
            .WithTcpServer(options.MqttHost, options.MqttPort)
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(options.MqttKeepAliveSeconds))
            .WithCleanStart(false)
            .WithSessionExpiryInterval((uint)options.MqttSessionExpirySeconds)
            .WithCredentials(username, password)
            .WithWillRetain(true)
            .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce);

        builder = options.ContractMode != ContractMode.Legacy
            ? builder.WithWillTopic(UsmsTopics.Status(station, line)).WithWillPayload(UsmsJson.Serialize(new { state = UsmsValues.Offline }))
            : builder.WithWillTopic(GatewayTopics.GatewayState(line)).WithWillPayload("offline"u8.ToArray());

        return options.MqttUseTls ? builder.WithTlsOptions(o => o.UseTls()).Build() : builder.Build();
    }

    /// <summary>Chủ đề chiều xuống phải đăng ký theo chế độ; gia nhập Node (Node 0) ở cây cũ luôn cần cho tới bước B9.</summary>
    public static IReadOnlyList<string> DownlinkFilters(ContractMode mode, int line, string station) => mode switch
    {
        ContractMode.Legacy => [GatewayTopics.LineDownlinkFilter(line)],
        ContractMode.Dual => [GatewayTopics.LineDownlinkFilter(line), UsmsTopics.Command(station, line)],
        _ => [GatewayTopics.NodeDownlink(line, GatewayTopics.UnassignedNodeId), UsmsTopics.Command(station, line)]
    };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var worker = Task.Run(() => ProcessDownlinkAsync(ct), CancellationToken.None);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var credentials = LoadCredentials() ?? await ProvisionAsync(ct);
                await RunLineAsync(credentials, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (LineCredentialsRejectedException)
            {
                _logger.LogWarning("[Mqtt] stored line credentials rejected, requesting a line again");
                _store.Delete();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[Mqtt] {Error}; retrying in {Delay}s", ex.Message, RetryDelay.TotalSeconds);
            }

            try
            {
                await Task.Delay(RetryDelay, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _downlink.Writer.TryComplete();
        await worker;
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        if (_client is { IsConnected: true } client && LineId is { } line && StationCode is { } station)
        {
            // Ngắt kết nối sạch không kích hoạt Last Will, nên tự báo offline trên mọi cây Station có thể đang đọc.
            if (Mode != ContractMode.V1)
            {
                await TryPublishAsync(new MqttOut(GatewayTopics.GatewayState(line), "offline"u8.ToArray(), true, true), ct);
            }

            if (Mode != ContractMode.Legacy)
            {
                await TryPublishAsync(new MqttOut(UsmsTopics.Status(station, line),
                    UsmsJson.Serialize(new { state = UsmsValues.Offline }), true, true), ct);
            }

            try
            {
                await client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), ct);
            }
            catch (Exception ex) when (ex is MQTTnet.Exceptions.MqttCommunicationException or InvalidOperationException or OperationCanceledException)
            {
                // Không ngắt sạch được thì broker bắn Last Will: Station vẫn thấy offline.
                _logger.LogWarning("[Mqtt] clean disconnect failed: {Error}", ex.Message);
            }
        }

        await base.StopAsync(ct);
    }

    public override void Dispose()
    {
        _client?.Dispose();
        base.Dispose();
    }

    /// <summary>Tệp tuyến hỏng thì xoá và xin cấp lại, thay vì lỗi mãi ở mỗi vòng nối.</summary>
    private LineCredentials? LoadCredentials()
    {
        try
        {
            return _store.Load();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("[Mqtt] line credentials file unreadable ({Error}), requesting a line again", ex.Message);
            _store.Delete();
            return null;
        }
    }

    private MqttClientOptionsBuilder ProvisionOptions(string clientId)
    {
        var builder = new MqttClientOptionsBuilder().WithClientId(clientId).WithTcpServer(_options.MqttHost, _options.MqttPort)
            .WithCleanSession(true).WithCredentials(_options.ProvisionUsername, _options.ProvisionPassword);
        return _options.MqttUseTls ? builder.WithTlsOptions(o => o.UseTls()) : builder;
    }

    private async Task<LineCredentials> ProvisionAsync(CancellationToken ct)
    {
        var hardwareId = HardwareId;
        using var client = new MqttClientFactory().CreateMqttClient();
        var response = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ApplicationMessageReceivedAsync += e =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.ApplicationMessage.Payload.ToArray());
                response.TrySetResult(doc.RootElement.Clone());
            }
            catch (JsonException ex)
            {
                _logger.LogWarning("[Mqtt] unreadable provisioning response: {Error}", ex.Message);
            }

            return Task.CompletedTask;
        };

        // MQTTnet 5 không ném lỗi khi broker từ chối đăng nhập mà trả mã kết quả, nên phải kiểm tra.
        var login = await client.ConnectAsync(ProvisionOptions(hardwareId).Build(), ct);
        if (login.ResultCode != MqttClientConnectResultCode.Success)
        {
            throw new InvalidOperationException($"provisioning login refused: {login.ResultCode}");
        }

        await client.SubscribeAsync(GatewayTopics.ProvisionResponse(hardwareId), MqttQualityOfServiceLevel.AtLeastOnce, ct);
        var request = JsonSerializer.SerializeToUtf8Bytes(new { version = typeof(MqttGate).Assembly.GetName().Version?.ToString() });

        while (true)
        {
            _logger.LogInformation("[Mqtt] {Hw}: requesting a line", hardwareId);
            await client.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(GatewayTopics.ProvisionRequest(hardwareId))
                .WithPayload(request).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build(), ct);
            var completed = await Task.WhenAny(response.Task, Task.Delay(TimeSpan.FromSeconds(10), ct));
            if (completed != response.Task)
            {
                continue;   // chờ operator duyệt trên Station
            }

            var result = response.Task.Result;
            if (result.GetProperty("status").GetString() != "approved")
            {
                _logger.LogWarning("[Mqtt] line request rejected, retrying in 60s");
                response = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
                await Task.Delay(TimeSpan.FromSeconds(60), ct);
                continue;
            }

            await client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), ct);
            var credentials = new LineCredentials(result.GetProperty("lineId").GetInt32(),
                result.TryGetProperty("username", out var u) ? u.GetString() : null,
                result.TryGetProperty("password", out var p) ? p.GetString() : null,
                result.TryGetProperty("stationCode", out var s) ? s.GetString() : null);
            _store.Save(credentials);
            return credentials;
        }
    }

    private async Task RunLineAsync(LineCredentials credentials, CancellationToken ct)
    {
        var line = credentials.LineId;
        var station = UsmsTopics.IsValidStationCode(credentials.StationCode) ? credentials.StationCode! : _options.StationCode;
        if (!UsmsTopics.IsValidStationCode(station))
        {
            throw new InvalidOperationException($"invalid station code '{station}'");
        }

        _client?.Dispose();
        _client = new MqttClientFactory().CreateMqttClient();
        _client.ApplicationMessageReceivedAsync += e =>
        {
            _downlink.Writer.TryWrite((e.ApplicationMessage.Topic, e.ApplicationMessage.Payload.ToArray()));
            return Task.CompletedTask;
        };

        var username = credentials.Username ?? _options.ProvisionUsername;
        var password = credentials.Username is not null ? credentials.Password : _options.ProvisionPassword;
        var login = await _client.ConnectAsync(BuildLineOptions(_options, $"{HardwareId}-line", line, station, username, password), ct);
        if (login.ResultCode is MqttClientConnectResultCode.BadUserNameOrPassword or MqttClientConnectResultCode.NotAuthorized
            && credentials.Username is not null)
        {
            throw new LineCredentialsRejectedException(login.ResultCode);
        }

        if (login.ResultCode != MqttClientConnectResultCode.Success)
        {
            throw new InvalidOperationException($"broker refused line {line}: {login.ResultCode}");
        }

        LineId = line;
        StationCode = station;
        foreach (var filter in DownlinkFilters(Mode, line, station))
        {
            await _client.SubscribeAsync(filter, MqttQualityOfServiceLevel.AtLeastOnce, ct);
        }

        if (Mode != ContractMode.V1)
        {
            await TryPublishAsync(new MqttOut(GatewayTopics.GatewayState(line), "online"u8.ToArray(), true, true), ct);
        }

        foreach (var callback in _onConnected)
        {
            try
            {
                await callback(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Một việc sau khi nối hỏng không được làm rớt kết nối (rớt thì LWT bắn và nối lại sẽ hỏng tiếp).
                _logger.LogError(ex, "[Mqtt] on-connect step failed");
            }
        }

        _logger.LogInformation("[Mqtt] online as line {Line} of station {Station} ({Mode}, session present: {Present})",
            line, station, Mode, login.IsSessionPresent);

        while (!ct.IsCancellationRequested && _client.IsConnected)
        {
            await Task.Delay(ConnectionPoll, ct);
        }

        if (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("connection lost");
        }
    }

    private async Task ProcessDownlinkAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var (topic, payload) in _downlink.Reader.ReadAllAsync(ct))
            {
                foreach (var (match, handle) in _handlers.Where(h => h.Match(topic)))
                {
                    try
                    {
                        await handle(topic, payload, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        _logger.LogError(ex, "[Mqtt] downlink on {Topic} failed", topic);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }
}
