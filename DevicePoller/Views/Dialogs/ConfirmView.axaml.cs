using System;
using Avalonia.Controls;
using Avalonia.Input;

namespace DevicePoller.Views.Dialogs;

/// <summary>删除等破坏性操作的确认内容（标题带 + 正文 + 底栏），桌面窗口与移动端覆盖层共用；确认 / 取消以事件通知宿主</summary>
public partial class ConfirmView : UserControl
{
    public ConfirmView()
    {
        InitializeComponent();
        ConfirmButton.Click += (_, _) => Confirmed?.Invoke(this, EventArgs.Empty);
        CancelButton.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>用户点击确认（删除）</summary>
    public event EventHandler? Confirmed;

    /// <summary>用户点击取消</summary>
    public event EventHandler? Cancelled;

    /// <summary>设置标题与正文；给出 actionText 时按非破坏性操作呈现</summary>
    public void SetMessage(string title, string message, string? actionText = null)
    {
        TitleText.Text = title;
        MessageText.Text = message;
        if (actionText is null)
        {
            return;
        }

        TitleBand.Classes.Remove("danger");
        TitleBadge.IsVisible = false;
        DeleteHint.IsVisible = false;
        ConfirmButton.Classes.Remove("dangerAction");
        ConfirmButton.Classes.Add("primaryAction");
        ConfirmButton.Content = actionText;
    }

    /// <summary>焦点落到取消按钮，避免误按 Enter 触发删除</summary>
    public void FocusCancelButton() => CancelButton.Focus();

    // 桌面窗口中按住色带可拖动；移动端覆盖层没有窗口，不处理
    private void OnTitleBandPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && TopLevel.GetTopLevel(this) is Window window)
        {
            window.BeginMoveDrag(e);
        }
    }
}
