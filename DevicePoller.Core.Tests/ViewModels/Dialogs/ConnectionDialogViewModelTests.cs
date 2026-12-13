using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Dialogs;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Dialogs;

public sealed class ConnectionDialogViewModelTests
{
    [Fact]
    public void 构造_新建与编辑模式自动区分标题()
    {
        var addVm = new ConnectionDialogViewModel("连接 1", []);
        var editVm = new ConnectionDialogViewModel("产线 PLC", new ModbusConnectionSettings(), "车间 A", ["车间 A"]);

        Assert.False(addVm.IsEditMode);
        Assert.Equal(LangStrings.Get("Main_AddConnection"), addVm.DialogTitle);

        Assert.True(editVm.IsEditMode);
        Assert.Equal(LangStrings.Get("Dialog_EditConnection"), editVm.DialogTitle);
    }

    [Fact]
    public void Confirm_名称为空时提示错误并标红_输入后自动清除标红()
    {
        var viewModel = new ConnectionDialogViewModel(string.Empty, []);

        viewModel.ConfirmCommand.Execute(null);

        Assert.Null(viewModel.Result);
        Assert.True(viewModel.HasError);
        Assert.True(viewModel.HasNameError);

        viewModel.Name = "PLC-1";

        Assert.False(viewModel.HasNameError);
    }

    [Fact]
    public void Confirm_端口或超时非数字时精准标红对应字段()
    {
        var viewModel = new ConnectionDialogViewModel("PLC-1", [])
        {
            Port = "abc",
            TimeoutMilliseconds = "xyz",
        };

        viewModel.ConfirmCommand.Execute(null);

        Assert.Null(viewModel.Result);
        Assert.True(viewModel.HasError);
        Assert.True(viewModel.HasPortError);
        Assert.True(viewModel.HasTimeoutError);
        Assert.False(viewModel.HasBaudRateError);
    }
}