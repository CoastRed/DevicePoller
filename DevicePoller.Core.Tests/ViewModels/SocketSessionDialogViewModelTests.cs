using DevicePoller.Core.Socket;
using DevicePoller.ViewModels;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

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
        Assert.False(result.Settings.UseHex);
        Assert.Equal(0, result.Settings.SendIntervalMilliseconds);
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
            UseHex = true,
            SendIntervalMilliseconds = "500",
        };

        viewModel.ConfirmCommand.Execute(null);

        var result = viewModel.Result;
        Assert.NotNull(result);
        Assert.Equal("自定义会话", result!.Name);
        Assert.Equal("192.168.1.10", result.Settings.Host);
        Assert.Equal(9000, result.Settings.Port);
        Assert.True(result.Settings.UseHex);
        Assert.Equal(500, result.Settings.SendIntervalMilliseconds);
    }

    [Fact]
    public void Confirm_端口非数字时提示错误且不产生结果()
    {
        var viewModel = new SocketSessionDialogViewModel { Kind = SocketSessionKind.TcpClient, Port = "abc" };

        viewModel.ConfirmCommand.Execute(null);

        Assert.Null(viewModel.Result);
        Assert.False(string.IsNullOrEmpty(viewModel.ErrorMessage));
    }

    [Fact]
    public void Confirm_周期非数字时提示错误且不产生结果()
    {
        var viewModel = new SocketSessionDialogViewModel { Kind = SocketSessionKind.Udp, SendIntervalMilliseconds = "1.5" };

        viewModel.ConfirmCommand.Execute(null);

        Assert.Null(viewModel.Result);
        Assert.False(string.IsNullOrEmpty(viewModel.ErrorMessage));
    }
}