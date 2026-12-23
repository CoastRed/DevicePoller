using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Views.Serial;

/// <summary>串口调试页：与网络调试一致的滑出式脚本抽屉、气泡确认、回复片段拖拽排序与日志自动滚底</summary>
public partial class SerialDebugView : UserControl
{
    #region 字段与构造

    private SerialDebugViewModel? _viewModel;
    private SerialSessionViewModel? _hookedSession;
    private DispatcherTimer? _sidebarCloseTimer;

    public SerialDebugView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        ScriptSidebarToggle.IsCheckedChanged += (_, _) => UpdateSidebarState();
        ScriptDrawerMask.Tapped += (_, _) => ScriptSidebarToggle.IsChecked = false;
        UpdateSidebarState();
    }

    #endregion

    #region 抽屉动画与会话日志滚底

    /// <summary>快捷指令删除气泡：取消时关闭气泡并复位删除开关</summary>
    private void OnQuickDeleteCancel(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        ILogical? current = button;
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

    /// <summary>脚本抽屉打开/关闭：蒙版淡入淡出，960px 面板从右侧滑入滑出</summary>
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

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        UnhookViewModel();
        _viewModel = DataContext as SerialDebugViewModel;
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        HookSession(_viewModel.SelectedSession);
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        UnhookViewModel();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SerialDebugViewModel.SelectedSession) && _viewModel is not null)
        {
            HookSession(_viewModel.SelectedSession);
        }
    }

    private void HookSession(SerialSessionViewModel? session)
    {
        if (_hookedSession is not null)
        {
            _hookedSession.FilteredLogEntries.CollectionChanged -= OnLogsCollectionChanged;
        }

        _hookedSession = session;
        if (_hookedSession is not null)
        {
            _hookedSession.FilteredLogEntries.CollectionChanged += OnLogsCollectionChanged;
        }
    }

    private void UnhookViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        HookSession(null);
    }

    private void OnLogsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _hookedSession is null || _hookedSession.PauseAutoScroll)
        {
            return;
        }

        var count = _hookedSession.FilteredLogEntries.Count;
        if (count == 0)
        {
            return;
        }

        var lastItem = _hookedSession.FilteredLogEntries[count - 1];
        Dispatcher.UIThread.Post(() => SerialLogList.ScrollIntoView(lastItem), DispatcherPriority.Background);
    }

    private void OnHistorySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || combo.SelectedItem is not string text)
        {
            return;
        }

        _hookedSession?.SelectHistoryCommand.Execute(text);
        combo.SelectedItem = null;
    }

    #endregion
}
