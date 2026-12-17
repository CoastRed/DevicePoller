using Avalonia.Controls;
using Avalonia.Input;

namespace DevicePoller.Views.Dialogs;

/// <summary>发现新版本时的提示对话框（立即更新返回 true，稍后返回 false）</summary>
public partial class UpdatePromptWindow : Window
{
    private bool _isConfirmed;

    public UpdatePromptWindow()
    {
        InitializeComponent();
        ConfirmButton.Click += (_, _) => CloseWith(true);
        CancelButton.Click += (_, _) => CloseWith(false);
        // 非破坏性操作，焦点默认落在「立即更新」，Enter 即可确认
        Opened += (_, _) => ConfirmButton.Focus();
        KeyDown += OnDialogKeyDown;
    }

    /// <summary>弹出更新提示并等待用户选择</summary>
    public static async Task<bool> ShowAsync(Window owner, string title, string message)
    {
        var dialog = new UpdatePromptWindow { Title = title };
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