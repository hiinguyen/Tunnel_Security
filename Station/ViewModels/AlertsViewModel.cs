using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Station.Models;
using Station.Services;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Collections.Generic;
using LiveChartsCore.Kernel.Sketches;

namespace Station.ViewModels
{
    public enum AlertSidebarMode
    {
        Summary,
        History,
        Processing
    }

    public partial class AlertsViewModel : ObservableObject, IDisposable
    {
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsSidebarSummaryVisible))]
        [NotifyPropertyChangedFor(nameof(IsSidebarHistoryVisible))]
        [NotifyPropertyChangedFor(nameof(IsSidebarProcessingVisible))]
        private AlertSidebarMode _sidebarMode = AlertSidebarMode.Summary;

        public bool IsSidebarSummaryVisible => SidebarMode == AlertSidebarMode.Summary;
        public bool IsSidebarHistoryVisible => SidebarMode == AlertSidebarMode.History;
        public bool IsSidebarProcessingVisible => SidebarMode == AlertSidebarMode.Processing;

        // Commands to switch modes
        [RelayCommand]
        private void ShowSummary() => SidebarMode = AlertSidebarMode.Summary;

        [RelayCommand]
        private void ShowHistory() => SidebarMode = AlertSidebarMode.History;

        [RelayCommand]
        private void ShowProcessing() => SidebarMode = AlertSidebarMode.Processing;
        #region Filter Properties

        private string _selectedLine = "Tất cả tuyến";
        public string SelectedLine
        {
            get => _selectedLine;
            set { SetProperty(ref _selectedLine, value); ApplyFilters(); }
        }

        private string _selectedNode = "Tất cả nút";
        public string SelectedNode
        {
            get => _selectedNode;
            set { SetProperty(ref _selectedNode, value); ApplyFilters(); }
        }

        private string _selectedSeverity = "Tất cả mức độ";
        public string SelectedSeverity
        {
            get => _selectedSeverity;
            set { SetProperty(ref _selectedSeverity, value); ApplyFilters(); }
        }

        private string _selectedStatus = "Tất cả trạng thái";
        public string SelectedStatus
        {
            get => _selectedStatus;
            set { SetProperty(ref _selectedStatus, value); ApplyFilters(); }
        }

        private string _selectedCategory = "Tất cả loại";
        public string SelectedCategory
        {
            get => _selectedCategory;
            set { SetProperty(ref _selectedCategory, value); ApplyFilters(); }
        }

        private string _selectedPeriod = "Hôm nay";
        public string SelectedPeriod
        {
            get => _selectedPeriod;
            set { SetProperty(ref _selectedPeriod, value); ApplyFilters(); CalculateStatistics(); }
        }

        private string _searchQuery = string.Empty;
        public string SearchQuery
        {
            get => _searchQuery;
            set { SetProperty(ref _searchQuery, value); ApplyFilters(); }
        }

        #endregion

        #region Collections

        public ObservableCollection<string> Lines { get; } = new();
        public ObservableCollection<string> Nodes { get; } = new();
        public ObservableCollection<string> Severities { get; } = new();
        public ObservableCollection<string> Statuses { get; } = new();
        public ObservableCollection<string> Categories { get; } = new();
        public ObservableCollection<string> Periods { get; } = new();

        public ObservableCollection<AlertItemViewModel> AllAlerts { get; } = new();
        public ObservableCollection<AlertItemViewModel> FilteredAlerts { get; } = new();

        #endregion

        #region Statistics

        private int _totalAlerts;
        public int TotalAlerts { get => _totalAlerts; set => SetProperty(ref _totalAlerts, value); }

        private int _filteredCount;
        public int FilteredCount { get => _filteredCount; set => SetProperty(ref _filteredCount, value); }

        private int _unprocessedCount;
        public int UnprocessedCount { get => _unprocessedCount; set => SetProperty(ref _unprocessedCount, value); }

        private int _acknowledgedCount;
        public int AcknowledgedCount { get => _acknowledgedCount; set => SetProperty(ref _acknowledgedCount, value); }

        private int _inProgressCount;
        public int InProgressCount { get => _inProgressCount; set => SetProperty(ref _inProgressCount, value); }

        private int _resolvedCount;
        public int ResolvedCount { get => _resolvedCount; set => SetProperty(ref _resolvedCount, value); }

        private int _criticalCount;
        public int CriticalCount { get => _criticalCount; set => SetProperty(ref _criticalCount, value); }

        private int _highCount;
        public int HighCount { get => _highCount; set => SetProperty(ref _highCount, value); }

        private int _mediumCount;
        public int MediumCount { get => _mediumCount; set => SetProperty(ref _mediumCount, value); }

        private int _lowCount;
        public int LowCount { get => _lowCount; set => SetProperty(ref _lowCount, value); }

        // Warning = High + Medium (matches HTML 3-card layout)
        public int WarningCount => HighCount + MediumCount;

        private int _todayCount;
        public int TodayCount { get => _todayCount; set => SetProperty(ref _todayCount, value); }

        private int _weekCount;
        public int WeekCount { get => _weekCount; set => SetProperty(ref _weekCount, value); }

        private int _monthCount;
        public int MonthCount { get => _monthCount; set => SetProperty(ref _monthCount, value); }

        #endregion

        #region Error

        [ObservableProperty] private bool _hasError;
        [ObservableProperty] private string _errorTitle = string.Empty;
        [ObservableProperty] private string _errorMessage = string.Empty;

        #endregion

        #region Selected Alert

        private AlertItemViewModel? _selectedAlert;
        public AlertItemViewModel? SelectedAlert
        {
            get => _selectedAlert;
            set => SetProperty(ref _selectedAlert, value);
        }

        #endregion

        #region Charts

        public ISeries[] AlertTrendSeries { get; private set; } = Array.Empty<ISeries>();
        public IEnumerable<ICartesianAxis> AlertTrendXAxes { get; private set; } = Array.Empty<Axis>();
        public IEnumerable<ICartesianAxis> AlertTrendYAxes { get; private set; } = Array.Empty<Axis>();

        public ISeries[] SeverityPieSeries { get; private set; } = Array.Empty<ISeries>();

        private const int TrendDays = 7;

        // Các series giữ nguyên, chỉ giá trị bên trong đổi: XAML bind biểu đồ một lần.
        private readonly ObservableCollection<double> _trendValues = new(new double[TrendDays]);
        private readonly ObservableCollection<int> _criticalSlice = new() { 0 };
        private readonly ObservableCollection<int> _highSlice = new() { 0 };
        private readonly ObservableCollection<int> _mediumSlice = new() { 0 };
        private readonly ObservableCollection<int> _lowSlice = new() { 0 };

        #endregion

        // API mode support
        private ApiSensorClient? _apiClient;
        private bool _useApiMode;
        private bool _isDisposed;

        public AlertsViewModel() : this(useApi: false)
        {
        }

        public AlertsViewModel(bool useApi)
        {
            _useApiMode = useApi;

            if (_useApiMode)
            {
                InitializeApiMode();
            }
            else
            {
                InitializeLocalMode();
            }

            InitializeFilters();
            InitializeCharts();
            ReloadAlerts();
        }

        private async void InitializeApiMode()
        {
            try
            {
                _apiClient = new ApiSensorClient();
                _apiClient.SensorUpdated += OnApiSensorUpdated;
                await _apiClient.ConnectAsync();
                System.Diagnostics.Debug.WriteLine("[AlertsViewModel] Connected to API for real-time updates");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AlertsViewModel] Failed to connect to API: {ex.Message}");
                // Fall back to local mode
                InitializeLocalMode();
            }
        }

        private void InitializeLocalMode()
        {
            DataServiceLocator.Current.AlertsUpdated += OnAlertsUpdated;
        }

        /// <summary>
        /// Called when the hosting window closes (WinUI raises no Unloaded for a closed Window):
        /// drops the data-service subscription and closes the optional SignalR client.
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            DataServiceLocator.Current.AlertsUpdated -= OnAlertsUpdated;

            var apiClient = _apiClient;
            if (apiClient != null)
            {
                apiClient.SensorUpdated -= OnApiSensorUpdated;
                _ = apiClient.DisposeAsync().AsTask();
            }
        }

        private void OnApiSensorUpdated(object? sender, ApiSensorUpdate e)
        {
            // Check thresholds and generate alert if needed
            // This requires threshold info - for now we just track the updates
            System.Diagnostics.Debug.WriteLine($"[AlertsViewModel] API Sensor update: {e.Name} = {e.CurrentValue} {e.Unit}");
        }

        // Raise trên UI thread (xem IDataService).
        private void OnAlertsUpdated(object? sender, EventArgs e)
        {
            if (!_isDisposed) ReloadAlerts();
        }

        private void ReloadAlerts()
        {
            AllAlerts.Clear();
            foreach (var alert in DataServiceLocator.Current.AlertHistory)
            {
                AllAlerts.Add(AlertItemViewModel.From(alert));
            }

            if (SelectedAlert is { } selected) SelectedAlert = AllAlerts.FirstOrDefault(a => a.Id == selected.Id);

            ApplyFilters();
            CalculateStatistics();
        }

        private void InitializeFilters()
        {
            // Lines
            Lines.Add("Tất cả tuyến");
            Lines.Add("Cống Xuân Thủy");
            Lines.Add("Cống Cầu Giấy");
            Lines.Add("Cống Trần Thái Tông");
            Lines.Add("Cống Duy Tân");
            Lines.Add("Cống Phạm Văn Đồng");
            Lines.Add("Cống Nguyễn Phong Sắc");

            // Nodes - will update based on selected line
            Nodes.Add("Tất cả nút");

            // Severities
            Severities.Add("Tất cả mức độ");
            Severities.Add("Nghiêm trọng");
            Severities.Add("Cao");
            Severities.Add("Trung bình");
            Severities.Add("Thấp");

            // Statuses
            Statuses.Add("Tất cả trạng thái");
            Statuses.Add("Chưa xử lý");
            Statuses.Add("Đã xác nhận");
            Statuses.Add("Đang xử lý");
            Statuses.Add("Đã giải quyết");
            Statuses.Add("Đã đóng");

            // Categories
            Categories.Add("Tất cả loại");
            Categories.Add("Radar");
            Categories.Add("Hồng ngoại");
            Categories.Add("Nhiệt độ");
            Categories.Add("Độ ẩm");
            Categories.Add("Ánh sáng");
            Categories.Add("Mực nước");
            Categories.Add("Gia tốc");
            Categories.Add("Xâm nhập");
            Categories.Add("Thiết bị");
            Categories.Add("Kết nối");

            // Periods
            Periods.Add("Hôm nay");
            Periods.Add("7 ngày qua");
            Periods.Add("30 ngày qua");
            Periods.Add("Tất cả");
        }

        private void ApplyFilters()
        {
            FilteredAlerts.Clear();

            var filtered = AllAlerts.AsEnumerable();

            // Filter by period
            var now = DateTimeOffset.Now;
            filtered = SelectedPeriod switch
            {
                // Cảnh báo chưa kết thúc từ hôm trước vẫn là việc của hôm nay.
                "Hôm nay" => filtered.Where(a => a.CreatedAt.Date == now.Date || a.IsOpen),
                "7 ngày qua" => filtered.Where(a => a.CreatedAt >= now.AddDays(-7)),
                "30 ngày qua" => filtered.Where(a => a.CreatedAt >= now.AddDays(-30)),
                _ => filtered
            };

            // Filter by line
            if (SelectedLine != "Tất cả tuyến")
                filtered = filtered.Where(a => a.LineName == SelectedLine);

            // Filter by node
            if (SelectedNode != "Tất cả nút")
                filtered = filtered.Where(a => a.NodeName == SelectedNode);

            // Filter by severity
            if (SelectedSeverity != "Tất cả mức độ")
            {
                filtered = SelectedSeverity switch
                {
                    "Nghiêm trọng" => filtered.Where(a => a.Severity == AlertSeverity.Critical),
                    "Cao" => filtered.Where(a => a.Severity == AlertSeverity.High),
                    "Trung bình" => filtered.Where(a => a.Severity == AlertSeverity.Medium),
                    "Thấp" => filtered.Where(a => a.Severity == AlertSeverity.Low),
                    _ => filtered
                };
            }

            // Filter by status
            if (SelectedStatus != "Tất cả trạng thái")
            {
                filtered = SelectedStatus switch
                {
                    "Chưa xử lý" => filtered.Where(a => a.State == AlertState.Unprocessed),
                    "Đã xác nhận" => filtered.Where(a => a.State == AlertState.Acknowledged),
                    "Đang xử lý" => filtered.Where(a => a.State == AlertState.InProgress),
                    "Đã giải quyết" => filtered.Where(a => a.State == AlertState.Resolved),
                    "Đã đóng" => filtered.Where(a => a.State == AlertState.Closed),
                    _ => filtered
                };
            }

            // Filter by category
            if (SelectedCategory != "Tất cả loại")
            {
                filtered = SelectedCategory switch
                {
                    "Radar"      => filtered.Where(a => a.Category == AlertCategory.Radar),
                    "Hồng ngoại" => filtered.Where(a => a.Category == AlertCategory.Infrared),
                    "Nhiệt độ"   => filtered.Where(a => a.Category == AlertCategory.Temperature),
                    "Độ ẩm"      => filtered.Where(a => a.Category == AlertCategory.Humidity),
                    "Ánh sáng"   => filtered.Where(a => a.Category == AlertCategory.Light),
                    "Mực nước"   => filtered.Where(a => a.Category == AlertCategory.WaterLevel),
                    "Gia tốc"    => filtered.Where(a => a.Category == AlertCategory.Accelerometer),
                    "Xâm nhập"   => filtered.Where(a => a.Category == AlertCategory.Intrusion),
                    "Thiết bị"   => filtered.Where(a => a.Category == AlertCategory.Equipment),
                    "Kết nối"    => filtered.Where(a => a.Category == AlertCategory.Connection),
                    _ => filtered
                };
            }

            // Search query
            if (!string.IsNullOrWhiteSpace(SearchQuery))
            {
                var query = SearchQuery.ToLower();
                filtered = filtered.Where(a =>
                    a.Title.ToLower().Contains(query) ||
                    a.Description.ToLower().Contains(query) ||
                    a.NodeName.ToLower().Contains(query) ||
                    a.LineName.ToLower().Contains(query));
            }

            // Order by still open first, then severity (critical first), then time (newest first)
            filtered = filtered
                .OrderByDescending(a => a.IsOpen)
                .ThenByDescending(a => a.Severity)
                .ThenByDescending(a => a.CreatedAt);

            foreach (var alert in filtered)
                FilteredAlerts.Add(alert);

            FilteredCount = FilteredAlerts.Count;
            TotalAlerts = AllAlerts.Count;
        }

        private void CalculateStatistics()
        {
            var now = DateTimeOffset.Now;

            // Count by state
            UnprocessedCount = AllAlerts.Count(a => a.State == AlertState.Unprocessed);
            AcknowledgedCount = AllAlerts.Count(a => a.State == AlertState.Acknowledged);
            InProgressCount = AllAlerts.Count(a => a.State == AlertState.InProgress);
            ResolvedCount = AllAlerts.Count(a => a.State == AlertState.Resolved);

            // Count by severity: only alerts that still need attention
            CriticalCount = AllAlerts.Count(a => a.IsOpen && a.Severity == AlertSeverity.Critical);
            HighCount = AllAlerts.Count(a => a.IsOpen && a.Severity == AlertSeverity.High);
            MediumCount = AllAlerts.Count(a => a.IsOpen && a.Severity == AlertSeverity.Medium);
            LowCount = AllAlerts.Count(a => a.IsOpen && a.Severity == AlertSeverity.Low);
            OnPropertyChanged(nameof(WarningCount));

            // Count by period
            TodayCount = AllAlerts.Count(a => a.CreatedAt.Date == now.Date);
            WeekCount = AllAlerts.Count(a => a.CreatedAt >= now.AddDays(-7));
            MonthCount = AllAlerts.Count(a => a.CreatedAt >= now.AddDays(-30));

            for (var i = 0; i < TrendDays; i++)
            {
                var date = now.AddDays(i - (TrendDays - 1)).Date;
                _trendValues[i] = AllAlerts.Count(a => a.CreatedAt.Date == date);
            }

            _criticalSlice[0] = CriticalCount;
            _highSlice[0] = HighCount;
            _mediumSlice[0] = MediumCount;
            _lowSlice[0] = LowCount;
        }

        private void InitializeCharts()
        {
            AlertTrendSeries = new ISeries[]
            {
                new LineSeries<double>
                {
                    Values = _trendValues,
                    Fill = new SolidColorPaint(SKColors.DodgerBlue.WithAlpha(40)),
                    Stroke = new SolidColorPaint(SKColors.DodgerBlue, 2),
                    GeometryFill = new SolidColorPaint(SKColors.DodgerBlue),
                    GeometryStroke = new SolidColorPaint(SKColors.White, 2),
                    GeometrySize = 8,
                    LineSmoothness = 0 // Đường cong trơn sẽ vọt xuống dưới 0 giữa hai ngày không có cảnh báo.
                }
            };

            AlertTrendXAxes = new Axis[]
            {
                new Axis
                {
                    IsVisible = false // Hide X axis for sparkline effect
                }
            };

            AlertTrendYAxes = new Axis[]
            {
                new Axis
                {
                    IsVisible = false, // Hide Y axis for sparkline effect
                    MinLimit = 0
                }
            };

            // Severity pie chart
            SeverityPieSeries = new ISeries[]
            {
                new PieSeries<int>
                {
                    Values = _criticalSlice,
                    Name = "Nghiêm trọng",
                    Fill = new SolidColorPaint(new SKColor(239, 68, 68)),
                    Pushout = 5
                },
                new PieSeries<int>
                {
                    Values = _highSlice,
                    Name = "Cao",
                    Fill = new SolidColorPaint(new SKColor(249, 115, 22))
                },
                new PieSeries<int>
                {
                    Values = _mediumSlice,
                    Name = "Trung bình",
                    Fill = new SolidColorPaint(new SKColor(234, 179, 8))
                },
                new PieSeries<int>
                {
                    Values = _lowSlice,
                    Name = "Thấp",
                    Fill = new SolidColorPaint(new SKColor(34, 197, 94))
                }
            };
        }

        #region Commands

        [RelayCommand]
        private void SelectAlert(AlertItemViewModel alert)
        {
            SelectedAlert = alert;
        }

        [RelayCommand]
        private Task AcknowledgeAlert(AlertItemViewModel alert) => alert.CanAcknowledge
            ? RunAlertActionAsync("Không xác nhận được cảnh báo", () => DataServiceLocator.Current.AcknowledgeAlertAsync(alert.Id))
            : Task.CompletedTask;

        [RelayCommand]
        private void StartProcessing(AlertItemViewModel alert)
        {
            if (alert.State == AlertState.Acknowledged || alert.State == AlertState.Unprocessed)
            {
                alert.State = AlertState.InProgress;
                alert.InitializeSelectedStatus();
                CalculateStatistics();
            }
        }

        [RelayCommand]
        private Task ResolveAlert(AlertItemViewModel alert) => alert.State is AlertState.Resolved or AlertState.Closed
            ? Task.CompletedTask
            : RunAlertActionAsync("Không kết thúc được cảnh báo", () => DataServiceLocator.Current.ResolveAlertAsync(alert.Id));

        [RelayCommand]
        private void CloseAlert(AlertItemViewModel alert)
        {
            if (alert.State == AlertState.Resolved)
            {
                alert.State = AlertState.Closed;
                alert.ClosedAt = DateTimeOffset.Now;
                alert.ClosedBy = "Current User";
                alert.InitializeSelectedStatus();
                CalculateStatistics();
            }
        }

        [RelayCommand]
        private void AddNote(string noteContent)
        {
            if (SelectedAlert != null && !string.IsNullOrWhiteSpace(noteContent))
            {
                SelectedAlert.Notes.Add(new AlertNote
                {
                    Content = noteContent,
                    Author = "Current User",
                    CreatedAt = DateTimeOffset.Now
                });
                OnPropertyChanged(nameof(SelectedAlert));
            }
        }

        [RelayCommand]
        private Task RefreshAlerts() =>
            RunAlertActionAsync("Không tải lại được cảnh báo", () => DataServiceLocator.Current.RefreshAlertsAsync());

        // Danh sách tự cập nhật qua AlertsUpdated khi nguồn dữ liệu nhận thao tác; ở đây chỉ lo phần lỗi.
        private async Task RunAlertActionAsync(string failureTitle, Func<Task> action)
        {
            try
            {
                HasError = false;
                await action();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AlertsViewModel] {failureTitle}: {ex}");
                ErrorTitle = failureTitle;
                ErrorMessage = AlertActionErrors.Describe(ex);
                HasError = true;
            }
        }

        [RelayCommand]
        private void CloseSidebar()
        {
            SelectedAlert = null;
        }

        [RelayCommand]
        private void ClearFilters()
        {
            SelectedLine = "Tất cả tuyến";
            SelectedNode = "Tất cả nút";
            SelectedSeverity = "Tất cả mức độ";
            SelectedStatus = "Tất cả trạng thái";
            SelectedCategory = "Tất cả loại";
            SelectedPeriod = "Hôm nay";
            SearchQuery = string.Empty;
        }

        #endregion
    }
}
