using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Services;

/// <summary>Toast 实现：单视图平台（Android / iOS / 浏览器）挂载了底部 Snackbar 时优先使用，否则回落到 WindowNotificationManager 的右上角通知卡片</summary>
public sealed class ToastService : IToastService
{
    /// <summary>提示自动消失时长</summary>
    private static readonly TimeSpan Expiration = TimeSpan.FromSeconds(3);

    private WindowNotificationManager? _manager;
    private MobileSnackbar? _snackbar;

    /// <summary>最近一次安装到顶层控件的实例，供无依赖注入的视图辅助（全屏表单页）复用提示能力；未安装为 null</summary>
    public static ToastService? Current { get; private set; }

    /// <summary>宿主就绪后安装通知管理器（窗口右上角弹出）；传入 Snackbar 时改为屏幕居中短消息条</summary>
    /// <param name="host">宿主顶层控件</param>
    /// <param name="snackbar">单视图平台的居中提示宿主，为 null 时使用右上角通知卡片</param>
    public void Install(TopLevel host, MobileSnackbar? snackbar = null)
    {
        Current = this;
        _snackbar = snackbar;
        _manager = new WindowNotificationManager(host)
        {
            Position = NotificationPosition.TopRight,
            MaxItems = 4,
        };
    }

    /// <inheritdoc/>
    public void ShowError(string message)
    {
        if (_snackbar is not null)
        {
            _snackbar.Show(message, isError: true);
            return;
        }

        _manager?.Show(new Notification(string.Empty, message, NotificationType.Error, Expiration));
    }

    /// <inheritdoc/>
    public void ShowSuccess(string message)
    {
        if (_snackbar is not null)
        {
            _snackbar.Show(message, isError: false);
            return;
        }

        _manager?.Show(new Notification(string.Empty, message, NotificationType.Success, Expiration));
    }
}

/// <summary>无宿主场景的空实现（测试或窗口未挂载时静默）</summary>
public sealed class NullToastService : IToastService
{
    /// <summary>全局唯一实例</summary>
    public static readonly NullToastService Instance = new();

    private NullToastService()
    {
    }

    /// <inheritdoc/>
    public void ShowError(string message)
    {
    }

    /// <inheritdoc/>
    public void ShowSuccess(string message)
    {
    }
}