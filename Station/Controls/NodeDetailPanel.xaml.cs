using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Station.Services;
using Station.ViewModels;

namespace Station.Controls;

/// <summary>
/// Dashboard drawer showing the live sensors and camera of the node picked on the map.
/// The hosting page owns what the buttons do; the panel only raises events.
/// </summary>
public sealed partial class NodeDetailPanel : UserControl, IDisposable
{
    public NodeDetailPanel()
    {
        ViewModel = new NodeDetailViewModel(DataServiceLocator.Current);
        InitializeComponent();
    }

    public NodeDetailViewModel ViewModel { get; }

    public event EventHandler? CloseRequested;
    public event EventHandler<string>? PlaybackRequested;
    public event EventHandler<string>? ManageRequested;

    public static Visibility ShowWhenFalse(bool value) =>
        value ? Visibility.Collapsed : Visibility.Visible;

    public void ShowNode(MapNodeSelection selection) => ViewModel.Select(selection);

    public void ClearNode() => ViewModel.Clear();

    public void Dispose() => ViewModel.Dispose();

    private void Close_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void Playback_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CameraId is { Length: > 0 } cameraId)
        {
            PlaybackRequested?.Invoke(this, cameraId);
        }
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedNodeId is { Length: > 0 } nodeId)
        {
            ManageRequested?.Invoke(this, nodeId);
        }
    }
}
