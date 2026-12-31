using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Station.Services;
using Station.Views;

namespace Station
{
    public sealed partial class MainWindow : Window
    {
        private static readonly TimeSpan IdleSessionTimeout = TimeSpan.FromMinutes(15);
        private readonly StationConfigService _configService;
        private readonly ThemeService _themeService;
        private readonly SessionIdleMonitor _idleMonitor;
        private readonly Dictionary<Type, Window> _openWindows = new();
        private bool _isSessionLocking;
        private bool _isClosed;

        public MainWindow()
        {
            InitializeComponent();
            _configService = new StationConfigService();
            _themeService = ThemeService.Instance;
            _idleMonitor = new SessionIdleMonitor(IdleSessionTimeout);
            Station.Controls.AlertFlashHost.Attach(this);

            Title = "Trạm Nghĩa Đô - Hệ thống giám sát xâm nhập";

            // Set window to maximized/fullscreen for 4K dashboard
            MaximizeWindow(this);

            // Subscribe to theme changes
            _themeService.ThemeChanged += OnThemeChanged;
            Closed += MainWindow_Closed;
            _idleMonitor.IdleTimeoutReached += IdleMonitor_IdleTimeoutReached;
            _idleMonitor.RegisterWindow(this);
            _idleMonitor.Start();

            // Apply current theme (default to Dark for 4K monitoring)
            _themeService.SetTheme(ElementTheme.Dark);
            ApplyTheme(ElementTheme.Dark);

            // Load station info
            _ = InitializeAsync();
        }

        private async System.Threading.Tasks.Task InitializeAsync()
        {
            try
            {
                // Load station info if configured
                var config = await _configService.GetConfigAsync();
                if (config != null)
                {
                    Title = $"{config.StationName} - Hệ thống giám sát xâm nhập";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading config: {ex.Message}");
            }

            // Navigate to MonitoringDashboard in the main frame
            MonitoringFrame.Navigate(typeof(MonitoringDashboardPage));
        }

        /// <summary>
        /// Reload station configuration (called after saving new config)
        /// </summary>
        public async System.Threading.Tasks.Task ReloadStationConfigAsync()
        {
            try
            {
                var config = await _configService.GetConfigAsync();
                if (config != null)
                {
                    Title = $"{config.StationName} - Hệ thống giám sát xâm nhập";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error reloading config: {ex.Message}");
            }
        }

        private void OnThemeChanged(object? sender, ElementTheme theme)
        {
            if (_isClosed)
            {
                return;
            }

            DispatcherQueue.TryEnqueue(() =>
            {
                ApplyTheme(theme);
            });
        }

        private void ApplyTheme(ElementTheme theme)
        {
            if (_isClosed)
            {
                return;
            }

            try
            {
                if (Content is FrameworkElement rootElement)
                {
                    rootElement.RequestedTheme = theme;
                }
            }
            catch (COMException)
            {
                return;
            }

            var invalidWindowTypes = new List<Type>();

            foreach (var entry in _openWindows)
            {
                try
                {
                    if (entry.Value.Content is FrameworkElement element)
                    {
                        element.RequestedTheme = theme;
                    }
                }
                catch (COMException)
                {
                    invalidWindowTypes.Add(entry.Key);
                }
            }

            foreach (var windowType in invalidWindowTypes)
            {
                _openWindows.Remove(windowType);
            }

            System.Diagnostics.Debug.WriteLine($"Theme changed to: {theme}");
        }

        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            _isClosed = true;
            _themeService.ThemeChanged -= OnThemeChanged;
            _idleMonitor.IdleTimeoutReached -= IdleMonitor_IdleTimeoutReached;
            _idleMonitor.Dispose();
            FinishRecordings();
        }

        private static readonly TimeSpan RecordingShutdownTimeout = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Đóng mọi file video đang ghi để chúng có bảng chỉ mục và phát được. Các phiên ghi chạy
        /// trên thread pool (không cần luồng UI) nên chờ đồng bộ ở đây không gây khóa chết.
        /// </summary>
        private static void FinishRecordings()
        {
            try
            {
                if (!Station.Services.Recording.RecordingService.Instance.StopAllAsync().Wait(RecordingShutdownTimeout))
                    CrashLog.Write("MainWindow.FinishRecordings", new TimeoutException("Chưa đóng xong file video khi thoát."));
            }
            catch (Exception ex)
            {
                CrashLog.Write("MainWindow.FinishRecordings", ex);
            }
        }

        public void OpenPageInNewWindow<TPage>(string title) where TPage : Page, new()
        {
            var pageType = typeof(TPage);

            // Check if window is already open
            if (_openWindows.ContainsKey(pageType))
            {
                // Activate existing window
                _openWindows[pageType].Activate();
                return;
            }

            Window? newWindow = null;
            Frame? frame = null;

            try
            {
                // Create new window
                newWindow = new Window
                {
                    Title = $"{title} - Trạm Nghĩa Đô",
                    SystemBackdrop = new MicaBackdrop()
                };

                // Create frame with the page
                frame = new Frame
                {
                    Background = Application.Current.Resources["BackgroundSecondaryBrush"] as Microsoft.UI.Xaml.Media.Brush
                };

                frame.Navigate(pageType);
                newWindow.Content = frame;

                // Apply current theme
                frame.RequestedTheme = _themeService.CurrentTheme;

                // Cửa sổ module cũng nháy đỏ khi có cảnh báo
                Station.Controls.AlertFlashHost.Attach(newWindow);

                // Multi-monitor control room: move the module onto another display first, then
                // maximize, since Maximize() fills whichever display the window currently sits on.
                MoveToModuleDisplay(newWindow);
                MaximizeWindow(newWindow);

                // Handle window closed event. WinUI raises no Unloaded for the page of a closed
                // Window, so the page is released explicitly here; otherwise its timers and
                // data-service subscriptions keep updating a dead visual tree and the app fails
                // later inside a dispatcher callback.
                var closingWindow = newWindow;
                var closingFrame = frame;
                newWindow.Closed += (s, e) =>
                {
                    _idleMonitor.UnregisterWindow(closingWindow);
                    _openWindows.Remove(pageType);
                    ReleasePage(closingFrame);
                    System.Diagnostics.Debug.WriteLine($"Closed window: {title}");
                };

                // Track the window
                _openWindows[pageType] = newWindow;
                _idleMonitor.RegisterWindow(newWindow);

                // Activate the window
                newWindow.Activate();

                System.Diagnostics.Debug.WriteLine($"Opened new window: {title}");
            }
            catch (Exception ex)
            {
                // Page construction or window setup failed: do not leave a half-built, untracked
                // window (and its page subscriptions) behind.
                System.Diagnostics.Debug.WriteLine($"Failed to open window '{title}': {ex}");
                Station.Services.CrashLog.Write($"OpenPageInNewWindow<{pageType.Name}>", ex);

                _openWindows.Remove(pageType);
                if (newWindow != null)
                {
                    _idleMonitor.UnregisterWindow(newWindow);
                }

                if (frame != null)
                {
                    ReleasePage(frame);
                }

                try
                {
                    newWindow?.Close();
                }
                catch (Exception closeEx)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to close window '{title}': {closeEx.Message}");
                }
            }
        }

        private static void ReleasePage(Frame frame)
        {
            try
            {
                if (frame.Content is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error disposing page: {ex.Message}");
            }

            try
            {
                // Detaches the page so its Unloaded handlers run and controls such as LiveCharts
                // charts stop rendering into the closed window.
                frame.Content = null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error detaching page: {ex.Message}");
            }
        }

        public async System.Threading.Tasks.Task LogoutAsync()
        {
            await CloseCurrentSessionAsync(null);
        }

        public async System.Threading.Tasks.Task LockSessionDueToInactivityAsync()
        {
            var minutes = Math.Max(1, (int)Math.Round(IdleSessionTimeout.TotalMinutes));
            await CloseCurrentSessionAsync($"Phiên làm việc đã tự khoá do không có thao tác trong {minutes} phút. Vui lòng đăng nhập lại để tiếp tục.");
        }

        private async System.Threading.Tasks.Task CloseCurrentSessionAsync(string? pendingMessage)
        {
            if (_isSessionLocking)
            {
                return;
            }

            _isSessionLocking = true;
            _idleMonitor.Stop();

            if (!string.IsNullOrWhiteSpace(pendingMessage))
            {
                SessionLockState.SetPendingMessage(pendingMessage);
            }

            AuthSession.SignOut();
            CurrentUserSession.Instance.Clear();

            foreach (var window in _openWindows.Values.ToList())
            {
                window.Close();
            }

            _openWindows.Clear();

            var loginWindow = new Window();
            var frame = new Frame();
            frame.Navigate(typeof(LoginPage));
            loginWindow.Content = frame;

            if (Application.Current is App app)
            {
                app.m_window = loginWindow;
            }

            MaximizeWindow(loginWindow);
            loginWindow.Activate();

            await System.Threading.Tasks.Task.Yield();
            Close();
        }

        private void IdleMonitor_IdleTimeoutReached(object? sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                await LockSessionDueToInactivityAsync();
            });
        }

        /// <summary>
        /// Maximize/Fullscreen a window
        /// </summary>
        private static AppWindow GetAppWindow(Window window)
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            return AppWindow.GetFromWindowId(windowId);
        }

        /// <summary>
        /// Places a module window on the display that is not hosting this dashboard, choosing the
        /// one with the fewest module windows so several statistics pages spread across monitors.
        /// With a single display the window stays where it is.
        /// </summary>
        private void MoveToModuleDisplay(Window newWindow)
        {
            try
            {
                var displays = DisplayArea.FindAll();
                if (displays.Count < 2)
                {
                    return;
                }

                var mainDisplay = DisplayArea.GetFromWindowId(GetAppWindow(this).Id, DisplayAreaFallback.Primary);

                var moduleCountByDisplay = new Dictionary<ulong, int>();
                foreach (var open in _openWindows.Values)
                {
                    try
                    {
                        var id = DisplayArea.GetFromWindowId(GetAppWindow(open).Id, DisplayAreaFallback.Nearest).DisplayId.Value;
                        moduleCountByDisplay[id] = moduleCountByDisplay.GetValueOrDefault(id) + 1;
                    }
                    catch (COMException)
                    {
                        // Window already closing; it no longer counts toward any display.
                    }
                }

                var target = displays
                    .Where(d => d.DisplayId.Value != mainDisplay.DisplayId.Value)
                    .OrderBy(d => moduleCountByDisplay.GetValueOrDefault(d.DisplayId.Value))
                    .First();

                GetAppWindow(newWindow).Move(new Windows.Graphics.PointInt32(target.WorkArea.X, target.WorkArea.Y));
            }
            catch (Exception ex)
            {
                // Placement is a convenience; a failure must never block opening the page.
                System.Diagnostics.Debug.WriteLine($"MoveToModuleDisplay failed: {ex.Message}");
            }
        }

        private static void MaximizeWindow(Window window)
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(windowId);

            if (appWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Maximize();
            }
        }
    }
}
