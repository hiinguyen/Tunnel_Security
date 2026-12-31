using System.Net.WebSockets;
using BackendV2.Auth;
using BackendV2.Services;

namespace BackendV2.Middlewares
{
    public class CameraViewMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly CameraRelayRegistry _registry;
        private readonly CameraAccess _access;

        public CameraViewMiddleware(RequestDelegate next, CameraRelayRegistry registry, CameraAccess access)
        {
            _next = next;
            _registry = registry;
            _access = access;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var path = context.Request.Path.Value;

            var isViewRequest = path is not null
                && path.StartsWith("/ws/camera/")
                && path.EndsWith("/view")
                && context.WebSockets.IsWebSocketRequest;

            if (!isViewRequest)
            {
                await _next(context);
                return;
            }

            if (!_access.CanView(context))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var segments = path!.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var cameraId = segments[2];

            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            _registry.AddViewer(cameraId, socket);

            await _registry.SendLatestFrameAsync(cameraId, socket, context.RequestAborted);

            var buffer = new byte[8192];

            try
            {
                while (socket.State == WebSocketState.Open)
                {
                    var result = await socket.ReceiveAsync(buffer, context.RequestAborted);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", context.RequestAborted);
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
            {
                // The viewer closed the tab or reloaded while a frame was being sent: the normal end of a view.
            }
            finally
            {
                _registry.RemoveViewer(cameraId, socket);
            }
        }
    }
}