using System;
using Avalonia.Controls;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Views.Dialogs;

public partial class SocketSessionDialogWindow : Window
{
    public SocketSessionDialogWindow()
    {
        InitializeComponent();
        DataContextChanged += (s, e) => HookViewModel();
        HookViewModel();
    }

    // VM 校验通过/取消后携带结果关闭窗口（VM 不直接持有 Window 引用）
    private void HookViewModel()
    {
        if (DataContext is not SocketSessionDialogViewModel vm)
        {
            return;
        }

        vm.ConfirmRequested -= OnConfirm;
        vm.CancelRequested -= OnCancel;
        vm.ConfirmRequested += OnConfirm;
        vm.CancelRequested += OnCancel;
    }

    private void OnConfirm(object? sender, EventArgs e)
        => Close((DataContext as SocketSessionDialogViewModel)?.Result);

    private void OnCancel(object? sender, EventArgs e)
        => Close(null);
}