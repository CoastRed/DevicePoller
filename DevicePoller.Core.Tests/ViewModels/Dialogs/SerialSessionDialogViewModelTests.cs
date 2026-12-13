using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Dialogs;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Dialogs;

public sealed class SerialSessionDialogViewModelTests
{
    [Fact]
    public void 构造与刷新_枚举可用串口并默认选中首个端口()
    {
        var enumerator = new StubSerialPortEnumerator(
            new SerialPortInfo("COM3", "COM3 (USB-SERIAL CH340)"),
            new SerialPortInfo("COM5", "COM5 (CP210x)"));

        var vm = new SerialSessionDialogViewModel(enumerator);

        Assert.Equal(2, vm.AvailablePorts.Count);
        Assert.Equal("COM3", vm.PortName);
        Assert.Equal("115200", vm.BaudRateText);

        enumerator.Ports.Add(new SerialPortInfo("COM8", "COM8"));
        vm.RefreshPortsCommand.Execute(null);
        Assert.Equal(3, vm.AvailablePorts.Count);
        Assert.Equal(2, enumerator.RefreshCount);
    }

    [Fact]
    public void Confirm_空端口或越界波特率被拦截并设置错误标记()
    {
        var vm = new SerialSessionDialogViewModel(new StubSerialPortEnumerator());
        vm.PortName = "   ";
        vm.ConfirmCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.True(vm.HasPortError);
        Assert.True(vm.HasError);

        vm.PortName = "COM4";
        vm.BaudRateText = "99999999";
        vm.ConfirmCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.False(vm.HasPortError);
        Assert.True(vm.HasBaudRateError);
    }

    [Fact]
    public void Confirm_合法自定义波特率与硬件流控时输出锁定配置()
    {
        var confirmed = false;
        var vm = new SerialSessionDialogViewModel(new StubSerialPortEnumerator())
        {
            Name = "温控表",
            Group = "产线1",
            PortName = "/dev/ttyUSB0",
            BaudRateText = "500000",
            DataBits = 7,
            Parity = SerialPortParity.Even,
            StopBits = SerialPortStopBits.Two,
            Handshake = SerialHandshake.RequestToSend,
            DtrEnable = true,
            RtsEnable = true,
            TextEncoding = TextEncodingKind.Gbk,
            AutoReconnect = true,
        };
        vm.ConfirmRequested += (_, _) => confirmed = true;

        vm.ConfirmCommand.Execute(null);

        Assert.True(confirmed);
        Assert.NotNull(vm.Result);
        Assert.Equal("温控表", vm.Result.Name);
        Assert.Equal("产线1", vm.Result.Group);
        Assert.Equal("/dev/ttyUSB0", vm.Result.Settings.PortName);
        Assert.Equal(500000, vm.Result.Settings.BaudRate);
        Assert.Equal(TextEncodingKind.Gbk, vm.Result.Settings.TextEncoding);
        Assert.False(vm.Result.Settings.RtsEnable);
        Assert.False(vm.IsRtsEditable);
        Assert.True(vm.Result.Settings.AutoReconnect);
    }

    [Fact]
    public void 复制已有会话预填参数与预设脚本副本()
    {
        var source = new SerialSessionConfig
        {
            Name = "传感器A",
            Group = "机台2",
            Settings = new SerialSessionSettings { PortName = "COM7", BaudRate = 9600, TextEncoding = TextEncodingKind.Gbk },
            PresetMessages = [new SocketPresetMessageConfig { Name = "读值", Content = "01 03", UseHex = true }],
        };

        var vm = new SerialSessionDialogViewModel(new StubSerialPortEnumerator(), copyFrom: source);
        vm.ConfirmCommand.Execute(null);

        Assert.NotNull(vm.Result);
        Assert.Contains("传感器A", vm.Result.Name);
        Assert.Equal("COM7", vm.Result.Settings.PortName);
        Assert.Equal(9600, vm.Result.Settings.BaudRate);
        Assert.Single(vm.Result.PresetMessages);
        Assert.NotSame(source.PresetMessages[0], vm.Result.PresetMessages[0]);
    }
}