using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    private ReplySegmentViewModel? _dragSegment;
    private Control? _dragContainer;
    private Size _ghostSize;
    private Point _dragStartPoint;
    private bool _isDragging;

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

    #region 回复片段拖拽排序（与网络调试保持完全一致）

    private void OnSegmentPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control row || row.DataContext is not ReplySegmentViewModel segment)
        {
            return;
        }

        if (e.Source is Control source && IsInteractiveSource(source, row))
        {
            return;
        }

        _dragSegment = segment;
        _dragStartPoint = e.GetPosition(null);
        _dragContainer = ReplySegmentList.ContainerFromItem(segment);
        e.Pointer.Capture(ReplySegmentList);
    }

    private void OnSegmentListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragSegment is null)
        {
            return;
        }

        if (!e.GetCurrentPoint(ReplySegmentList).Properties.IsLeftButtonPressed)
        {
            EndSegmentDrag();
            return;
        }

        if (!_isDragging)
        {
            var delta = e.GetPosition(null) - _dragStartPoint;
            if (Math.Abs(delta.X) < 6 && Math.Abs(delta.Y) < 6)
            {
                return;
            }

            BeginSegmentDrag();
        }

        UpdateSegmentDrag(e.GetPosition(ReplySegmentList));
    }

    private void OnSegmentListPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragSegment is null)
        {
            return;
        }

        if (_isDragging && ReplySegmentList.DataContext is SocketScriptFormViewModel form)
        {
            var (targetIndex, _) = CalculateDropPosition(e.GetPosition(ReplySegmentList), form.ReplySegments);
            var currentIndex = form.ReplySegments.IndexOf(_dragSegment);
            if (currentIndex >= 0 && targetIndex != currentIndex)
            {
                form.ReplySegments.Move(currentIndex, targetIndex);
            }
        }

        EndSegmentDrag();
        e.Pointer.Capture(null);
    }

    private void OnSegmentListPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndSegmentDrag();

    private void BeginSegmentDrag()
    {
        if (_dragContainer is null || _dragSegment is null)
        {
            return;
        }

        SegmentDragGhostText.Text = _dragSegment.IsReference
            ? LangStrings.Get("Script_SegmentReference") + " · " + LangStrings.Format("Script_GroupFormat", _dragSegment.GroupIndexText)
            : LangStrings.Get("Script_SegmentLiteral") + " · " + _dragSegment.LiteralText;

        _dragContainer.Opacity = 0.35;
        _isDragging = true;
        SegmentDragGhost.Opacity = 0;
        SegmentDragGhost.IsVisible = true;
        SegmentDragGhost.UpdateLayout();
        _ghostSize = SegmentDragGhost.DesiredSize;
        SegmentDragGhost.Opacity = 1;
        SegmentDropIndicator.IsVisible = true;
    }

    private void UpdateSegmentDrag(Point position)
    {
        if (ReplySegmentList.DataContext is not SocketScriptFormViewModel form)
        {
            return;
        }

        Canvas.SetLeft(SegmentDragGhost, position.X - _ghostSize.Width / 2);
        Canvas.SetTop(SegmentDragGhost, position.Y - _ghostSize.Height - 12);

        var (_, indicatorY) = CalculateDropPosition(position, form.ReplySegments);
        Canvas.SetLeft(SegmentDropIndicator, 0);
        Canvas.SetTop(SegmentDropIndicator, indicatorY);
        SegmentDropIndicator.Width = ReplySegmentList.Bounds.Width;
    }

    private (int Index, double IndicatorY) CalculateDropPosition(Point position, ObservableCollection<ReplySegmentViewModel> segments)
    {
        var rows = new List<(double Top, double Bottom)>();
        foreach (var segment in segments)
        {
            if (ReferenceEquals(segment, _dragSegment))
            {
                continue;
            }

            if (ReplySegmentList.ContainerFromItem(segment) is { } container
                && container.TranslatePoint(new Point(0, 0), ReplySegmentList) is { } topLeft)
            {
                rows.Add((topLeft.Y, topLeft.Y + container.Bounds.Height));
            }
        }

        if (rows.Count == 0)
        {
            return (0, 0);
        }

        var index = 0;
        while (index < rows.Count && position.Y > (rows[index].Top + rows[index].Bottom) / 2)
        {
            index++;
        }

        var indicatorY = index < rows.Count ? rows[index].Top - 3 : rows[^1].Bottom + 1;
        return (index, indicatorY);
    }

    private void EndSegmentDrag()
    {
        if (_dragContainer is not null)
        {
            _dragContainer.Opacity = 1;
        }

        _dragContainer = null;
        _dragSegment = null;
        _isDragging = false;
        SegmentDragGhost.IsVisible = false;
        SegmentDropIndicator.IsVisible = false;
    }

    private static bool IsInteractiveSource(Control source, Control row)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, row))
        {
            if (current is TextBox or ComboBox or Button or ToggleSwitch)
            {
                return true;
            }

            current = current.GetVisualParent() as Control;
        }

        return false;
    }

    #endregion
}