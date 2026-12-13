using DevicePoller.Core.Socket;
using Xunit;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Core.Tests.ViewModels.Dialogs;

public sealed class SocketSessionDialogViewModelTests
{
    [Fact]
    public void Confirm_TCP客户端全留空时使用默认地址端口()
    {
        var viewModel = new SocketSessionDialogViewModel { Kind = SocketSessionKind.TcpClient };

        viewModel.ConfirmCommand.Execute(null);

        var result = viewModel.Result;
        Assert.NotNull(result);
        Assert.Equal(SocketSessionKind.TcpClient, result!.Settings.Kind);
        Assert.Equal("127.0.0.1", result.Settings.Host);
        Assert.Equal(8080, result.Settings.Port);
    }

    [Fact]
    public void Confirm_TCP服务端留空地址时默认监听全部网卡()
    {
        var viewModel = new SocketSessionDialogViewModel { Kind = SocketSessionKind.TcpServer };

        viewModel.ConfirmCommand.Execute(null);

        Assert.Equal("0.0.0.0", viewModel.Result?.Settings.Host);
        Assert.Equal(8080, viewModel.Result?.Settings.Port);
    }

    [Fact]
    public void Confirm_UDP留空时使用默认本地与目标参数()
    {
        var viewModel = new SocketSessionDialogViewModel { Kind = SocketSessionKind.Udp };

        viewModel.ConfirmCommand.Execute(null);

        var settings = viewModel.Result?.Settings;
        Assert.NotNull(settings);
        Assert.Equal(SocketSessionKind.Udp, settings!.Kind);
        Assert.Equal("127.0.0.1", settings.LocalHost);
        Assert.Equal(8080, settings.LocalPort);
        Assert.Equal("127.0.0.1", settings.RemoteHost);
        Assert.Equal(8080, settings.RemotePort);
    }

    [Fact]
    public void Confirm_自定义参数被保留()
    {
        var viewModel = new SocketSessionDialogViewModel
        {
            Kind = SocketSessionKind.TcpClient,
            Name = "自定义会话",
            Host = " 192.168.1.10 ",
            Port = " 9000 ",
        };

        viewModel.ConfirmCommand.Execute(null);

        var result = viewModel.Result;
        Assert.NotNull(result);
        Assert.Equal("自定义会话", result!.Name);
        Assert.Equal("192.168.1.10", result.Settings.Host);
        Assert.Equal(9000, result.Settings.Port);
    }

    [Fact]
    public void Confirm_端口非数字时提示错误并标红字段_切换类型后自动清除()
    {
        var viewModel = new SocketSessionDialogViewModel { Kind = SocketSessionKind.TcpClient, Port = "abc" };

        viewModel.ConfirmCommand.Execute(null);

        Assert.Null(viewModel.Result);
        Assert.True(viewModel.HasError);
        Assert.True(viewModel.HasPortError);
        Assert.False(string.IsNullOrEmpty(viewModel.ErrorMessage));

        viewModel.Kind = SocketSessionKind.Udp;

        Assert.False(viewModel.HasError);
        Assert.False(viewModel.HasPortError);
    }
}