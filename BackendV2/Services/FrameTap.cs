using System.Threading.Channels;

namespace BackendV2.Services;

/// <summary>Một JPEG từ camera và lúc nó tới backend (<see cref="TimeProvider.GetTimestamp"/>).</summary>
public sealed record CameraFrame(byte[] Jpeg, long Timestamp);

/// <summary>
/// Bản sao luồng JPEG của một camera, tạo bởi <see cref="CameraRelayRegistry.TapFrames"/>.
/// Dispose để ngừng nhận; <see cref="Frames"/> khi đó kết thúc.
/// </summary>
public sealed class FrameTap : IDisposable
{
    private readonly Channel<CameraFrame> _channel = Channel.CreateBounded<CameraFrame>(
        new BoundedChannelOptions(CameraRelayRegistry.TapCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

    private readonly Action _detach;
    private int _disposed;

    internal FrameTap(Action detach)
    {
        _detach = detach;
    }

    public ChannelReader<CameraFrame> Frames => _channel.Reader;

    internal void Offer(CameraFrame frame) => _channel.Writer.TryWrite(frame);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _detach();
        _channel.Writer.TryComplete();
    }
}
