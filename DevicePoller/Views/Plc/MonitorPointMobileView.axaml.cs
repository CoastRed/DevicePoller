using Avalonia.Controls;

namespace DevicePoller.Views.Plc;

/// <summary>移动端监控点位详情页：实时值、单次读取、线圈 / 寄存器快捷写入与自定义写值，复用点位行命令</summary>
public partial class MonitorPointMobileView : UserControl
{
    public MonitorPointMobileView()
    {
        InitializeComponent();
    }
}