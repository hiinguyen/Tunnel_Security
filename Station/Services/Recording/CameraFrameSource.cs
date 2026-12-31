using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MediaRecording;

namespace Station.Services.Recording;

/// <summary>
/// Đọc từng ảnh JPEG của một camera, độc lập với ô video trên giao diện:
/// ws/wss (relay BackendV2: mỗi message nhị phân là một ảnh) hoặc http/https MJPEG multipart.
/// Kết thúc khi phía nguồn đóng kết nối; lỗi mạng được ném ra cho bên gọi tự kết nối lại.
/// </summary>
public static class CameraFrameSource
{
    /// <summary>Message lớn hơn mức này không thể là khung camera hợp lệ.</summary>
    public const int MaxFrameBytes = 8 * 1024 * 1024;

    private const int ReceiveChunkBytes = 64 * 1024;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static bool IsSupported(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme is "ws" or "wss" or "http" or "https";

    public static IAsyncEnumerable<byte[]> ReadFramesAsync(Uri uri, CancellationToken ct) =>
        uri.Scheme is "ws" or "wss" ? ReadWebSocketAsync(uri, ct) : ReadHttpMjpegAsync(uri, ct);

    private static async IAsyncEnumerable<byte[]> ReadWebSocketAsync(Uri uri, [EnumeratorCancellation] CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            connectCts.CancelAfter(ConnectTimeout);
            await socket.ConnectAsync(uri, connectCts.Token).ConfigureAwait(false);
        }

        var chunk = new byte[ReceiveChunkBytes];
        using var message = new MemoryStream();
        while (true)
        {
            message.SetLength(0);
            var tooLarge = false;
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(chunk, ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close) yield break;
                if (message.Length + result.Count > MaxFrameBytes) tooLarge = true;
                else message.Write(chunk, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (tooLarge || result.MessageType != WebSocketMessageType.Binary) continue;
            var frame = message.ToArray();
            if (JpegInfo.IsJpeg(frame)) yield return frame;
        }
    }

    private static async IAsyncEnumerable<byte[]> ReadHttpMjpegAsync(Uri uri, [EnumeratorCancellation] CancellationToken ct)
    {
        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        var splitter = new MjpegStreamSplitter();
        var chunk = new byte[ReceiveChunkBytes];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false);
            if (read == 0) yield break;
            foreach (var frame in splitter.Append(chunk.AsSpan(0, read)))
                yield return frame;
        }
    }
}
