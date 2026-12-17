using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Socket;

/// <summary>移动端网络调试页：会话列表（启动 / 停止 / 卡片"更多"删除）→ 聊天式收发页；脚本功能移动端暂不提供</summary>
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

    // 命令以强类型从视图 DataContext 取，避免 MenuItem 的跨层反射式绑定；运行中的会话不可删除，菜单给出原因
    private void OnMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor
            || MobilePage.FindItem<SocketSessionViewModel>(anchor) is not { } session
            || DataContext is not SocketDebugViewModel viewModel)
        {
            return;
        }

        var deleteItem = new MobileMenuItem(
            LangStrings.Get("Socket_RemoveSession"),
            viewModel.RemoveSessionCommand,
            session,
            IsEnabled: !session.IsRunning,
            IsDangerous: true);
        if (session.IsRunning)
        {
            MobilePage.ShowCardMenu(anchor, deleteItem, new MobileMenuItem(LangStrings.Get("Mobile_StopBeforeDelete"), null, IsEnabled: false));
            return;
        }

        MobilePage.ShowCardMenu(anchor, deleteItem);
    }
}
