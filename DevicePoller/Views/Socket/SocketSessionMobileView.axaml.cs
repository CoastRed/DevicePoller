using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Views.Socket;

/// <summary>移动端网络调试收发页：日志列表自动滚动到底（可被暂停滚动开关打断）+ 文本 / 十六进制输入与发送</summary>
public partial class SocketSessionMobileView : UserControl
{
    private INotifyCollectionChanged? _observedLog;

    public SocketSessionMobileView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ObserveLog();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_observedLog is not null)
        {
            _observedLog.CollectionChanged -= OnLogChanged;
            _observedLog = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void ObserveLog()
    {
        if (_observedLog is not null)
        {
            _observedLog.CollectionChanged -= OnLogChanged;
        }

        _observedLog = (DataContext as SocketSessionViewModel)?.FilteredLogEntries;
        if (_observedLog is not null)
        {
            _observedLog.CollectionChanged += OnLogChanged;
        }
    }

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (DataContext is SocketSessionViewModel { PauseAutoScroll: true })
        {
            return;
        }

        if (LogList.ItemCount > 0)
        {
            Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(LogList.ItemCount - 1), DispatcherPriority.Background);
        }
    }
}