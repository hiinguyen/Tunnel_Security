namespace BackendV2.Gateway.Ingress;

/// <summary>
/// Bỏ bản lặp do MQTT QoS 1 theo khoá (<c>gw</c>, <c>boot</c>, <c>seq</c>), nhớ 60 s (Phụ lục A Mục 1).
/// Khi một Gateway xuất hiện với <c>boot</c> khác thì bộ nhớ của riêng Gateway đó bị xoá (<c>seq</c> về 0 khi <c>boot</c> tăng).
/// Thời gian do người gọi đưa vào (mốc nhận đã đóng một lần), nên test được bằng đồng hồ giả.
/// Mỗi khoá chỉ sống 60 s kể từ lần đầu thấy; thấy lại không gia hạn.
/// </summary>
public sealed class DuplicateFilter
{
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(60);

    private readonly TimeSpan _window;
    private readonly object _gate = new();
    private readonly Dictionary<int, GatewayMemory> _gateways = new();

    public DuplicateFilter() : this(DefaultWindow)
    {
    }

    public DuplicateFilter(TimeSpan window)
    {
        _window = window;
    }

    /// <summary>Tổng số khoá đang nhớ (kiểm tra bộ nhớ không phình).</summary>
    public int RememberedKeys
    {
        get
        {
            lock (_gate)
            {
                return _gateways.Values.Sum(g => g.Seen.Count);
            }
        }
    }

    /// <summary>True nếu (gw, boot, seq) đã thấy trong cửa sổ; nếu chưa thì nhớ lại và trả false.</summary>
    public bool IsDuplicate(int gateway, long boot, long seq, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_gateways.TryGetValue(gateway, out var memory))
            {
                memory = _gateways[gateway] = new GatewayMemory(boot);
            }
            else if (memory.Boot != boot)
            {
                // Khác boot (tăng sau khởi động lại, hoặc kho bền của Gateway bị xoá): bộ nhớ cũ không còn nghĩa.
                memory.Seen.Clear();
                memory.Order.Clear();
                memory.Boot = boot;
            }

            while (memory.Order.TryPeek(out var oldest, out var at) && now - at >= _window)
            {
                memory.Order.Dequeue();
                if (memory.Seen.TryGetValue(oldest, out var seenAt) && seenAt == at)
                {
                    memory.Seen.Remove(oldest);
                }
            }

            if (memory.Seen.ContainsKey(seq))
            {
                return true;
            }

            memory.Seen[seq] = now;
            memory.Order.Enqueue(seq, now);
            return false;
        }
    }

    private sealed class GatewayMemory(long boot)
    {
        public long Boot = boot;
        public readonly Dictionary<long, DateTimeOffset> Seen = new();
        public readonly PriorityQueue<long, DateTimeOffset> Order = new();
    }
}
