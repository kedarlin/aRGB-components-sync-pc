using System.Windows.Controls;
using ArgbSync.App.ViewModels;

namespace ArgbSync.App.Views.Pages;

public partial class SettingsPage : UserControl
{
    public SettingsPage(SettingsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
