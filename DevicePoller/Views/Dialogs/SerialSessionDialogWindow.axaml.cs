using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Views.Dialogs;

/// <summary>新建串口调试会话对话框窗口</summary>
public partial class SerialSessionDialogWindow : Window
{
    public SerialSessionDialogWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HookViewModel();
        Opened += (_, _) => NameInput.Focus();
        KeyDown += OnDialogKeyDown;
        HookViewModel();
    }

    private void HookViewModel()
    {
        if (DataContext is not SerialSessionDialogViewModel vm)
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
        if (DataContext is not SerialSessionDialogViewModel vm)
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
        => Close((DataContext as SerialSessionDialogViewModel)?.Result);

    private void OnCancel(object? sender, EventArgs e)
        => Close(null);
}