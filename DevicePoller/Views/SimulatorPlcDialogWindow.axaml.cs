using Avalonia.Controls;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

public partial class SimulatorPlcDialogWindow : Window
{
    public SimulatorPlcDialogWindow()
    {
        InitializeComponent();
        DataContextChanged += (s, e) => HookViewModel();
        HookViewModel();
    }

    // VM 校验通过/取消后携带结果关闭窗口（VM 不直接持有 Window 引用）
    private void HookViewModel()
    {
        if (DataContext is not SimulatorPlcDialogViewModel vm)
        {
            return;
        }

        vm.ConfirmRequested -= OnConfirm;
        vm.CancelRequested -= OnCancel;
        vm.ConfirmRequested += OnConfirm;
        vm.CancelRequested += OnCancel;
    }

    private void OnConfirm(object? sender, EventArgs e)
        => Close((DataContext as SimulatorPlcDialogViewModel)?.Result);

    private void OnCancel(object? sender, EventArgs e)
        => Close(null);
}
