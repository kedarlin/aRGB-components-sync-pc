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

    /// <summary>The hex box applies on Enter, not on every keystroke, so a half-typed color isn't rejected.</summary>
    private void OnHexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box) return;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        box.SelectAll();
        e.Handled = true;
    }
}
