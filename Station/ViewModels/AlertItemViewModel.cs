using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Station.Models;
using Windows.UI;

namespace Station.ViewModels
{
    #region AlertItemViewModel

    public partial class AlertItemViewModel : ObservableObject
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public AlertCategory Category { get; set; }
        public AlertSeverity Severity { get; set; }

        private AlertState _state;
        public AlertState State
        {
            get => _state;
            set
            {
                if (SetProperty(ref _state, value))
                {
                    OnPropertyChanged(nameof(StateText));
                    OnPropertyChanged(nameof(StateIcon));
                    OnPropertyChanged(nameof(StateColor));
                    OnPropertyChanged(nameof(StateBgColor));
                    OnPropertyChanged(nameof(StateDarkBgBrush));
                    OnPropertyChanged(nameof(StateDarkBorderBrush));
                    OnPropertyChanged(nameof(CanAcknowledge));
                    OnPropertyChanged(nameof(CanProcess));
                    OnPropertyChanged(nameof(CanResolve));
                    OnPropertyChanged(nameof(CanClose));
                    UpdateSelectedStatusFromState();
                }
            }
        }

        // Location
        public string LineId { get; set; } = string.Empty;
        public string LineName { get; set; } = string.Empty;
        public string NodeId { get; set; } = string.Empty;
        public string NodeName { get; set; } = string.Empty;

        // Sensor data
        public string? SensorId { get; set; }
        public string? SensorName { get; set; }
        public string? SensorType { get; set; }
        public double? SensorValue { get; set; }
        public string? SensorUnit { get; set; }
        public double? Threshold { get; set; }

        // Camera
        public string? CameraId { get; set; }
        public string? SnapshotPath { get; set; }
        public string? VideoClipPath { get; set; }

        // Timestamps
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? AcknowledgedAt { get; set; }
        public DateTimeOffset? ResolvedAt { get; set; }
        public DateTimeOffset? ClosedAt { get; set; }

		// Processing
		public string? AcknowledgedBy { get; set; }
		public string? ResolvedBy { get; set; }
		public string? ClosedBy { get; set; }

		public AlertConclusion? Conclusion { get; set; }
		public string? ResolutionNote { get; set; }

		public string? Note { get; set; }
		public List<AlertNote> Notes { get; set; } = new();

		public string ConclusionText => Conclusion switch
		{
			AlertConclusion.RealAlert => "Cảnh báo thật",
			AlertConclusion.FalseAlarm => "Báo giả",
			AlertConclusion.Test => "Thử nghiệm",
			AlertConclusion.Other => "Khác",
			_ => "Chưa có kết luận"
		};

		// Coordinates
		public double? Lng { get; set; }
        public double? Lat { get; set; }

        // Status selection
        private AlertStatusOption? _selectedStatus;
        public AlertStatusOption? SelectedStatus
        {
            get => _selectedStatus;
            set
            {
                if (value != null && _selectedStatus?.State != value.State)
                {
                    if (SetProperty(ref _selectedStatus, value))
                    {
                        _state = value.State;
                        OnPropertyChanged(nameof(State));
                        OnPropertyChanged(nameof(StateText));
                        OnPropertyChanged(nameof(StateIcon));
                        OnPropertyChanged(nameof(StateColor));
                        OnPropertyChanged(nameof(StateBgColor));
                    }
                }
            }
        }

        public ObservableCollection<AlertStatusOption> AvailableStatuses { get; } = new();

        public AlertItemViewModel()
        {
            InitializeAvailableStatuses();
        }

        public static AlertItemViewModel From(Alert alert)
        {
            var item = new AlertItemViewModel
            {
                Id = alert.Id,
                Title = alert.Title,
                Description = alert.Description,
                Category = alert.Category,
                Severity = alert.Severity,
                State = alert.State,
                LineId = alert.LineId,
                LineName = string.IsNullOrEmpty(alert.LineName) ? alert.NodeId : alert.LineName,
                NodeId = alert.NodeId,
                NodeName = string.IsNullOrEmpty(alert.NodeName) ? alert.NodeId : alert.NodeName,
                SensorId = alert.SensorId,
                SensorName = alert.SensorName,
                SensorType = alert.SensorType,
                SensorValue = alert.SensorValue,
                SensorUnit = alert.SensorUnit,
                Threshold = alert.Threshold,
                CameraId = alert.CameraId,
                CreatedAt = alert.CreatedAt,
                AcknowledgedAt = alert.AcknowledgedAt,
                AcknowledgedBy = alert.AcknowledgedBy,
				ResolvedAt = alert.ResolvedAt,
				ResolvedBy = alert.ResolvedBy,
				Conclusion = alert.Conclusion,
				ResolutionNote = alert.ResolutionNote,
				Lng = alert.Lng,
				Lat = alert.Lat
			};
            item.InitializeSelectedStatus();
            return item;
        }

        private void InitializeAvailableStatuses()
        {
            AvailableStatuses.Add(new AlertStatusOption { State = AlertState.Unprocessed, Text = "Chưa xử lý", Icon = "\uE711" });
            AvailableStatuses.Add(new AlertStatusOption { State = AlertState.Acknowledged, Text = "Đã xác nhận", Icon = "\uE73E" });
            AvailableStatuses.Add(new AlertStatusOption { State = AlertState.InProgress, Text = "Đang xử lý", Icon = "\uE768" });
            AvailableStatuses.Add(new AlertStatusOption { State = AlertState.Resolved, Text = "Đã giải quyết", Icon = "\uE930" });
            AvailableStatuses.Add(new AlertStatusOption { State = AlertState.Closed, Text = "Đã đóng", Icon = "\uE8BB" });
        }

        public void InitializeSelectedStatus()
        {
            _selectedStatus = AvailableStatuses.FirstOrDefault(s => s.State == _state);
            OnPropertyChanged(nameof(SelectedStatus));
        }

        private void UpdateSelectedStatusFromState()
        {
            if (AvailableStatuses.Any())
            {
                _selectedStatus = AvailableStatuses.FirstOrDefault(s => s.State == _state);
                OnPropertyChanged(nameof(SelectedStatus));
            }
        }

        #region Computed Properties

        public string TimeAgo
        {
            get
            {
                var diff = DateTimeOffset.Now - CreatedAt;
                if (diff.TotalMinutes < 1) return "Vừa xong";
                if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes} phút trước";
                if (diff.TotalHours < 24) return $"{(int)diff.TotalHours} giờ trước";
                if (diff.TotalDays < 7) return $"{(int)diff.TotalDays} ngày trước";
                return CreatedAt.ToString("dd/MM/yyyy HH:mm");
            }
        }

        public string LocationText => $"{LineName} • {NodeName}";

        public string SensorValueText => SensorValue.HasValue && Threshold.HasValue
            ? $"{SensorValue:F1} {SensorUnit} (ngưỡng: {Threshold:F1})"
            : "N/A";

        public bool HasCamera => !string.IsNullOrEmpty(CameraId);
        public bool HasSensor => !string.IsNullOrEmpty(SensorId);
        public bool HasNotes => Notes.Any();

        public bool IsOpen => State is not (AlertState.Resolved or AlertState.Closed);
        public bool CanAcknowledge => State == AlertState.Unprocessed;
        public bool CanProcess => State == AlertState.Acknowledged || State == AlertState.Unprocessed;
		public bool CanResolve => State == AlertState.Acknowledged;
		public bool CanClose => State == AlertState.Resolved;

        #endregion

        #region Colors & Icons

        public string CategoryIcon => Category switch
        {
            AlertCategory.Radar         => "\uE701",
            AlertCategory.Infrared      => "\uE7C1",
            AlertCategory.Temperature   => "\uE9CA", // Thermometer
            AlertCategory.Humidity      => "\uE81E", // Drop
            AlertCategory.Light         => "\uE706",
            AlertCategory.Accelerometer => "\uEDA4",
            AlertCategory.Intrusion     => "\uE785",  // Shield
            AlertCategory.Equipment     => "\uE950",  // Device
            AlertCategory.Connection    => "\uE839",  // Wifi
            AlertCategory.WaterLevel    => "\uE81E",  // Drop
            _ => "\uE7BA"
        };

        public string CategoryText => Category switch
        {
            AlertCategory.Radar         => "Radar",
            AlertCategory.Infrared      => "Hồng ngoại",
            AlertCategory.Temperature   => "Nhiệt độ",
            AlertCategory.Humidity      => "Độ ẩm",
            AlertCategory.Light         => "Ánh sáng",
            AlertCategory.Accelerometer => "Gia tốc",
            AlertCategory.Intrusion     => "Xâm nhập",
            AlertCategory.Equipment     => "Thiết bị",
            AlertCategory.Connection    => "Kết nối",
            AlertCategory.WaterLevel    => "Mực nước",
            _ => "Khác"
        };

        public string SeverityIcon => Severity switch
        {
            AlertSeverity.Critical => "\uEB90",
            AlertSeverity.High => "\uE783",
            AlertSeverity.Medium => "\uE7BA",
            AlertSeverity.Low => "\uE946",
            _ => "\uE7BA"
        };

        public string SeverityText => Severity switch
        {
            AlertSeverity.Critical => "Nghiêm trọng",
            AlertSeverity.High => "Cao",
            AlertSeverity.Medium => "Trung bình",
            AlertSeverity.Low => "Thấp",
            _ => "Không xác định"
        };

        public SolidColorBrush SeverityColor => Severity switch
        {
            AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(255, 220, 38, 38)),   // Red-600
            AlertSeverity.High => new SolidColorBrush(Color.FromArgb(255, 234, 88, 12)),      // Orange-600
            AlertSeverity.Medium => new SolidColorBrush(Color.FromArgb(255, 202, 138, 4)),    // Yellow-600
            AlertSeverity.Low => new SolidColorBrush(Color.FromArgb(255, 22, 163, 74)),       // Green-600
            _ => new SolidColorBrush(Color.FromArgb(255, 107, 114, 128))
        };

        public SolidColorBrush SeverityBgColor => Severity switch
        {
            AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(255, 254, 226, 226)), // Red-100
            AlertSeverity.High => new SolidColorBrush(Color.FromArgb(255, 255, 237, 213)),    // Orange-100
            AlertSeverity.Medium => new SolidColorBrush(Color.FromArgb(255, 254, 249, 195)), // Yellow-100
            AlertSeverity.Low => new SolidColorBrush(Color.FromArgb(255, 220, 252, 231)),    // Green-100
            _ => new SolidColorBrush(Color.FromArgb(255, 243, 244, 246))
        };

        public SolidColorBrush SeverityTextColor => Severity switch
        {
            AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(255, 153, 27, 27)),  // Red-800
            AlertSeverity.High => new SolidColorBrush(Color.FromArgb(255, 154, 52, 18)),     // Orange-800
            AlertSeverity.Medium => new SolidColorBrush(Color.FromArgb(255, 133, 77, 14)),   // Yellow-800
            AlertSeverity.Low => new SolidColorBrush(Color.FromArgb(255, 22, 101, 52)),      // Green-800
            _ => new SolidColorBrush(Color.FromArgb(255, 55, 65, 81))
        };

        public string StateIcon => State switch
        {
            AlertState.Unprocessed => "\uE711",
            AlertState.Acknowledged => "\uE73E",
            AlertState.InProgress => "\uE768",
            AlertState.Resolved => "\uE930",
            AlertState.Closed => "\uE8BB",
            _ => "\uE946"
        };

        public string StateText => State switch
        {
            AlertState.Unprocessed => "Chưa xử lý",
            AlertState.Acknowledged => "Đã xác nhận",
            AlertState.InProgress => "Đang xử lý",
            AlertState.Resolved => "Đã giải quyết",
            AlertState.Closed => "Đã đóng",
            _ => "Không xác định"
        };

        public SolidColorBrush StateColor => State switch
        {
            AlertState.Unprocessed => new SolidColorBrush(Color.FromArgb(255, 239, 68, 68)),   // Red
            AlertState.Acknowledged => new SolidColorBrush(Color.FromArgb(255, 59, 130, 246)), // Blue
            AlertState.InProgress => new SolidColorBrush(Color.FromArgb(255, 245, 158, 11)),  // Amber
            AlertState.Resolved => new SolidColorBrush(Color.FromArgb(255, 34, 197, 94)),     // Green
            AlertState.Closed => new SolidColorBrush(Color.FromArgb(255, 107, 114, 128)),     // Gray
            _ => new SolidColorBrush(Color.FromArgb(255, 107, 114, 128))
        };

        public SolidColorBrush StateBgColor => State switch
        {
            AlertState.Unprocessed => new SolidColorBrush(Color.FromArgb(255, 254, 226, 226)),
            AlertState.Acknowledged => new SolidColorBrush(Color.FromArgb(255, 219, 234, 254)),
            AlertState.InProgress => new SolidColorBrush(Color.FromArgb(255, 254, 243, 199)),
            AlertState.Resolved => new SolidColorBrush(Color.FromArgb(255, 220, 252, 231)),
            AlertState.Closed => new SolidColorBrush(Color.FromArgb(255, 243, 244, 246)),
            _ => new SolidColorBrush(Color.FromArgb(255, 243, 244, 246))
        };

        // ── Dark-mode tinted colors (matching alert.html) ───────────────────

        public SolidColorBrush SeverityDarkBgBrush => Severity switch
        {
            AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(26, 239, 68, 68)),
            AlertSeverity.High     => new SolidColorBrush(Color.FromArgb(26, 249, 115, 22)),
            AlertSeverity.Medium   => new SolidColorBrush(Color.FromArgb(26, 234, 179, 8)),
            AlertSeverity.Low      => new SolidColorBrush(Color.FromArgb(26, 59, 130, 246)),
            _                      => new SolidColorBrush(Color.FromArgb(26, 107, 114, 128))
        };

        public SolidColorBrush SeverityDarkBorderBrush => Severity switch
        {
            AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(51, 239, 68, 68)),
            AlertSeverity.High     => new SolidColorBrush(Color.FromArgb(51, 249, 115, 22)),
            AlertSeverity.Medium   => new SolidColorBrush(Color.FromArgb(51, 234, 179, 8)),
            AlertSeverity.Low      => new SolidColorBrush(Color.FromArgb(51, 59, 130, 246)),
            _                      => new SolidColorBrush(Color.FromArgb(51, 107, 114, 128))
        };

        public SolidColorBrush SeverityDarkTextBrush => Severity switch
        {
            AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(255, 239, 68, 68)),
            AlertSeverity.High     => new SolidColorBrush(Color.FromArgb(255, 249, 115, 22)),
            AlertSeverity.Medium   => new SolidColorBrush(Color.FromArgb(255, 234, 179, 8)),
            AlertSeverity.Low      => new SolidColorBrush(Color.FromArgb(255, 59, 130, 246)),
            _                      => new SolidColorBrush(Color.FromArgb(255, 107, 114, 128))
        };

        public SolidColorBrush StateDarkBgBrush => State switch
        {
            AlertState.Unprocessed  => new SolidColorBrush(Color.FromArgb(13, 239, 68, 68)),
            AlertState.Acknowledged => new SolidColorBrush(Color.FromArgb(13, 59, 130, 246)),
            AlertState.InProgress   => new SolidColorBrush(Color.FromArgb(13, 245, 158, 11)),
            AlertState.Resolved     => new SolidColorBrush(Color.FromArgb(13, 34, 197, 94)),
            AlertState.Closed       => new SolidColorBrush(Color.FromArgb(13, 107, 114, 128)),
            _                       => new SolidColorBrush(Color.FromArgb(13, 107, 114, 128))
        };

        public SolidColorBrush StateDarkBorderBrush => State switch
        {
            AlertState.Unprocessed  => new SolidColorBrush(Color.FromArgb(26, 239, 68, 68)),
            AlertState.Acknowledged => new SolidColorBrush(Color.FromArgb(26, 59, 130, 246)),
            AlertState.InProgress   => new SolidColorBrush(Color.FromArgb(26, 245, 158, 11)),
            AlertState.Resolved     => new SolidColorBrush(Color.FromArgb(26, 34, 197, 94)),
            AlertState.Closed       => new SolidColorBrush(Color.FromArgb(26, 107, 114, 128)),
            _                       => new SolidColorBrush(Color.FromArgb(26, 107, 114, 128))
        };

        public string CreatedAtFormatted => CreatedAt.ToString("dd/MM/yyyy - HH:mm");

        #endregion
    }

    #endregion

    #region Supporting Classes

    public class AlertStatusOption
    {
        public AlertState State { get; set; }
        public string Text { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
    }

    #endregion
}
