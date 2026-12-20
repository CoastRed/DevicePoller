using System.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using DevicePoller.ViewModels.Socket;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Socket;

/// <summary>发送栏非默认选项摘要：模式与清除输入收进选项对话框后，摘要需随之给出当前状态并通知刷新</summary>
public sealed class SocketSessionSendOptionsTests
{
    [Fact]
    public void 默认选项_无摘要()
    {
        var viewModel = CreateSession();

        Assert.False(viewModel.HasCustomSendOptions);
        Assert.Equal(string.Empty, viewModel.SendOptionsSummary);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void 开启模式或清除输入_摘要包含该项并通知刷新(bool useHex, bool clearAfterSend)
    {
        var viewModel = CreateSession();
        var raised = new List<string?>();
        ((INotifyPropertyChanged)viewModel).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        viewModel.UseHex = useHex;
        viewModel.ClearInputAfterSend = clearAfterSend;

        Assert.True(viewModel.HasCustomSendOptions);
        Assert.Single(viewModel.SendOptionsSummary.Split(" / "));
        Assert.Contains(nameof(SocketSessionViewModel.HasCustomSendOptions), raised);
        Assert.Contains(nameof(SocketSessionViewModel.SendOptionsSummary), raised);
    }

    [Fact]
    public void 全部非默认选项_按顺序用斜杠连接()
    {
        var viewModel = CreateSession();

        viewModel.UseHex = true;
        viewModel.ClearInputAfterSend = true;
        viewModel.ChecksumMode = SendChecksumMode.Sum8;
        viewModel.TerminatorMode = SendTerminatorMode.Crlf;
        viewModel.CustomSuffix = "0D0A";

        Assert.Equal(5, viewModel.SendOptionsSummary.Split(" / ").Length);
    }

    private static SocketSessionViewModel CreateSession()
        => new(new UnusedSocketSessionFactory(), new SocketSessionConfig { Name = "S" });

    /// <summary>占位会话工厂：摘要测试不启动会话，不应创建会话</summary>
    private sealed class UnusedSocketSessionFactory : ISocketSessionFactory
    {
        public ISocketSession Create(SocketSessionKind kind, SocketSessionSettings settings)
            => throw new InvalidOperationException("摘要测试不应创建会话");
    }
}
