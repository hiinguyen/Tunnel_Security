using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Station.Controls;

/// <summary>
/// Camera slot control.  Two display modes (priority order):
///   1. StreamUrl set     → MJPEG stream via &lt;img&gt; tag (backend /api/cameras/{id}/stream)
///   2. Offline / no URL → dark "Mất tín hiệu" placeholder
/// </summary>
public sealed partial class CameraVideoControl : UserControl
{
    private const string TokenRequest = "stream-token";

    private bool _webViewReady;
    private int _loadGeneration;
    private string? _currentContent; // track last-rendered state to avoid redundant navigations

    /// <summary>
    /// Cấp access token còn hạn cho luồng WebSocket của BackendV2; null khi URL không thuộc backend đang dùng.
    /// Trang hỏi lại ở mỗi lần nối nên luồng nối lại sau nhiều giờ vẫn có token mới.
    /// </summary>
    public static Func<Uri, Task<string?>>? StreamTokenProvider { get; set; }

    public CameraVideoControl()
    {
        InitializeComponent();
        Loaded   += OnLoaded;
        Unloaded += OnUnloaded;
    }

    // ── Dependency Properties ─────────────────────────────────────────────────

    public static readonly DependencyProperty StreamUrlProperty =
        DependencyProperty.Register(nameof(StreamUrl), typeof(string), typeof(CameraVideoControl),
            new PropertyMetadata(null, (d, _) => ((CameraVideoControl)d).UpdateContent()));


    public static readonly DependencyProperty IsOnlineProperty =
        DependencyProperty.Register(nameof(IsOnline), typeof(bool), typeof(CameraVideoControl),
            new PropertyMetadata(false, (d, _) => ((CameraVideoControl)d).UpdateContent()));

    public static readonly DependencyProperty IsStreamEnabledProperty =
        DependencyProperty.Register(nameof(IsStreamEnabled), typeof(bool), typeof(CameraVideoControl),
            new PropertyMetadata(true, (d, _) => ((CameraVideoControl)d).UpdateContent()));

    public static readonly DependencyProperty SelectedResolutionProperty =
        DependencyProperty.Register(nameof(SelectedResolution), typeof(string), typeof(CameraVideoControl),
            new PropertyMetadata("320×240", (d, _) => ((CameraVideoControl)d).UpdateContent()));

    public string? StreamUrl
    {
        get => (string?)GetValue(StreamUrlProperty);
        set => SetValue(StreamUrlProperty, value);
    }

    public bool IsOnline
    {
        get => (bool)GetValue(IsOnlineProperty);
        set => SetValue(IsOnlineProperty, value);
    }

    public bool IsStreamEnabled
    {
        get => (bool)GetValue(IsStreamEnabledProperty);
        set => SetValue(IsStreamEnabledProperty, value);
    }

    public string SelectedResolution
    {
        get => (string)GetValue(SelectedResolutionProperty);
        set => SetValue(SelectedResolutionProperty, value);
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // EnsureCoreWebView2Async takes a while, and the control can be unloaded (window closed,
        // card re-parented) before it completes. The generation tells a stale continuation apart.
        var generation = ++_loadGeneration;

        try
        {
            await VideoView.EnsureCoreWebView2Async();

            if (generation != _loadGeneration || !IsLoaded || VideoView.CoreWebView2 == null) return;

            VideoView.CoreWebView2.Settings.IsStatusBarEnabled          = false;
            VideoView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            VideoView.CoreWebView2.Settings.IsZoomControlEnabled         = false;
            VideoView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;

            VideoView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
            VideoView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

            _webViewReady = true;
            UpdateContent();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CameraVideoControl] WebView2 init failed: {ex.Message}");
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _loadGeneration++;
        _webViewReady = false;
        _currentContent = null;
    }

    private async void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            if (args.TryGetWebMessageAsString() != TokenRequest || !Uri.TryCreate(StreamUrl, UriKind.Absolute, out var stream)) return;

            var token = StreamTokenProvider is { } provider ? await provider(stream) : null;
            if (_webViewReady) sender.PostWebMessageAsString(token ?? string.Empty);
        }
        catch (Exception ex)
        {
            // Không trả lời thì trang tự hỏi lại; lỗi ở đây không được lọt ra vòng thông điệp của cửa sổ.
            System.Diagnostics.Debug.WriteLine($"[CameraVideoControl] Token request failed: {ex.Message}");
        }
    }

    // ── Content routing ───────────────────────────────────────────────────────

    private void UpdateContent()
    {
        if (!_webViewReady) return;

        if (!IsStreamEnabled) { Navigate("paused", BuildPausedPage()); return; }
        if (!IsOnline) { Navigate("offline", BuildOfflinePage()); return; }

        if (!string.IsNullOrEmpty(StreamUrl))
        {
            var res = SelectedResolution ?? "320×240";
            var isWebSocket = StreamUrl.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)
                           || StreamUrl.StartsWith("wss://", StringComparison.OrdinalIgnoreCase);
            var html = isWebSocket ? BuildWebSocketStreamPage(StreamUrl) : BuildStreamPage(StreamUrl, res);
            Navigate($"stream:{StreamUrl}:{res}", html);
            return;
        }

        Navigate("offline", BuildOfflinePage());
    }

    private void Navigate(string key, string html)
    {
        if (_currentContent == key) return;

        // Property-changed callbacks reach this method long after the hosting window may have
        // closed; a WebView2 that is already torn down throws COMException (E_FAIL), and that
        // must not escape into the dispatcher callback that raised the change.
        var core = IsLoaded ? VideoView.CoreWebView2 : null;
        if (core == null) return;

        try
        {
            core.NavigateToString(html);
            _currentContent = key;
        }
        catch (Exception ex)
        {
            _webViewReady = false;
            System.Diagnostics.Debug.WriteLine($"[CameraVideoControl] Navigate failed: {ex.Message}");
            Station.Services.CrashLog.Write("CameraVideoControl.Navigate", ex);
        }
    }

    // ── Page builders ─────────────────────────────────────────────────────────

    private static string BuildOfflinePage() => @"<!DOCTYPE html><html>
<body style='margin:0;background:#060606;display:flex;align-items:center;
             justify-content:center;height:100vh;flex-direction:column;gap:10px;
             font-family:Consolas,monospace'>
  <div style='color:#374151;font-size:32px;line-height:1'>◌</div>
  <div style='color:#6B7280;font-size:10px;letter-spacing:.12em'>MẤT TÍN HIỆU</div>
</body></html>";

    private static string BuildPausedPage() => @"<!DOCTYPE html><html>
<body style='margin:0;background:#0a0d14;display:flex;align-items:center;
             justify-content:center;height:100vh;flex-direction:column;gap:12px;
             font-family:Consolas,monospace'>
  <div style='width:48px;height:48px;border-radius:50%;background:#1e2a3a;
              display:flex;align-items:center;justify-content:center'>
    <div style='display:flex;gap:5px'>
      <div style='width:5px;height:20px;background:#3b82f6;border-radius:2px'></div>
      <div style='width:5px;height:20px;background:#3b82f6;border-radius:2px'></div>
    </div>
  </div>
  <div style='color:#3b82f6;font-size:10px;letter-spacing:.14em;font-weight:bold'>ĐÃ TẮT LUỒNG</div>
  <div style='color:#374151;font-size:9px;letter-spacing:.06em'>Bấm ▶ để bật lại</div>
</body></html>";

    // Use /frame (single-JPEG poll) instead of /stream (MJPEG) to bypass
    // Chromium's internal MJPEG buffer: it accumulates frames then flushes
    // in a burst, which is the root cause of the "frame jump" artifact.
    // The resolution string (e.g. "640×480") is forwarded as ?w=&h= query params
    // so the backend can resize frames before returning them.
    // URL lấy từ CSDL nên phải mã hóa JSON trước khi vào script: bộ mã hóa mặc định đổi cả nháy đơn và dấu nhỏ hơn.
    private static string BuildStreamPage(string streamUrl, string resolution)
    {
        var slashStream = streamUrl.LastIndexOf("/stream");
        var frameUrl    = (slashStream >= 0 ? streamUrl[..slashStream] : streamUrl) + "/frame";

        // Build resolution query segment — split on Unicode multiplication sign ×
        string resQuery = "";
        var parts = resolution.Split('×');
        if (parts.Length == 2
            && int.TryParse(parts[0].Trim(), out int rw)
            && int.TryParse(parts[1].Trim(), out int rh))
            resQuery = $"&w={rw}&h={rh}";

        return $@"<!DOCTYPE html><html>
<body style='margin:0;background:#000;overflow:hidden;width:100vw;height:100vh'>
  <canvas id='cv' style='position:absolute;inset:0;width:100%;height:100%'></canvas>
  <img id='buf' style='display:none'>
  <script>
    var cv  = document.getElementById('cv');
    var ctx = cv.getContext('2d');
    var img = document.getElementById('buf');
    var url = {JsonSerializer.Serialize(frameUrl)};
    var on  = true;

    function resize() {{ cv.width = innerWidth || 320; cv.height = innerHeight || 240; }}
    resize();
    window.onresize = resize;

    img.onload = function() {{
      ctx.drawImage(img, 0, 0, cv.width, cv.height);
      if (on) setTimeout(poll, 20);
    }};
    img.onerror = function() {{
      if (on) setTimeout(poll, 500);
    }};

    function poll() {{
      img.src = url + '?_=' + Date.now() + '{resQuery}';
    }}

    poll();
    window.addEventListener('beforeunload', function() {{ on = false; }});
  </script>
</body></html>";
    }

    // BackendV2's camera relay is a WebSocket push (/ws/camera/{id}/view): Binary messages are JPEG frames,
    // Text messages are YOLO detections JSON from the node (pixel coordinates of the source image).
    // Boxes are drawn on the frame that follows the detections and dropped when older than 1 s,
    // so a node that stops sending metadata does not leave stale boxes on screen.
    private static string BuildWebSocketStreamPage(string wsUrl)
    {
        return $@"<!DOCTYPE html><html>
<body style='margin:0;background:#000;overflow:hidden;width:100vw;height:100vh'>
  <canvas id='cv' style='position:absolute;inset:0;width:100%;height:100%'></canvas>
  <img id='buf' style='display:none'>
  <script>
    var cv  = document.getElementById('cv');
    var ctx = cv.getContext('2d');
    var img = document.getElementById('buf');
    var url = {JsonSerializer.Serialize(wsUrl)};
    var on  = true;
    var ws  = null;
    var currentBlobUrl = null;
    var dets = null;

    function resize() {{ cv.width = innerWidth || 320; cv.height = innerHeight || 240; }}
    resize();
    window.onresize = resize;

    var boxesShown = false;

    function drawBoxes() {{
      if (!dets || Date.now() - dets.at > 1000 || !img.naturalWidth) return;
      boxesShown = true;
      var sx = cv.width / img.naturalWidth, sy = cv.height / img.naturalHeight;
      ctx.lineWidth = 2;
      ctx.font = '13px Segoe UI, sans-serif';
      dets.objects.forEach(function(o) {{
        var x = o.box[0] * sx, y = o.box[1] * sy, w = (o.box[2] - o.box[0]) * sx, h = (o.box[3] - o.box[1]) * sy;
        var label = '#' + o.track + ' ' + Math.round(o.conf * 100) + '%';
        ctx.strokeStyle = '#00E676';
        ctx.strokeRect(x, y, w, h);
        ctx.fillStyle = '#00E676';
        ctx.fillRect(x, Math.max(0, y - 18), ctx.measureText(label).width + 8, 18);
        ctx.fillStyle = '#000';
        ctx.fillText(label, x + 4, Math.max(13, y - 5));
      }});
    }}

    img.onload = function() {{
      ctx.drawImage(img, 0, 0, cv.width, cv.height);
      boxesShown = false;
      drawBoxes();
      if (currentBlobUrl) {{ URL.revokeObjectURL(currentBlobUrl); currentBlobUrl = null; }}
    }};

    // Frames stop when the node goes away; repaint the last frame without boxes once they are stale.
    setInterval(function() {{
      if (boxesShown && (!dets || Date.now() - dets.at > 1000)) {{
        ctx.drawImage(img, 0, 0, cv.width, cv.height);
        boxesShown = false;
      }}
    }}, 250);

    // The access token never sits in the page: it is asked for on every (re)connect.
    var retry = null;
    function connect() {{
      if (!on) return;
      clearTimeout(retry);
      retry = setTimeout(connect, 10000);
      window.chrome.webview.postMessage('{TokenRequest}');
    }}
    window.chrome.webview.addEventListener('message', function(ev) {{
      clearTimeout(retry);
      if (on && (!ws || ws.readyState === WebSocket.CLOSED)) open(ev.data);
    }});

    function open(token) {{
      ws = new WebSocket(token ? url + '?access_token=' + encodeURIComponent(token) : url);
      ws.binaryType = 'blob';
      ws.onmessage = function(ev) {{
        if (typeof ev.data === 'string') {{
          var msg = JSON.parse(ev.data);
          if (msg.type === 'detections') dets = {{ objects: msg.objects, at: Date.now() }};
          return;
        }}
        if (currentBlobUrl) URL.revokeObjectURL(currentBlobUrl);
        currentBlobUrl = URL.createObjectURL(ev.data);
        img.src = currentBlobUrl;
      }};
      ws.onclose = function() {{ if (on) retry = setTimeout(connect, 1000); }};
      ws.onerror = function() {{ ws.close(); }};
    }}

    connect();
    window.addEventListener('beforeunload', function() {{ on = false; if (ws) ws.close(); }});
  </script>
</body></html>";
    }

}
