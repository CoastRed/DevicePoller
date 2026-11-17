
using Avalonia;
using Avalonia.Controls;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    // 配置入口不在功能导航列表内，列表改为单向接收当前页，避免选中项被列表回写重置
    private void OnNavListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is NavItemViewModel item && DataContext is MainViewModel viewModel)
        {
            viewModel.SelectedNavItem = item;
        }
    }
}