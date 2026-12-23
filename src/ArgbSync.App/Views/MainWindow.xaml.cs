using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using ArgbSync.App.Services;
using ArgbSync.App.ViewModels;
using ArgbSync.App.Views.Pages;
using Wpf.Ui.Controls;

namespace ArgbSync.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly AppServices _services;
    private readonly UIElement _dashboard, _devices, _settings;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        var conflicts = new ConflictsViewModel(services.Vendors);
        _dashboard = new DashboardPage(new DashboardViewModel(services, conflicts));
        _devices = new DevicesPage(new DevicesViewModel(services));
        _settings = new SettingsPage(new SettingsViewModel(services, conflicts, this));
        DashboardTab.IsChecked = true;

        // The default size is taller than a small laptop's screen
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }

    private void OnPageChecked(object sender, RoutedEventArgs e)
    {
        PageScroller.Content = sender == DevicesTab ? _devices : sender == SettingsTab ? _settings : _dashboard;
        PageScroller.ScrollToTop();
    }

    /// <summary>Started with Windows: create the window (for theming) but stay in the tray.</summary>
    public void PrepareHidden() => new WindowInteropHelper(this).EnsureHandle();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.Current.IsQuitting && _services.Settings.Get(s => s.CloseToTray))
        {
            // Keep the lights running; the tray icon brings the window back
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
        if (!App.Current.IsQuitting) App.Current.Quit();
    }
}
