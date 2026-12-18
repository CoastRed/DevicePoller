using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DevicePoller.Views.Dialogs;

/// <summary>软键盘避让：Android 不因软键盘缩放窗口，只经 InputPane 上报遮挡区域；按遮挡高度给目标控件加下边距，让贴底内容（表单底栏）保持可见</summary>
internal static class InputPaneAvoidance
{
    #region 入口

    /// <summary>为目标订阅软键盘状态（挂到视觉树后生效），返回句柄用于解除订阅</summary>
    public static IDisposable Attach(Control target) => new Avoidance(target);

    #endregion

    #region 订阅与避让

    private sealed class Avoidance : IDisposable
    {
        private readonly Control _target;
        private readonly Thickness _originalMargin;
        private TopLevel? _topLevel;

        public Avoidance(Control target)
        {
            _target = target;
            _originalMargin = target.Margin;
            target.AttachedToVisualTree += OnAttached;
            target.DetachedFromVisualTree += OnDetached;
            if (target.IsAttachedToVisualTree())
            {
                Subscribe();
            }
        }

        private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e) => Subscribe();

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => Unsubscribe();

        private void Subscribe()
        {
            Unsubscribe();
            if (TopLevel.GetTopLevel(_target) is not { } topLevel)
            {
                return;
            }

            _topLevel = topLevel;
            if (topLevel.InputPane is { } pane)
            {
                pane.StateChanged += OnInputPaneChanged;
            }

            Update();
        }

        private void Unsubscribe()
        {
            if (_topLevel is { } topLevel && topLevel.InputPane is { } pane)
            {
                pane.StateChanged -= OnInputPaneChanged;
            }

            _topLevel = null;
            _target.Margin = _originalMargin;
        }

        private void OnInputPaneChanged(object? sender, InputPaneStateEventArgs e) => Update();

        // 遮挡高度 = 目标自然底边 − 键盘顶边（同一 TopLevel 坐标系），只取正数；自然底边要把当前已加的避让边距加回去
        private void Update()
        {
            var topLevel = _topLevel;
            if (topLevel is null)
            {
                return;
            }

            var pane = topLevel.InputPane;
            if (pane is null)
            {
                return;
            }

            var occluded = pane.OccludedRect;
            var overlap = 0.0;
            var bottom = _target.TranslatePoint(new Point(0, _target.Bounds.Height), topLevel);
            if (pane.State == InputPaneState.Open && occluded.Height > 0 && bottom is not null)
            {
                var naturalBottom = bottom.Value.Y + _target.Margin.Bottom - _originalMargin.Bottom;
                overlap = Math.Max(0, naturalBottom - occluded.Top);
            }

            _target.Margin = new Thickness(_originalMargin.Left, _originalMargin.Top, _originalMargin.Right, overlap);

            // 底栏让位后内容区变矮，等布局完成再把焦点字段滚回可见区
            Dispatcher.UIThread.Post(
                () => (topLevel.FocusManager?.GetFocusedElement() as Control)?.BringIntoView(),
                DispatcherPriority.Loaded);
        }

        public void Dispose()
        {
            _target.AttachedToVisualTree -= OnAttached;
            _target.DetachedFromVisualTree -= OnDetached;
            Unsubscribe();
        }
    }

    #endregion
}
