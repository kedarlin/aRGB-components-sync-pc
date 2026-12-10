using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ArgbSync.App.ViewModels;

namespace ArgbSync.App.Views.Pages;

public partial class DashboardPage : Page
{
    public DashboardPage(DashboardViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnSelectVideoArea(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DashboardViewModel viewModel || Window.GetWindow(this) is not { } dashboard) return;

        var previousState = dashboard.WindowState;
        dashboard.WindowState = WindowState.Minimized;
        var selection = new AmbienceRegionWindow();
        if (selection.ShowDialog() == true && selection.Region is { } region)
        {
            viewModel.SetVideoArea(region);
            return;
        }

        dashboard.WindowState = previousState;
        dashboard.Activate();
    }

    private void OnUseActiveWindow(object sender, RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel viewModel) viewModel.SetVideoArea(null);
    }

    /// <summary>The hex box applies on Enter, not on every keystroke, so a half-typed color isn't rejected.</summary>
    private void OnHexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box) return;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        box.SelectAll();
        e.Handled = true;
    }
}
