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
        ConfirmButton.Click += (_, _) => CloseWith(true);
        CancelButton.Click += (_, _) => CloseWith(false);
        // 打开时焦点默认落到「取消」，避免误按 Enter 触发删除
        Opened += (_, _) => CancelButton.Focus();
        KeyDown += OnDialogKeyDown;
    }

    /// <summary>弹出确认对话框并等待用户选择</summary>
    public static async Task<bool> ShowAsync(Window owner, string title, string message)
    {
        var dialog = new ConfirmDialogWindow { Title = title };
        dialog.TitleText.Text = title;
        dialog.MessageText.Text = message;
        return await dialog.ShowOwnedAsync(owner, () => dialog._isConfirmed);
    }

    private void CloseWith(bool isConfirmed)
    {
        _isConfirmed = isConfirmed;
        Close();
    }

    private void OnTitleBandPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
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
