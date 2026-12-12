using System.Text;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

/// <summary>快捷指令添加与发送链路（脚本级校验/结束符附加）测试</summary>
public sealed class SocketSessionQuickCommandTests
{
    [Fact]
    public async Task 添加快捷指令_校验与结束符写入脚本()
    {
        var viewModel = CreateStartedSession();

        viewModel.QuickDraft.Name = "快捷1";
        viewModel.QuickDraft.Content = "02210";
        viewModel.QuickDraft.ChecksumMode = SendChecksumMode.Sum8;
        viewModel.QuickDraft.TerminatorMode = SendTerminatorMode.Crlf;

        viewModel.AddQuickCommandCommand.Execute(null);

        var script = Assert.Single(viewModel.Scripts);
        Assert.Equal("快捷1", script.Name);
        Assert.Equal(SocketScriptType.Manual, script.ScriptType);
        Assert.Equal(SendChecksumMode.Sum8, script.ChecksumMode);
        Assert.Equal(SendTerminatorMode.Crlf, script.TerminatorMode);
        Assert.Equal(string.Empty, viewModel.QuickDraft.Name);
    }

    [Fact]
    public async Task 添加快捷指令_名称未填时提示错误且不落库()
    {
        var viewModel = CreateStartedSession();
        viewModel.QuickDraft.Content = "02210";

        viewModel.AddQuickCommandCommand.Execute(null);

        Assert.Empty(viewModel.Scripts);
        Assert.False(string.IsNullOrEmpty(viewModel.QuickDraft.ErrorMessage));
    }

    [Fact]
    public async Task 发送快捷指令_会话十六进制时按脚本文本模式发送()
    {
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig
        {
            Name = "S",
            Settings = new SocketSessionSettings { UseHex = true },   // 会话处于十六进制模式
        });
        viewModel.StartSessionCommand.Execute(null);

        viewModel.QuickDraft.Name = "快捷1";
        viewModel.QuickDraft.Content = "02210";
        viewModel.QuickDraft.ChecksumMode = SendChecksumMode.Sum8;
        viewModel.AddQuickCommandCommand.Execute(null);

        var script = Assert.Single(viewModel.Scripts);
        await viewModel.SendScriptCommand.ExecuteAsync(script);

        var sent = Assert.Single(factory.Session.SentFrames);
        var body = Encoding.UTF8.GetBytes("02210");
        Assert.Equal(body, sent[..body.Length]);
        Assert.Equal((byte)(body.Sum(static b => b) & 0xFF), sent[^1]);
    }

    private static SocketSessionViewModel CreateStartedSession(StubSocketSessionFactory? factory = null)
    {
        factory ??= new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig { Name = "S" });
        viewModel.StartSessionCommand.Execute(null);
        return viewModel;
    }

    /// <summary>捕获发送帧的会话桩</summary>
    private sealed class StubSocketSession : ISocketSession
    {
        public SocketSessionKind Kind => SocketSessionKind.TcpClient;

        public bool IsRunning => true;

        #pragma warning disable CS0067
    public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

        #pragma warning disable CS0067
    public event EventHandler<SocketStateChangedEventArgs>? StateChanged;

        public List<byte[]> SentFrames { get; } = [];

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync() => Task.CompletedTask;

        public Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default)
        {
            SentFrames.Add(data);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>返回捕获会话的工厂桩</summary>
    private sealed class StubSocketSessionFactory : ISocketSessionFactory
    {
        public StubSocketSession Session { get; } = new();

        public ISocketSession Create(SocketSessionKind kind, SocketSessionSettings settings) => Session;
    }
}