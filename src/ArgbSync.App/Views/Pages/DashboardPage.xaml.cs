using System.Windows.Controls;
using ArgbSync.App.ViewModels;

namespace ArgbSync.App.Views.Pages;

public partial class DashboardPage : Page
{
    public DashboardPage(DashboardViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
