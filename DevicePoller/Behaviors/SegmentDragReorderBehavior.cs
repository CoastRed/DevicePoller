using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Behaviors;

/// <summary>
/// 回复片段列表拖拽排序：按住行拖动超过阈值后显示浮起卡片与插入指示线，释放时按插入位置移动集合项
/// 挂在 ItemsControl 上，经附加属性传入浮起卡片（含摘要文本）与插入指示线；输入类控件上按下不启动拖拽
/// </summary>
public static class SegmentDragReorderBehavior
{
    #region 附加属性

    /// <summary>是否启用拖拽排序</summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, bool>("IsEnabled", typeof(SegmentDragReorderBehavior));

    /// <summary>浮起卡片（跟随指针显示被拖拽片段的摘要）</summary>
    public static readonly AttachedProperty<Control?> DragGhostProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, Control?>("DragGhost", typeof(SegmentDragReorderBehavior));

    /// <summary>浮起卡片内的摘要文本</summary>
    public static readonly AttachedProperty<TextBlock?> DragGhostTextProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, TextBlock?>("DragGhostText", typeof(SegmentDragReorderBehavior));

    /// <summary>插入位置指示线</summary>
    public static readonly AttachedProperty<Control?> DropIndicatorProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, Control?>("DropIndicator", typeof(SegmentDragReorderBehavior));

    private static readonly AttachedProperty<DragController?> ControllerProperty =
        AvaloniaProperty.RegisterAttached<ItemsControl, DragController?>("Controller", typeof(SegmentDragReorderBehavior));

    public static bool GetIsEnabled(ItemsControl list) => list.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(ItemsControl list, bool value) => list.SetValue(IsEnabledProperty, value);

    public static Control? GetDragGhost(ItemsControl list) => list.GetValue(DragGhostProperty);

    public static void SetDragGhost(ItemsControl list, Control? value) => list.SetValue(DragGhostProperty, value);

    public static TextBlock? GetDragGhostText(ItemsControl list) => list.GetValue(DragGhostTextProperty);

    public static void SetDragGhostText(ItemsControl list, TextBlock? value) => list.SetValue(DragGhostTextProperty, value);

    public static Control? GetDropIndicator(ItemsControl list) => list.GetValue(DropIndicatorProperty);

    public static void SetDropIndicator(ItemsControl list, Control? value) => list.SetValue(DropIndicatorProperty, value);

    static SegmentDragReorderBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<ItemsControl, bool>(OnIsEnabledChanged);
    }

    #endregion

    #region 启用与停用

    private static void OnIsEnabledChanged(ItemsControl list, AvaloniaPropertyChangedEventArgs<bool> _)
    {
        list.GetValue(ControllerProperty)?.Detach();
        if (!GetIsEnabled(list))
        {
            list.SetValue(ControllerProperty, null);
            return;
        }

        var controller = new DragController(list);
        list.SetValue(ControllerProperty, controller);
        controller.Attach();
    }

    #endregion

    #region 拖拽控制器

    private sealed class DragController(ItemsControl list)
    {
        private ReplySegmentViewModel? _dragSegment;
        private Control? _dragContainer;
        private Size _ghostSize;
        private Point _dragStartPoint;
        private bool _isDragging;

        public void Attach()
        {
            list.PointerPressed += OnPointerPressed;
            list.PointerMoved += OnPointerMoved;
            list.PointerReleased += OnPointerReleased;
            list.PointerCaptureLost += OnPointerCaptureLost;
        }

        public void Detach()
        {
            list.PointerPressed -= OnPointerPressed;
            list.PointerMoved -= OnPointerMoved;
            list.PointerReleased -= OnPointerReleased;
            list.PointerCaptureLost -= OnPointerCaptureLost;
            EndDrag();
        }

        // 事件源向上找到携带片段数据的元素；输入类控件内按下不启动拖拽
        private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is not Control source || FindSegment(source) is not { } segment)
            {
                return;
            }

            if (list.ContainerFromItem(segment) is not { } row || IsInteractiveSource(source, row))
            {
                return;
            }

            _dragSegment = segment;
            _dragStartPoint = e.GetPosition(null);
            _dragContainer = row;
            e.Pointer.Capture(list);
        }

        // 超过阈值后进入拖拽态，浮起卡片跟随指针并刷新插入指示线
        private void OnPointerMoved(object? sender, PointerEventArgs e)
        {
            if (_dragSegment is null)
            {
                return;
            }

            // 指针捕获丢失时终止拖拽，避免未按键移动触发排序
            if (!e.GetCurrentPoint(list).Properties.IsLeftButtonPressed)
            {
                EndDrag();
                return;
            }

            if (!_isDragging)
            {
                var delta = e.GetPosition(null) - _dragStartPoint;
                if (Math.Abs(delta.X) < 6 && Math.Abs(delta.Y) < 6)
                {
                    return;
                }

                BeginDrag();
            }

            UpdateDrag(e.GetPosition(list));
        }

        // 释放：按插入位置移动片段并清理拖拽视觉
        private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (_dragSegment is null)
            {
                return;
            }

            if (_isDragging && Segments is { } segments)
            {
                var (targetIndex, _) = CalculateDropPosition(e.GetPosition(list), segments);
                var currentIndex = segments.IndexOf(_dragSegment);
                if (currentIndex >= 0 && targetIndex != currentIndex)
                {
                    segments.Move(currentIndex, targetIndex);
                }
            }

            EndDrag();
            e.Pointer.Capture(null);
        }

        private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndDrag();

        private ObservableCollection<ReplySegmentViewModel>? Segments => list.ItemsSource as ObservableCollection<ReplySegmentViewModel>;

        // 进入拖拽态：实时渲染浮起卡片并淡化原行（不用位图快照，保证高 DPI 下清晰）
        private void BeginDrag()
        {
            if (_dragContainer is null || _dragSegment is null || list.GetValue(DragGhostProperty) is not { } ghost)
            {
                return;
            }

            if (list.GetValue(DragGhostTextProperty) is { } ghostText)
            {
                ghostText.Text = _dragSegment.IsReference
                    ? LangStrings.Get("Script_SegmentReference") + " · " + LangStrings.Format("Script_GroupFormat", _dragSegment.GroupIndexText)
                    : LangStrings.Get("Script_SegmentLiteral") + " · " + _dragSegment.LiteralText;
            }

            _dragContainer.Opacity = 0.35;
            _isDragging = true;
            ghost.Opacity = 0;
            ghost.IsVisible = true;
            ghost.UpdateLayout();
            _ghostSize = ghost.DesiredSize;
            ghost.Opacity = 1;
            if (list.GetValue(DropIndicatorProperty) is { } indicator)
            {
                indicator.IsVisible = true;
            }
        }

        // 更新浮起卡片位置与插入指示线（卡片保持抓取点不漂移）
        private void UpdateDrag(Point position)
        {
            if (Segments is not { } segments || list.GetValue(DragGhostProperty) is not { } ghost || list.GetValue(DropIndicatorProperty) is not { } indicator)
            {
                return;
            }

            // 卡片以指针为中心悬浮在指针上方
            Canvas.SetLeft(ghost, position.X - _ghostSize.Width / 2);
            Canvas.SetTop(ghost, position.Y - _ghostSize.Height - 12);

            var (_, indicatorY) = CalculateDropPosition(position, segments);
            Canvas.SetLeft(indicator, 0);
            Canvas.SetTop(indicator, indicatorY);
            indicator.Width = list.Bounds.Width;
        }

        // 计算指针位置对应的插入序号与指示线纵坐标（按各行中线判断，跳过被拖拽行）
        private (int Index, double IndicatorY) CalculateDropPosition(Point position, ObservableCollection<ReplySegmentViewModel> segments)
        {
            var rows = new List<(double Top, double Bottom)>();
            foreach (var segment in segments)
            {
                if (ReferenceEquals(segment, _dragSegment))
                {
                    continue;
                }

                if (list.ContainerFromItem(segment) is { } container
                    && container.TranslatePoint(new Point(0, 0), list) is { } topLeft)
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

        // 结束拖拽并清理视觉状态
        private void EndDrag()
        {
            if (_dragContainer is not null)
            {
                _dragContainer.Opacity = 1;
            }

            _dragContainer = null;
            _dragSegment = null;
            _isDragging = false;
            if (list.GetValue(DragGhostProperty) is { } ghost)
            {
                ghost.IsVisible = false;
            }

            if (list.GetValue(DropIndicatorProperty) is { } indicator)
            {
                indicator.IsVisible = false;
            }
        }

        private static ReplySegmentViewModel? FindSegment(Control source)
        {
            var current = source;
            while (current is not null)
            {
                if (current.DataContext is ReplySegmentViewModel segment)
                {
                    return segment;
                }

                current = current.GetVisualParent() as Control;
            }

            return null;
        }

        // 判断事件源是否位于输入类控件内（这些控件上按下不启动拖拽）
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

    #endregion
}