using Avalonia.Controls;
using Avalonia.Input;

namespace DevicePoller.Views.Dialogs;

/// <summary>删除等破坏性操作的确认对话框（确认返回 true，取消返回 false）</summary>
public partial class ConfirmDialogWindow : Window
{
    private bool _isConfirmed;

    public ConfirmDialogWindow()
    {
        InitializeComponent();
        ConfirmContent.Confirmed += (_, _) => CloseWith(true);
        ConfirmContent.Cancelled += (_, _) => CloseWith(false);
        // 打开时焦点默认落到「取消」，避免误按 Enter 触发删除
        Opened += (_, _) => ConfirmContent.FocusCancelButton();
        KeyDown += OnDialogKeyDown;
    }

    /// <summary>弹出确认对话框并等待用户选择</summary>
    public static async Task<bool> ShowAsync(Window owner, string title, string message, string? actionText = null)
    {
        var dialog = new ConfirmDialogWindow { Title = title };
        dialog.ConfirmContent.SetMessage(title, message, actionText);
        return await dialog.ShowOwnedAsync(owner, () => dialog._isConfirmed);
    }

    private void CloseWith(bool isConfirmed)
    {
        _isConfirmed = isConfirmed;
        Close();
    }

    private void OnDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseWith(false);
        }
    }
}
