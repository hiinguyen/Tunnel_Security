using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace Station.ServicesV2
{
    /// <summary>
    /// SignalR client cho BackendV2 SensorHub (/hubs/sensors): số đo, cảnh báo, trạng thái node và node mới gia nhập.
    /// Kết nối được giữ tới khi gọi <see cref="DisconnectAsync"/>: mất bao lâu cũng tự nối lại. Sự kiện phát trong lúc mất
    /// kết nối không được gửi bù, nên bên dùng phải tải lại trạng thái mỗi khi <see cref="ConnectionChanged"/> báo true.
    /// </summary>
    public class HubClient : IAsyncDisposable
    {
        private readonly string _baseUrl;
        private readonly Func<Task<string?>>? _accessTokenProvider;
        private HubConnection? _connection;
        private CancellationTokenSource? _lifetime;
        private volatile bool _isConnected;

        public event EventHandler<ReadingDto>? ReadingReceived;
        public event EventHandler<BackendAlertDto>? AlertChanged;
        public event EventHandler<NodeChangedDto>? NodeChanged;
        public event EventHandler? NodeJoined;
        public event EventHandler<bool>? ConnectionChanged;

        public bool IsConnected => _isConnected;

        public HubClient(string baseUrl, Func<Task<string?>>? accessTokenProvider = null)
        {
            _baseUrl = baseUrl;
            _accessTokenProvider = accessTokenProvider;
        }

        /// <summary>Thử kết nối tới khi được hoặc tới khi <see cref="DisconnectAsync"/> được gọi.</summary>
        public async Task ConnectAsync()
        {
            await DisconnectAsync();

            var lifetime = new CancellationTokenSource();
            var connection = BuildConnection();
            _lifetime = lifetime;
            _connection = connection;

            for (var attempt = 0; !lifetime.IsCancellationRequested; attempt++)
            {
                try
                {
                    // WithAutomaticReconnect không thử lại lần kết nối đầu tiên.
                    await connection.StartAsync(lifetime.Token);
                    SetConnected(connection, true);
                    return;
                }
                catch (Exception ex) when (!lifetime.IsCancellationRequested)
                {
                    System.Diagnostics.Debug.WriteLine($"[HubClient] Connect attempt {attempt + 1} failed: {ex.Message}");
                    SetConnected(connection, false);
                    await DelayQuietlyAsync(CappedRetryPolicy.DelayFor(attempt), lifetime.Token);
                }
                catch (Exception)
                {
                    return; // Đã ngắt chủ động trong lúc đang kết nối.
                }
            }
        }

        public async Task DisconnectAsync()
        {
            _lifetime?.Cancel();
            _lifetime = null;

            var connection = _connection;
            if (connection == null) return;

            SetConnected(connection, false);
            _connection = null;
            await connection.DisposeAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await DisconnectAsync();
        }

        private HubConnection BuildConnection()
        {
            var connection = new HubConnectionBuilder()
                .WithUrl($"{_baseUrl}/hubs/sensors", options =>
                {
                    if (_accessTokenProvider != null) options.AccessTokenProvider = _accessTokenProvider;
                })
                .WithAutomaticReconnect(new CappedRetryPolicy())
                .AddJsonProtocol(options =>
                {
                    options.PayloadSerializerOptions.PropertyNameCaseInsensitive = true;
                })
                .Build();

            connection.On<ReadingDto>("NewReading", reading => ReadingReceived?.Invoke(this, reading));
            connection.On<BackendAlertDto>("AlertChanged", alert => AlertChanged?.Invoke(this, alert));
            connection.On<NodeChangedDto>("NodeChanged", change => NodeChanged?.Invoke(this, change));
            connection.On<NodeChangedDto>("NodeJoined", _ => NodeJoined?.Invoke(this, EventArgs.Empty));

            connection.Reconnecting += _ => { SetConnected(connection, false); return Task.CompletedTask; };
            connection.Reconnected += _ => { SetConnected(connection, true); return Task.CompletedTask; };
            connection.Closed += _ => { SetConnected(connection, false); return Task.CompletedTask; };
            return connection;
        }

        private void SetConnected(HubConnection source, bool connected)
        {
            // Kết nối cũ có thể báo Closed sau khi kết nối mới đã thay nó.
            if (!ReferenceEquals(source, _connection)) return;

            _isConnected = connected;
            ConnectionChanged?.Invoke(this, connected);
        }

        private static async Task DelayQuietlyAsync(TimeSpan delay, CancellationToken token)
        {
            try { await Task.Delay(delay, token); }
            catch (OperationCanceledException) { /* Ngắt chủ động: vòng lặp gọi tự dừng. */ }
        }
    }

    /// <summary>Chờ 1, 3, 5, 10 giây rồi cứ 30 giây một lần, không bao giờ bỏ cuộc.</summary>
    internal sealed class CappedRetryPolicy : IRetryPolicy
    {
        private static readonly int[] DelaySeconds = { 1, 3, 5, 10, 30 };

        public TimeSpan? NextRetryDelay(RetryContext retryContext) => DelayFor(retryContext.PreviousRetryCount);

        public static TimeSpan DelayFor(long attempt) =>
            TimeSpan.FromSeconds(DelaySeconds[Math.Min(attempt, DelaySeconds.Length - 1)]);
    }

    /// <summary>
    /// Khớp field-for-field với BackendV2.Models.Reading. Level là int vì BackendV2 không
    /// cấu hình JsonStringEnumConverter — 0=Normal, 1=Warning, 2=Critical.
    /// </summary>
    public class ReadingDto
    {
        public int Id { get; set; }
        public string SensorId { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }
        public double Value { get; set; }
        public string? Description { get; set; }
        public string? NodeId { get; set; }
        public short? NodeByteId { get; set; }
        public short? SensorByteId { get; set; }
        public short? Seq { get; set; }
        public int Level { get; set; }
        public bool Crc8Ok { get; set; }
    }
}
