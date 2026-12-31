using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Station.Services;

namespace Station.Dialogs
{
    /// <summary>Báo cho người trực biết backend chưa nhận xác nhận cảnh báo.</summary>
    internal static class AlertActionErrorDialog
    {
        /// <summary>Không bao giờ ném: được gọi từ trình xử lý sự kiện async void.</summary>
        public static async Task ShowAsync(XamlRoot xamlRoot, Exception error)
        {
            Debug.WriteLine($"[Alerts] Acknowledge failed: {error}");
            try
            {
                await new ContentDialog
                {
                    Title = "Không xác nhận được cảnh báo",
                    Content = AlertActionErrors.Describe(error),
                    CloseButtonText = "Đóng",
                    XamlRoot = xamlRoot,
                    RequestedTheme = ThemeService.Instance.CurrentTheme
                }.ShowAsync();
            }
            catch (Exception ex)
            {
                // Cửa sổ đã đóng hoặc đang có hộp thoại khác: cảnh báo vẫn còn trong hàng đợi.
                Debug.WriteLine($"[Alerts] Error dialog failed: {ex.Message}");
            }
        }
    }
}
