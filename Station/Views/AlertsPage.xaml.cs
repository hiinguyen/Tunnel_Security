using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Station.Dialogs;
using Station.Models;
using Station.Services;
using Station.ViewModels;
using System;

namespace Station.Views
{
    public sealed partial class AlertsPage : Page, IDisposable
    {
        private bool _isDisposed;

		private bool _resolveDialogOpen;

		public AlertsViewModel ViewModel { get; }

        public AlertsPage()
        {
            this.InitializeComponent();
            ViewModel = new AlertsViewModel();
            ApplySegmentState(CurrentViewButton, true);
            ApplySegmentState(HistoryViewButton, false);
        }

        /// <summary>
        /// Called by <c>MainWindow</c> when the hosting window closes (WinUI raises no
        /// <c>Unloaded</c> for a closed Window): drops every subscription that would keep this
        /// page's dead visual tree receiving updates.
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            ViewModel.Dispose();
        }

        // ── Header buttons ──────────────────────────────────────────────

        private static void ApplySegmentState(Button button, bool isActive)
        {
            if (isActive)
            {
                button.Background = (Microsoft.UI.Xaml.Media.Brush)Station.Services.ThemeBrushes.Get("DkBlueBgBrush");
                button.Foreground = (Microsoft.UI.Xaml.Media.Brush)Station.Services.ThemeBrushes.Get("DkBlueLightBrush");
                button.BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Station.Services.ThemeBrushes.Get("DkBlueBorderBrush");
                button.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            }
            else
            {
                button.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                button.Foreground = (Microsoft.UI.Xaml.Media.Brush)Station.Services.ThemeBrushes.Get("DkTextSecondaryBrush");
                button.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                button.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
            }
        }

        // ── Severity / state markers (shape + text, never color alone) ──

        private static Microsoft.UI.Xaml.Media.Brush Res(string key)
            => (Microsoft.UI.Xaml.Media.Brush)Station.Services.ThemeBrushes.Get(key);

        public static string SeverityMarker(AlertSeverity severity) => severity switch
        {
            AlertSeverity.Critical => "■",
            AlertSeverity.High => "▲",
            AlertSeverity.Medium => "▲",
            _ => "●"
        };

        public static Microsoft.UI.Xaml.Media.Brush SeverityBrush(AlertSeverity severity) => Res(severity switch
        {
            AlertSeverity.Critical => "DkRedBrush",
            AlertSeverity.High => "DkOrangeBrush",
            AlertSeverity.Medium => "DkYellowBrush",
            _ => "DkTextSecondaryBrush"
        });

        public static Microsoft.UI.Xaml.Media.Brush SeverityBgBrush(AlertSeverity severity) => Res(severity switch
        {
            AlertSeverity.Critical => "DkRedBgBrush",
            AlertSeverity.High => "DkOrangeBgBrush",
            AlertSeverity.Medium => "DkYellowBgBrush",
            _ => "DkGrayBgBrush"
        });

        public static string StateMarker(AlertState state) => state switch
        {
            AlertState.Unprocessed => "▲",
            AlertState.Acknowledged => "○",
            AlertState.InProgress => "▲",
            AlertState.Resolved => "●",
            _ => "■"
        };

        public static Microsoft.UI.Xaml.Media.Brush StateBrush(AlertState state) => Res(state switch
        {
            AlertState.Unprocessed => "DkRedBrush",
            AlertState.Acknowledged => "DkBlueLightBrush",
            AlertState.InProgress => "DkYellowBrush",
            AlertState.Resolved => "DkGreenBrush",
            _ => "DkGrayBrush"
        });

        public static Microsoft.UI.Xaml.Media.Brush StateBgBrush(AlertState state) => Res(state switch
        {
            AlertState.Unprocessed => "DkRedBgBrush",
            AlertState.Acknowledged => "DkBlueBgBrush",
            AlertState.InProgress => "DkYellowBgBrush",
            AlertState.Resolved => "DkGreenBgBrush",
            _ => "DkGrayBgBrush"
        });

        /// <summary>Count brush: severity color only while count &gt; 0.</summary>
        public static Microsoft.UI.Xaml.Media.Brush CountBrush(int count, string activeKey)
            => Res(count > 0 ? activeKey : "DkTextMutedBrush");

        public static Microsoft.UI.Xaml.Media.Brush CriticalCountBrush(int count) => CountBrush(count, "DkRedBrush");
        public static Microsoft.UI.Xaml.Media.Brush WarningCountBrush(int count) => CountBrush(count, "DkYellowBrush");

        private void CurrentViewButton_Click(object sender, RoutedEventArgs e)
        {
            ApplySegmentState(CurrentViewButton, true);
            ApplySegmentState(HistoryViewButton, false);
            ViewModel.SelectedPeriod = "Hôm nay";
        }

        private void HistoryViewButton_Click(object sender, RoutedEventArgs e)
        {
            ApplySegmentState(HistoryViewButton, true);
            ApplySegmentState(CurrentViewButton, false);
            ViewModel.SelectedPeriod = "Tất cả";
        }

        private async void ExportCsvButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ContentDialog
            {
                Title = "Xuất CSV",
                Content = $"Xuất {ViewModel.FilteredCount} cảnh báo ra file CSV...\n(Tính năng đang phát triển)",
                CloseButtonText = "Đóng",
                XamlRoot = this.XamlRoot,
                RequestedTheme = Station.Services.ThemeService.Instance.CurrentTheme
            };
            await dialog.ShowAsync();
        }

        // ── Filter buttons ──────────────────────────────────────────────

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RefreshAlertsCommand.Execute(null);
        }

        private void ClearFiltersButton_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.ClearFiltersCommand.Execute(null);
        }

        // ── Table row action buttons ────────────────────────────────────

        private void AcknowledgeRowButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is AlertItemViewModel alert)
                ViewModel.AcknowledgeAlertCommand.Execute(alert);
        }

		private async void ResolveRowButton_Click(
	object sender,
	RoutedEventArgs e)
		{
			if (sender is not Button button ||
				button.Tag is not AlertItemViewModel alert ||
				!alert.CanResolve ||
				_resolveDialogOpen ||
				_isDisposed ||
				XamlRoot is null)
			{
				return;
			}

			_resolveDialogOpen = true;

			try
			{
				var choices = new[]
				{
			AlertConclusion.RealAlert,
			AlertConclusion.FalseAlarm,
			AlertConclusion.Test,
			AlertConclusion.Other
		};

				var conclusionBox = new ComboBox
				{
					Header = "Kết luận (*)",
					PlaceholderText = "Chọn kết luận cảnh báo",
					HorizontalAlignment = HorizontalAlignment.Stretch
				};

				conclusionBox.Items.Add("Cảnh báo thật");
				conclusionBox.Items.Add("Báo giả");
				conclusionBox.Items.Add("Thử nghiệm");
				conclusionBox.Items.Add("Khác");

				var noteBox = new TextBox
				{
					Header = "Ghi chú",
					PlaceholderText = "Nhập nội dung xử lý (không bắt buộc)",
					AcceptsReturn = true,
					TextWrapping = TextWrapping.Wrap,
					MaxLength = 1000,
					MinHeight = 100,
					MaxHeight = 180
				};

				var content = new StackPanel
				{
					Spacing = 16
				};

				content.Children.Add(new TextBlock
				{
					Text = alert.Title,
					FontSize = 16,
					FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
					TextWrapping = TextWrapping.Wrap
				});

				content.Children.Add(new TextBlock
				{
					Text = $"Vị trí: {alert.NodeName}\n" +
						   $"Tuyến: {alert.LineName}\n" +
						   $"Mức độ: {alert.SeverityText}",
					TextWrapping = TextWrapping.Wrap
				});

				content.Children.Add(conclusionBox);
				content.Children.Add(noteBox);

				content.Children.Add(new TextBlock
				{
					Text = "Vui lòng chọn kết luận trước khi kết thúc cảnh báo.",
					FontSize = 12,
					Opacity = 0.7,
					TextWrapping = TextWrapping.Wrap
				});

				var dialog = new ContentDialog
				{
					Title = "Kết thúc cảnh báo",
					Content = content,
					PrimaryButtonText = "Kết thúc",
					CloseButtonText = "Hủy",
					DefaultButton = ContentDialogButton.Close,
					IsPrimaryButtonEnabled = false,
					XamlRoot = this.XamlRoot,
					RequestedTheme =
						Station.Services.ThemeService.Instance.CurrentTheme
				};

				conclusionBox.SelectionChanged += (_, _) =>
				{
					dialog.IsPrimaryButtonEnabled =
						conclusionBox.SelectedIndex >= 0 &&
						conclusionBox.SelectedIndex < choices.Length;
				};

				var result = await dialog.ShowAsync();

				if (result == ContentDialogResult.Primary &&
					!_isDisposed &&
					conclusionBox.SelectedIndex >= 0 &&
					conclusionBox.SelectedIndex < choices.Length)
				{
					var conclusion =
						choices[conclusionBox.SelectedIndex];

					await ViewModel.ResolveAlertAsync(
						alert,
						conclusion,
						noteBox.Text);
				}
			}
			finally
			{
				_resolveDialogOpen = false;
			}
		}

		private async void DetailRowButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is AlertItemViewModel alertVm)
            {
                if (!string.IsNullOrEmpty(alertVm.CameraId))
                {
					// Has camera — open AlertVideoDialog
					var alert = new Alert
					{
						Id = alertVm.Id,
						Title = alertVm.Title,
						Description = alertVm.Description,
						Category = alertVm.Category,
						Severity = alertVm.Severity,
						State = alertVm.State,

						CameraId = alertVm.CameraId,
						NodeId = alertVm.NodeId,
						NodeName = alertVm.NodeName,
						LineId = alertVm.LineId,
						LineName = alertVm.LineName,

						CreatedAt = alertVm.CreatedAt,
						AcknowledgedAt = alertVm.AcknowledgedAt,
						AcknowledgedBy = alertVm.AcknowledgedBy,
						ResolvedAt = alertVm.ResolvedAt,
						ResolvedBy = alertVm.ResolvedBy,

						Conclusion = alertVm.Conclusion,
						ResolutionNote = alertVm.ResolutionNote,

						SensorValue = alertVm.SensorValue,
						SensorUnit = alertVm.SensorUnit,
						Threshold = alertVm.Threshold
					};
					var videoDialog = new AlertVideoDialog(alert) { XamlRoot = this.XamlRoot };
                    await videoDialog.ShowAsync();
                    if (videoDialog.WasAcknowledged)
                        ViewModel.AcknowledgeAlertCommand.Execute(alertVm);
                }
                else
                {
                    // Text-only detail
                    var dialog = new ContentDialog
                    {
                        Title = alertVm.Title,
                        Content = BuildDetailContent(alertVm),
                        CloseButtonText = "Đóng",
                        PrimaryButtonText = alertVm.CanAcknowledge ? "Xác nhận" : null,
                        XamlRoot = this.XamlRoot,
                        RequestedTheme = Station.Services.ThemeService.Instance.CurrentTheme
                    };
                    var result = await dialog.ShowAsync();
                    if (result == ContentDialogResult.Primary)
                        ViewModel.AcknowledgeAlertCommand.Execute(alertVm);
                }
            }
        }

        private static string BuildDetailContent(AlertItemViewModel a)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Mức độ:     {a.SeverityText}");
            sb.AppendLine($"Loại:       {a.CategoryText}");
            sb.AppendLine($"Tuyến:      {a.LineName}");
            sb.AppendLine($"Nút:        {a.NodeName}");
            sb.AppendLine($"Thời gian:  {a.CreatedAtFormatted}");
            sb.AppendLine($"Trạng thái: {a.StateText}");
			if (a.State is AlertState.Resolved or AlertState.Closed)
			{
				sb.AppendLine($"Kết luận: {a.ConclusionText}");

				sb.AppendLine(
					$"Ghi chú: {a.ResolutionNote ?? "Không có"}");

				sb.AppendLine(
					$"Người kết thúc: {a.ResolvedBy ?? "-"}");

				sb.AppendLine(
					$"Thời gian kết thúc: " +
					$"{a.ResolvedAt?.ToString("HH:mm:ss dd/MM/yyyy") ?? "-"}");
			}
			if (!string.IsNullOrEmpty(a.SensorId))
                sb.AppendLine($"Cảm biến:   {a.SensorName} = {a.SensorValue:F1} {a.SensorUnit} (ngưỡng: {a.Threshold:F1})");
            sb.AppendLine();
            sb.Append(a.Description);
            return sb.ToString();
        }
    }
}
