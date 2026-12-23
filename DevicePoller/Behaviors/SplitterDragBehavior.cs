using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace DevicePoller.Behaviors;

/// <summary>
/// 分隔条横向拖拽：按住分隔条左右拖动时，把起拖宽度加上指针位移作为提议宽度经命令交回持有者
/// 挂在分隔条元素上；最小 / 最大宽的裁剪与记忆由接收命令的一方（ViewModel）负责，本行为不持有业务规则
/// </summary>
public static class SplitterDragBehavior
{
    #region 附加属性

    /// <summary>是否启用拖拽</summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsEnabled", typeof(SplitterDragBehavior));

    /// <summary>目标当前宽度（单向绑定持有者的宽度属性），按下时读取作为起拖宽度</summary>
    public static readonly AttachedProperty<double> WidthProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("Width", typeof(SplitterDragBehavior));

    /// <summary>拖动过程中以提议的绝对宽度为参数调用</summary>
    public static readonly AttachedProperty<ICommand?> ResizeCommandProperty =
        AvaloniaProperty.RegisterAttached<Control, ICommand?>("ResizeCommand", typeof(SplitterDragBehavior));

    private static readonly AttachedProperty<DragController?> ControllerProperty =
        AvaloniaProperty.RegisterAttached<Control, DragController?>("Controller", typeof(SplitterDragBehavior));

    public static bool GetIsEnabled(Control grip) => grip.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(Control grip, bool value) => grip.SetValue(IsEnabledProperty, value);

    public static double GetWidth(Control grip) => grip.GetValue(WidthProperty);

    public static void SetWidth(Control grip, double value) => grip.SetValue(WidthProperty, value);

    public static ICommand? GetResizeCommand(Control grip) => grip.GetValue(ResizeCommandProperty);

    public static void SetResizeCommand(Control grip, ICommand? value) => grip.SetValue(ResizeCommandProperty, value);

    static SplitterDragBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control, bool>(OnIsEnabledChanged);
    }

    #endregion

    #region 启用与停用

    private static void OnIsEnabledChanged(Control grip, AvaloniaPropertyChangedEventArgs<bool> _)
    {
        grip.GetValue(ControllerProperty)?.Detach();
        if (!GetIsEnabled(grip))
        {
            grip.SetValue(ControllerProperty, null);
            return;
        }

        var controller = new DragController(grip);
        grip.SetValue(ControllerProperty, controller);
        controller.Attach();
    }

    #endregion

    #region 拖拽控制器

    private sealed class DragController(Control grip)
    {
        private double _startWidth;
        private Point _startPoint;
        private bool _isDragging;

        public void Attach()
        {
            grip.PointerPressed += OnPointerPressed;
            grip.PointerMoved += OnPointerMoved;
            grip.PointerReleased += OnPointerReleased;
            grip.PointerCaptureLost += OnPointerCaptureLost;
        }

        public void Detach()
        {
            grip.PointerPressed -= OnPointerPressed;
            grip.PointerMoved -= OnPointerMoved;
            grip.PointerReleased -= OnPointerReleased;
            grip.PointerCaptureLost -= OnPointerCaptureLost;
            EndDrag();
        }

        private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _isDragging = true;
            _startWidth = GetWidth(grip);
            // 以顶层窗口为参照系：分隔条自身随宽度移动，相对它的位移恒为零
            _startPoint = e.GetPosition(null);
            e.Pointer.Capture(grip);
            e.Handled = true;
        }

        private void OnPointerMoved(object? sender, PointerEventArgs e)
        {
            if (!_isDragging)
            {
                return;
            }

            var command = GetResizeCommand(grip);
            var proposedWidth = _startWidth + e.GetPosition(null).X - _startPoint.X;
            // 值类型参数的命令收到 null 时 CanExecute 恒为 false，须传入真实参数
            if (command?.CanExecute(proposedWidth) == true)
            {
                command.Execute(proposedWidth);
            }

            e.Handled = true;
        }

        private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            EndDrag(e.Pointer);
            e.Handled = true;
        }

        private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndDrag(e.Pointer);

        private void EndDrag(IPointer? pointer = null)
        {
            if (!_isDragging)
            {
                return;
            }

            _isDragging = false;
            pointer?.Capture(null);
        }
    }

    #endregion
}