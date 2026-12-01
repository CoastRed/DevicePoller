using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using RentADeveloper.ResXLocalization;

namespace DevicePoller.Views;

public partial class ConnectionView : UserControl
{
    public ConnectionView()
    {
        InitializeComponent();
    }

    // 语言热切换 PoC 专用入口，全量迁移完成后删除
    private void SwitchToChineseClick(object? sender, RoutedEventArgs e)
        => Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;

    // 语言热切换 PoC 专用入口，全量迁移完成后删除
    private void SwitchToEnglishClick(object? sender, RoutedEventArgs e)
        => Localizer.Current.CurrentCulture = CultureInfo.GetCultureInfo("en");
}
