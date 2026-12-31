using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Station.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Station.Views
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class ConfigurationPage : Page
    {
        public ConfigurationViewModel ViewModel { get; }

        public ClipCaptureSettingsViewModel ClipViewModel { get; }

        public ConfigurationPage()
        {
            ViewModel = new ConfigurationViewModel(new Services.StationConfigService());
            ClipViewModel = new ClipCaptureSettingsViewModel(Services.DataServiceLocator.Current.ClipCapture);
            this.InitializeComponent();
            Loaded += async (_, _) => await ClipViewModel.ActivateAsync();
            Unloaded += (_, _) => ClipViewModel.Deactivate();
        }
    }
}
