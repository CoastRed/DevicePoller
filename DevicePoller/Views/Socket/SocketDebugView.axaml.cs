using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Input;
using Avalonia.VisualTree;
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
    private ReplySegmentViewModel? _dragSegment;
    private Control? _dragContainer;
    private Size _ghostSize;
    private Point _dragStartPoint;
    private bool _isDragging;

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

    /// <summary>回复片段行按下：记录拖拽目标与抓取偏移并捕获指针（输入控件上按下不触发）</summary>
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

    /// <summary>拖拽移动：超过阈值后进入拖拽态，浮起卡片跟随指针并刷新插入指示线</summary>
    private void OnSegmentListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragSegment is null)
        {
            return;
        }

        // 指针捕获丢失时终止拖拽，避免未按键移动触发排序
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

    /// <summary>拖拽释放：按插入位置移动片段并清理拖拽视觉</summary>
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

    /// <summary>指针捕获丢失时取消拖拽</summary>
    private void OnSegmentListPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndSegmentDrag();

    /// <summary>进入拖拽态：实时渲染浮起卡片并淡化原行（不用位图快照，保证高 DPI 下清晰）</summary>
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

    /// <summary>更新浮起卡片位置与插入指示线（卡片保持抓取点不漂移）</summary>
    private void UpdateSegmentDrag(Point position)
    {
        if (ReplySegmentList.DataContext is not SocketScriptFormViewModel form)
        {
            return;
        }

        // 卡片以指针为中心悬浮在指针上方
        Canvas.SetLeft(SegmentDragGhost, position.X - _ghostSize.Width / 2);
        Canvas.SetTop(SegmentDragGhost, position.Y - _ghostSize.Height - 12);

        var (_, indicatorY) = CalculateDropPosition(position, form.ReplySegments);
        Canvas.SetLeft(SegmentDropIndicator, 0);
        Canvas.SetTop(SegmentDropIndicator, indicatorY);
        SegmentDropIndicator.Width = ReplySegmentList.Bounds.Width;
    }

    /// <summary>计算指针位置对应的插入序号与指示线纵坐标（按各行中线判断，跳过被拖拽行）</summary>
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

    /// <summary>结束拖拽并清理视觉状态</summary>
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

    /// <summary>判断事件源是否位于输入类控件内（这些控件上按下不启动拖拽）</summary>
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
}
