using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ArgbSync.App.ViewModels;

namespace ArgbSync.App.Views.Pages;

public partial class DashboardPage : UserControl
{
    public DashboardPage(DashboardViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }

    /// <summary>In a narrow window the effects take two rows and the sections stack.</summary>
    private void OnControlsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        var narrow = e.NewSize.Width < 700;
        EffectButtons.Columns = narrow ? 3 : 5;
        Grid.SetColumnSpan(ColorSection, narrow ? 3 : 1);
        Grid.SetRow(LevelsSection, narrow ? 1 : 0);
        Grid.SetColumn(LevelsSection, narrow ? 0 : 2);
        Grid.SetColumnSpan(LevelsSection, narrow ? 3 : 1);
        LevelsSection.Margin = new Thickness(0, narrow ? 24 : 0, 0, 0);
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
