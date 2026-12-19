using Avalonia.Controls;
using Avalonia.Threading;

namespace DevicePoller.Views.Mobile;

/// <summary>移动端底部 Snackbar：显示 2.6 秒后自动隐藏，新消息到达时重新计时</summary>
public partial class MobileSnackbar : UserControl
{
    #region 字段与构造

    private static readonly TimeSpan DisplayDuration = TimeSpan.FromSeconds(2.6);

    private DispatcherTimer? _timer;

    public MobileSnackbar()
    {
        InitializeComponent();
    }

    #endregion

    #region 显示

    /// <summary>显示一条提示；非 UI 线程调用时投递到 UI 线程</summary>
    public void Show(string message, bool isError)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Show(message, isError));
            return;
        }

        Message.Text = message;
        Surface.Classes.Set("error", isError);
        IsVisible = true;
        _timer?.Stop();
        _timer = new DispatcherTimer { Interval = DisplayDuration };
        _timer.Tick += (_, _) =>
        {
            _timer?.Stop();
            IsVisible = false;
        };
        _timer.Start();
    }

    #endregion
}