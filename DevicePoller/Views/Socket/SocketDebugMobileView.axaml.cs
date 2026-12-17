using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Socket;

/// <summary>移动端网络调试页：会话列表（启动 / 停止）→ 聊天式收发页；脚本功能移动端暂不提供</summary>
public partial class SocketDebugMobileView : UserControl
{
    public SocketDebugMobileView()
    {
        InitializeComponent();
    }

    private async void OnSessionTapped(object? sender, TappedEventArgs e)
    {
        if (MobilePage.FindListItem<SocketSessionViewModel>(e.Source) is not { } session)
        {
            return;
        }

        await MobilePage.PushAsync(this, session, session.Name);
    }
}