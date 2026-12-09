using System.ComponentModel;
using System.Windows.Interop;
using ArgbSync.App.Services;
using ArgbSync.App.ViewModels;
using ArgbSync.App.Views.Pages;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace ArgbSync.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly AppServices _services;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        var conflicts = new ConflictsViewModel(services.Vendors);
        var pages = new PageProvider(
            new DashboardPage(new DashboardViewModel(services, conflicts)),
            new DevicesPage(new DevicesViewModel(services)),
            new SettingsPage(new SettingsViewModel(services, conflicts, this)));
        Navigation.SetPageProviderService(pages);
        Loaded += (_, _) => Navigation.Navigate(typeof(DashboardPage));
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

    /// <summary>Hands NavigationView the page objects created above, one instance each.</summary>
    private sealed class PageProvider(params object[] pages) : INavigationViewPageProvider
    {
        public object? GetPage(Type pageType) => pages.FirstOrDefault(p => p.GetType() == pageType);
    }
}
