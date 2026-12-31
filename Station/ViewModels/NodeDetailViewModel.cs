using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Station.Models;
using Station.Services;

namespace Station.ViewModels;

/// <summary>A node the operator clicked on the security map (ids come from nodes.json).</summary>
public sealed record MapNodeSelection(
    string NodeId,
    string? NodeName,
    string? NodeCode,
    string? LineName,
    bool IsHub,
    string? Status);

/// <summary>One live sensor line inside the node detail panel.</summary>
public sealed partial class NodeSensorRow : ObservableObject
{
    public NodeSensorRow(SimulatedSensor sensor)
    {
        SensorId = sensor.SensorId;
        Tag = TagFor(sensor.Category);
        Name = sensor.SensorName;
        Unit = sensor.Unit;
        Apply(sensor.CurrentValue, sensor.CurrentLevel);
    }

    public string SensorId { get; }
    public string Tag { get; }
    public string Name { get; }
    public string Unit { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LevelGlyph), nameof(LevelText), nameof(LevelBrush))]
    private SensorAlertLevel _level;

    [ObservableProperty]
    private string _valueText = "-";

    // Shape + label reinforce the color so severity never relies on hue alone (PRODUCT.md).
    public string LevelGlyph => Level switch
    {
        SensorAlertLevel.Critical => "▲",
        SensorAlertLevel.Warning => "▲",
        SensorAlertLevel.Offline => "○",
        _ => "●",
    };

    public string LevelText => Level switch
    {
        SensorAlertLevel.Critical => "Khẩn cấp",
        SensorAlertLevel.Warning => "Cảnh báo",
        SensorAlertLevel.Offline => "Mất kết nối",
        _ => "Bình thường",
    };

    public SolidColorBrush LevelBrush => Level switch
    {
        SensorAlertLevel.Critical => ThemeBrush("SeverityCriticalBrush", 0xFF, 0x52, 0x52),
        SensorAlertLevel.Warning => ThemeBrush("SeverityMediumBrush", 0xFF, 0xD1, 0x66),
        SensorAlertLevel.Offline => ThemeBrush("MonitoringTextSecondaryBrush", 0x7B, 0x7E, 0x85),
        _ => ThemeBrush("SeverityLowBrush", 0x3F, 0xCF, 0x8E),
    };

    public void Apply(double value, SensorAlertLevel level)
    {
        ValueText = level == SensorAlertLevel.Offline ? "-" : value.ToString("0.#");
        Level = level;
    }

    private static string TagFor(AlertCategory category) => category switch
    {
        AlertCategory.Temperature => "TEMP",
        AlertCategory.Humidity => "HUM",
        AlertCategory.Radar => "RAD",
        AlertCategory.Infrared => "PIR",
        AlertCategory.Light => "LUX",
        AlertCategory.Accelerometer => "ACC",
        AlertCategory.WaterLevel => "LVL",
        _ => "SEN",
    };

    private static SolidColorBrush ThemeBrush(string key, byte r, byte g, byte b) =>
        ThemeBrushes.TryGet(key, out var resource) && resource is SolidColorBrush brush
            ? brush
            : new SolidColorBrush(Windows.UI.Color.FromArgb(255, r, g, b));
}

/// <summary>
/// Drives the right-hand "selected node" panel: finds the sensors and camera that belong to the
/// clicked map node and keeps their readings live from <see cref="IDataService.SensorTick"/>.
/// </summary>
public sealed partial class NodeDetailViewModel : ObservableObject, IDisposable
{
    private readonly IDataService _data;
    private readonly DispatcherQueue? _dispatcher = DispatcherQueue.GetForCurrentThread();
    private MapNodeSelection? _selection;

    public NodeDetailViewModel(IDataService data)
    {
        _data = data;
        _data.SensorTick += OnSensorTick;
        _data.DeviceStatusChanged += OnDevicesChanged;
        _data.TopologyLoaded += OnDevicesChanged;
    }

    public ObservableCollection<NodeSensorRow> Sensors { get; } = new();

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _subtitle = string.Empty;

    [ObservableProperty]
    private bool _isHub;

    [ObservableProperty]
    private bool _hasSensors;

    [ObservableProperty]
    private bool _hasCamera;

    [ObservableProperty]
    private string? _cameraId;

    [ObservableProperty]
    private string _cameraName = string.Empty;

    [ObservableProperty]
    private string? _streamUrl;

    [ObservableProperty]
    private bool _isCameraOnline;

    public string? SelectedNodeId => _selection?.NodeId;

    public void Select(MapNodeSelection selection)
    {
        _selection = selection;

        Title = selection.NodeName ?? selection.NodeId;
        Subtitle = string.Join(" • ", new[] { selection.NodeCode, selection.LineName }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        IsHub = selection.IsHub;

        Sensors.Clear();
        foreach (var sensor in _data.Sensors.Where(s => Belongs(s.NodeId, s.NodeName, selection)))
        {
            Sensors.Add(new NodeSensorRow(sensor));
        }
        HasSensors = Sensors.Count > 0;

        var camera = _data.Cameras.FirstOrDefault(c => Belongs(c.NodeId, c.NodeName, selection));
        HasCamera = camera != null;
        CameraId = camera?.CameraId;
        CameraName = camera == null ? string.Empty : $"{camera.CameraId} — {camera.Location}";
        StreamUrl = camera?.StreamUrl;
        IsCameraOnline = camera?.IsOnline ?? false;
    }

    public void Clear()
    {
        _selection = null;
        Sensors.Clear();
        HasSensors = false;
        HasCamera = false;
        CameraId = null;
        StreamUrl = null;
        IsCameraOnline = false;
    }

    // The backend node id can differ from the id in nodes.json, so match on id, code, or name.
    private static bool Belongs(string nodeId, string nodeName, MapNodeSelection s) =>
        Same(nodeId, s.NodeId) || Same(nodeId, s.NodeCode) ||
        (!string.IsNullOrEmpty(nodeName) && Same(nodeName, s.NodeName));

    private static bool Same(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void OnSensorTick(object? sender, SensorTickEventArgs e)
    {
        if (_selection == null)
        {
            return;
        }

        void Update()
        {
            var row = Sensors.FirstOrDefault(r => r.SensorId == e.Sensor.SensorId);
            row?.Apply(e.NewValue, e.Sensor.CurrentLevel);
        }

        if (_dispatcher == null)
        {
            Update();
        }
        else
        {
            _dispatcher.TryEnqueue(Update);
        }
    }

    // Raise trên UI thread (xem IDataService).
    private void OnDevicesChanged(object? sender, EventArgs e)
    {
        if (_selection != null) Select(_selection);
    }

    public void Dispose()
    {
        _data.SensorTick -= OnSensorTick;
        _data.DeviceStatusChanged -= OnDevicesChanged;
        _data.TopologyLoaded -= OnDevicesChanged;
    }
}
