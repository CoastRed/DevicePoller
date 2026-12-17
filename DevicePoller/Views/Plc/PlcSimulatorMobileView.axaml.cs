using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端模拟器页：虚拟 PLC 列表（启动 / 停止）→ 寄存器只读页；新建 / 编辑 / 脚本移动端暂不提供</summary>
public partial class PlcSimulatorMobileView : UserControl
{
    public PlcSimulatorMobileView()
    {
        InitializeComponent();
    }

    private async void OnPlcTapped(object? sender, TappedEventArgs e)
    {
        if (MobilePage.FindListItem<VirtualPlcViewModel>(e.Source) is not { } plc)
        {
            return;
        }

        await MobilePage.PushAsync(this, plc, plc.Name);
    }
}