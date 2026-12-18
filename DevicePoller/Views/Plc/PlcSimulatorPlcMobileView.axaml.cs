using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端虚拟 PLC 寄存器页：从站 × 地址 × 类型与当前值；顶部添加点位（锁定本 PLC），行"更多"删除点位 / 删除从站，运行中禁止增删</summary>
public partial class PlcSimulatorPlcMobileView : UserControl
{
    public PlcSimulatorPlcMobileView()
    {
        InitializeComponent();
    }

    private async void OnAddPointClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is VirtualPlcViewModel { IsRunning: false } plc)
        {
            await SimulatorPointFormView.PushAsync(this, plc);
        }
    }

    // 删除从站复用按编号删除的既有命令：先把行所在从站号写入输入再执行（删除该从站全部点位，确认文案已说明级联范围）
    private void OnMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor
            || MobilePage.FindItem<SimulatorRegisterRow>(anchor) is not { } row
            || DataContext is not VirtualPlcViewModel plc)
        {
            return;
        }

        plc.NewSlaveIdText = row.SlaveId.ToString(CultureInfo.InvariantCulture);
        var enabled = !plc.IsRunning;
        var items = new List<MobileMenuItem>
        {
            new(LangStrings.Get("Mobile_DeletePointTitle"), plc.RequestRemovePointCommand, row, IsEnabled: enabled, IsDangerous: true),
            new(LangStrings.Get("Sim_RemoveSlave"), plc.RemoveSlaveCommand, IsEnabled: enabled && plc.HasSlaves, IsDangerous: true),
        };
        if (!enabled)
        {
            items.Add(new MobileMenuItem(LangStrings.Get("Mobile_StopPlcBeforeEdit"), null, IsEnabled: false));
        }

        MobilePage.ShowCardMenu(anchor, items.ToArray());
    }
}