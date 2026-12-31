using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Station.Services;
using Windows.ApplicationModel.DataTransfer;

namespace Station.Dialogs
{
    /// <summary>
    /// Đăng ký 1 Raspberry Pi có camera (code-pi/pi_cam) thành node + camera của hệ thống,
    /// rồi hiện lệnh khởi chạy để dán vào Pi. Camera xuất hiện ở trang Xem video qua
    /// IDataService.TopologyLoaded.
    /// </summary>
    public sealed partial class AddPiCameraDialog : ContentDialog
    {
        private const string NodeIdPrefix = "PI-";
        private const int MaxPiDevices = 99;

        private readonly IDataService _dataService;
        private readonly string _nodeId;
        private readonly string _cameraId;
        private bool _isBusy;

        public AddPiCameraDialog(IDataService dataService)
        {
            InitializeComponent();
            RequestedTheme = ThemeService.Instance.CurrentTheme;
            _dataService = dataService;

            _nodeId = NextFreeNodeId(dataService);
            _cameraId = CameraIdFor(_nodeId);
            NodeIdText.Text = _nodeId;
            CameraIdText.Text = _cameraId;
            UpdatePrimaryButton();

            // Đóng giữa chừng (Esc / nút Hủy) sẽ mất lệnh cho Pi dù thiết bị vẫn được tạo.
            Closing += (_, args) => { if (_isBusy) args.Cancel = true; };
        }

        private static string CameraIdFor(string nodeId) => $"CAM-{nodeId}";

        private static string NextFreeNodeId(IDataService data)
        {
            for (var n = 1; n <= MaxPiDevices; n++)
            {
                var nodeId = $"{NodeIdPrefix}{n:D2}";
                var cameraId = CameraIdFor(nodeId);
                var taken = data.Nodes.Any(x => string.Equals(x.NodeId, nodeId, StringComparison.OrdinalIgnoreCase))
                         || data.Cameras.Any(x => string.Equals(x.CameraId, cameraId, StringComparison.OrdinalIgnoreCase));
                if (!taken) return nodeId;
            }
            throw new InvalidOperationException($"Đã dùng hết {MaxPiDevices} mã thiết bị Pi.");
        }

        private string DeviceName => DeviceNameTextBox.Text.Trim();
        private string IpText => IpAddressTextBox.Text.Trim();

        /// <summary>Chỉ nhận IPv4 dạng a.b.c.d (IPAddress.TryParse còn nhận cả "1" hay "1.2").</summary>
        private static bool IsIPv4(string text) =>
            text.Count(c => c == '.') == 3
            && IPAddress.TryParse(text, out var address)
            && address.AddressFamily == AddressFamily.InterNetwork;

        private void Input_TextChanged(object sender, TextChangedEventArgs e)
        {
            ErrorBar.IsOpen = false;
            UpdatePrimaryButton();
        }

        private void UpdatePrimaryButton() =>
            IsPrimaryButtonEnabled = !_isBusy && DeviceName.Length > 0 && IsIPv4(IpText);

        private async void PrimaryButton_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            // Giữ dialog mở: thành công thì chuyển sang bước hiện lệnh cho Pi.
            args.Cancel = true;
            if (_isBusy) return;

            var deferral = args.GetDeferral();
            SetBusy(true);
            try
            {
                var result = await _dataService.RegisterPiCameraAsync(
                    new PiCameraRegistration(DeviceName, IpText, _nodeId, _cameraId));
                ShowDone(result);
            }
            catch (Exception ex)
            {
                ErrorBar.Message = ex.Message;
                ErrorBar.IsOpen = true;
                CrashLog.Write("AddPiCameraDialog.Register", ex);
            }
            finally
            {
                SetBusy(false);
                deferral.Complete();
            }
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            BusyPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            DeviceNameTextBox.IsEnabled = !busy;
            IpAddressTextBox.IsEnabled = !busy;
            UpdatePrimaryButton();
        }

        private void ShowDone(PiCameraRegistrationResult result)
        {
            DoneBar.Message = $"{DeviceName} ({IpText}) - camera {result.Camera.CameraId}";
            PiCommandTextBox.Text = result.PiCommand;
            HostWarningBar.IsOpen = result.PiCommand.Contains(PiCameraSetup.UnknownHostPlaceholder, StringComparison.Ordinal);
            FormPanel.Visibility = Visibility.Collapsed;
            DonePanel.Visibility = Visibility.Visible;
            PrimaryButtonText = string.Empty; // ẩn nút chính
            CloseButtonText = "Xong";
        }

        private void CopyCommand_Click(object sender, RoutedEventArgs e)
        {
            var package = new DataPackage();
            package.SetText(PiCommandTextBox.Text);
            Clipboard.SetContent(package);
            CopyLabel.Text = "Đã chép";
        }
    }
}
