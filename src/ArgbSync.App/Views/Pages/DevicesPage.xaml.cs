using System.Windows.Controls;
using ArgbSync.App.ViewModels;

namespace ArgbSync.App.Views.Pages;

public partial class DevicesPage : UserControl
{
    public DevicesPage(DevicesViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        // Reload every time the page opens: devices may have been plugged in meanwhile
        Loaded += (_, _) => viewModel.RefreshCommand.Execute(null);
    }
}
