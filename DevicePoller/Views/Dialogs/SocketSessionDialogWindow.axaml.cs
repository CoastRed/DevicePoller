using System;
using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Views.Dialogs;

public partial class SocketSessionDialogWindow : Window
{
    public SocketSessionDialogWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HookViewModel();
        Opened += (_, _) => Form.FocusNameInput();
        KeyDown += OnDialogKeyDown;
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

    private void OnTitleBandPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not SocketSessionDialogViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            vm.CancelCommand.Execute(null);
            return;
        }

        if (e.Key == Key.Enter && !CancelButton.IsFocused)
        {
            e.Handled = true;
            vm.ConfirmCommand.Execute(null);
        }
    }

    private void OnConfirm(object? sender, EventArgs e)
        => Close((DataContext as SocketSessionDialogViewModel)?.Result);

    private void OnCancel(object? sender, EventArgs e)
        => Close(null);
}