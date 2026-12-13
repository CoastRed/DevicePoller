using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace DevicePoller.Views.Dialogs;

/// <summary>对话框窗口辅助：以所属窗口的非模态方式显示，主窗口标题栏保持可拖动</summary>
public static class DialogWindowExtensions
{
    /// <summary>
    /// 在所属窗口上方显示对话框并等待其关闭，关闭后返回 resultSelector 的结果。
    /// 背景交互由主窗口的模态蒙版与禁用工作区阻止
    /// </summary>
    public static async Task<T> ShowOwnedAsync<T>(this Window dialog, Window owner, Func<T> resultSelector)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Closed += (_, _) => completion.TrySetResult(resultSelector());
        FollowOwner(dialog, owner);
        dialog.Show(owner);
        return await completion.Task;
    }

    /// <summary>主窗口拖动或缩放时让居中的对话框跟随，避免脱离所属窗口</summary>
    private static void FollowOwner(Window dialog, Window owner)
    {
        if (dialog.WindowStartupLocation != WindowStartupLocation.CenterOwner)
        {
            return;
        }

        void OnOwnerMoved(object? sender, PixelPointEventArgs e) => CenterOnOwner(dialog, owner);
        void OnOwnerResized(object? sender, WindowResizedEventArgs e) => CenterOnOwner(dialog, owner);

        // 拖动标题栏或点击窗口按钮后，把键盘焦点还给对话框，保证 Enter / Esc 继续可用
        void OnOwnerPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (owner.WindowState != WindowState.Minimized)
            {
                dialog.Activate();
            }
        }

        owner.PositionChanged += OnOwnerMoved;
        owner.Resized += OnOwnerResized;
        owner.PointerReleased += OnOwnerPointerReleased;
        dialog.Closed += (_, _) =>
        {
            owner.PositionChanged -= OnOwnerMoved;
            owner.Resized -= OnOwnerResized;
            owner.PointerReleased -= OnOwnerPointerReleased;
        };
    }

    private static void CenterOnOwner(Window dialog, Window owner)
    {
        if (!dialog.IsVisible || dialog.Bounds.Width <= 0 || dialog.Bounds.Height <= 0)
        {
            return;
        }

        var scaling = owner.RenderScaling;
        dialog.Position = new PixelPoint(
            owner.Position.X + (int)((owner.Bounds.Width - dialog.Bounds.Width) / 2 * scaling),
            owner.Position.Y + (int)((owner.Bounds.Height - dialog.Bounds.Height) / 2 * scaling));
    }
}
