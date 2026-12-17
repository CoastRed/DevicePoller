using Avalonia.Controls;

namespace DevicePoller.Views.Plc;

/// <summary>移动端虚拟 PLC 寄存器只读页：从站 × 地址 × 类型与当前值，启动 / 停止复用 PLC 级命令</summary>
public partial class PlcSimulatorPlcMobileView : UserControl
{
    public PlcSimulatorPlcMobileView()
    {
        InitializeComponent();
    }
}