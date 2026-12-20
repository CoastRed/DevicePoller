using Avalonia.Controls;

namespace DevicePoller.Views.Plc;

/// <summary>移动端连接详情页（DataContext 与桌面 ConnectionView 相同）：连接 / 断开 + 读取 / 写入 / 轮询监视三个页签，字段分行排布、表格前四列优先显示</summary>
public partial class ConnectionMobileView : UserControl
{
    public ConnectionMobileView()
    {
        InitializeComponent();
    }
}
