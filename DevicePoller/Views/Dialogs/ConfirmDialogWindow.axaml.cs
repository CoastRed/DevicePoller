using Avalonia.Controls;

namespace DevicePoller.Views.Dialogs;

/// <summary>删除等破坏性操作的确认对话框（确认返回 true，取消返回 false）</summary>
public partial class ConfirmDialogWindow : Window
{
    public ConfirmDialogWindow()
    {
        InitializeComponent();
        ConfirmButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
    }

    /// <summary>弹出确认对话框并等待用户选择</summary>
    public static async Task<bool> ShowAsync(Window owner, string title, string message)
    {
        var dialog = new ConfirmDialogWindow { Title = title };
        dialog.MessageText.Text = message;
        return await dialog.ShowDialog<bool>(owner);
    }
}
