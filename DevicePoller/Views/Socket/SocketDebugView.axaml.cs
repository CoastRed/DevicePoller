using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Views.Socket;

/// <summary>网络调试页：接收区日志自动滚动到底部</summary>
public partial class SocketDebugView : UserControl
{
    private SocketDebugViewModel? _viewModel;
    private SocketSessionViewModel? _hookedSession;
    private DispatcherTimer? _sidebarCloseTimer;

    public SocketDebugView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        ScriptSidebarToggle.IsCheckedChanged += (_, _) => UpdateSidebarState();
        ScriptDrawerMask.Tapped += (_, _) => ScriptSidebarToggle.IsChecked = false;
        UpdateSidebarState();
    }

    /// <summary>快捷指令删除气泡：取消时关闭气泡并复位删除开关</summary>
    private void OnQuickDeleteCancel(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        Avalonia.LogicalTree.ILogical? current = button;
        while (current is not null)
        {
            if (current is Popup popup)
            {
                popup.IsOpen = false;
                return;
            }

            current = current.GetLogicalParent();
        }
    }

    /// <summary>脚本抽屉打开/关闭：蒙版淡入淡出，面板从右侧滑入滑出</summary>
    private void UpdateSidebarState()
    {
        _sidebarCloseTimer?.Stop();
        if (ScriptSidebarToggle.IsChecked == true)
        {
            ScriptDrawerMask.IsVisible = true;
            ScriptDrawerPanel.IsVisible = true;
            ScriptDrawerMask.Classes.Add("maskOpen");
            ScriptDrawerPanel.Classes.Add("drawerOpen");
            return;
        }

        ScriptDrawerMask.Classes.Remove("maskOpen");
        ScriptDrawerPanel.Classes.Remove("drawerOpen");
        _sidebarCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(340) };
        _sidebarCloseTimer.Tick += (_, _) =>
        {
            if (ScriptSidebarToggle.IsChecked != true)
            {
                ScriptDrawerMask.IsVisible = false;
                ScriptDrawerPanel.IsVisible = false;
            }
            _sidebarCloseTimer?.Stop();
        };
        _sidebarCloseTimer.Start();
    }

    /// <summary>监听页面与选中会话变化，挂钩日志集合</summary>
    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        HookSession(null);

        if (DataContext is SocketDebugViewModel viewModel)
        {
            _viewModel = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            HookSession(viewModel.SelectedSession);
        }
    }

    /// <summary>页面从可视树移除时解除订阅</summary>
    private void OnDetachedFromVisualTree(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        HookSession(null);
    }

    /// <summary>选中会话切换时重新挂钩日志集合</summary>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SocketDebugViewModel.SelectedSession) && _viewModel is not null)
        {
            HookSession(_viewModel.SelectedSession);
        }
    }

    /// <summary>挂钩会话日志集合（解除旧挂钩）</summary>
    private void HookSession(SocketSessionViewModel? session)
    {
        if (_hookedSession is not null)
        {
            _hookedSession.LogEntries.CollectionChanged -= OnLogCollectionChanged;
        }

        _hookedSession = session;
        if (_hookedSession is not null)
        {
            _hookedSession.LogEntries.CollectionChanged += OnLogCollectionChanged;
        }
    }

    /// <summary>日志变化时自动滚动到底部</summary>
    private void OnLogCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_hookedSession is { LogEntries.Count: > 0, PauseAutoScroll: false })
        {
            LogList.ScrollIntoView(_hookedSession.LogEntries[^1]);
        }
    }

}
