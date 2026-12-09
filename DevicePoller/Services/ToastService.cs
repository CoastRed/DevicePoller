using Avalonia.Controls;
using Avalonia.Controls.Notifications;

namespace DevicePoller.Services;

/// <summary>基于 WindowNotificationManager 的 Toast 实现（Semi 主题自带卡片样式）</summary>
public sealed class ToastService : IToastService
{
    /// <summary>提示自动消失时长</summary>
    private static readonly TimeSpan Expiration = TimeSpan.FromSeconds(3);

    private WindowNotificationManager? _manager;

    /// <summary>宿主就绪后安装通知管理器（窗口右上角弹出）</summary>
    /// <param name="host">宿主顶层控件</param>
    public void Install(TopLevel host)
    {
        _manager = new WindowNotificationManager(host)
        {
            Position = NotificationPosition.TopRight,
            MaxItems = 4,
        };
    }

    /// <inheritdoc/>
    public void ShowError(string message)
    {
        _manager?.Show(new Notification(string.Empty, message, NotificationType.Error, Expiration));
    }

    /// <inheritdoc/>
    public void ShowSuccess(string message)
    {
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