using Avalonia.Controls;

namespace DevicePoller.Views.Socket;

/// <summary>移动端发送选项对话框内容（DataContext 为会话 ViewModel）：十六进制模式 / 文本编码 / 发送后清除输入 / 校验 / 结束符 / 自定义尾串，改动即时生效</summary>
public partial class SocketSendOptionsView : UserControl
{
    public SocketSendOptionsView()
    {
        InitializeComponent();
    }
}
