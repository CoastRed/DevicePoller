using System.Text;
using Avalonia.Threading;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using DevicePoller.ViewModels.Socket;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Socket;

/// <summary>自动回复链路：接收事件 → 规则匹配 → 回复（服务端定向回复来源客户端，客户端 / UDP 回复到会话对端）</summary>
public sealed class SocketSessionAutoReplyTests
{
    [Fact]
    public async Task 服务端会话收到匹配数据时_启用的自动回复脚本定向回复来源客户端()
    {
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, CreateConfig(SocketSessionKind.TcpServer, EnabledAutoReply()));

        await viewModel.StartSessionCommand.ExecuteAsync(null);
        factory.Session.RaiseReceived("c1", "10.0.0.1:5000", Encoding.UTF8.GetBytes("HELLO WORLD"));
        Dispatcher.UIThread.RunJobs();

        var sent = Assert.Single(factory.Session.SentFrames);
        Assert.Equal("OK", Encoding.UTF8.GetString(sent.Data));
        Assert.Equal("c1", sent.TargetId);
        Assert.Contains(viewModel.LogEntries, static e => e.IsFromScript);
    }

    [Fact]
    public async Task 客户端会话收到匹配数据时_自动回复发送到会话对端()
    {
        // 此前自动回复被限定为服务端模式，客户端会话里创建的自动回复脚本从不执行
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, CreateConfig(SocketSessionKind.TcpClient, EnabledAutoReply()));

        await viewModel.StartSessionCommand.ExecuteAsync(null);
        factory.Session.RaiseReceived(null, "127.0.0.1:8080", Encoding.UTF8.GetBytes("HELLO WORLD"));
        Dispatcher.UIThread.RunJobs();

        var sent = Assert.Single(factory.Session.SentFrames);
        Assert.Equal("OK", Encoding.UTF8.GetString(sent.Data));
        Assert.Null(sent.TargetId);
    }

    [Fact]
    public async Task 未启用或规则未命中的脚本不回复()
    {
        var disabled = new SocketPresetMessageConfig
        {
            Name = "未启用",
            Content = "NO",
            ScriptType = DebugScriptType.AutoReply,
            Enabled = false,
            MatchType = DebugMatchType.Contains,
            MatchPattern = "HELLO",
        };
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, CreateConfig(SocketSessionKind.TcpServer, disabled, EnabledAutoReply()));

        await viewModel.StartSessionCommand.ExecuteAsync(null);

        // 只有启用的脚本命中时才回复
        factory.Session.RaiseReceived("c1", "10.0.0.1:5000", Encoding.UTF8.GetBytes("HELLO WORLD"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("OK", Encoding.UTF8.GetString(Assert.Single(factory.Session.SentFrames).Data));

        // 规则未命中不回复
        factory.Session.RaiseReceived("c1", "10.0.0.1:5000", Encoding.UTF8.GetBytes("WORLD"));
        Dispatcher.UIThread.RunJobs();
        Assert.Single(factory.Session.SentFrames);
    }

    private static SocketPresetMessageConfig EnabledAutoReply() => new()
    {
        Name = "应答",
        Content = "OK",
        ScriptType = DebugScriptType.AutoReply,
        Enabled = true,
        MatchType = DebugMatchType.Contains,
        MatchPattern = "HELLO",
    };

    private static SocketSessionConfig CreateConfig(SocketSessionKind kind, params SocketPresetMessageConfig[] presets) => new()
    {
        Name = "S",
        Settings = new SocketSessionSettings { Kind = kind },
        PresetMessages = [.. presets],
    };

    /// <summary>可注入接收数据的会话桩</summary>
    private sealed class StubSocketSession(SocketSessionKind kind) : ISocketSession
    {
        public SocketSessionKind Kind => kind;

        public bool IsRunning { get; private set; }

        public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

#pragma warning disable CS0067
        public event EventHandler<SocketStateChangedEventArgs>? StateChanged;
#pragma warning restore CS0067

        public List<(byte[] Data, string? TargetId)> SentFrames { get; } = [];

        public void RaiseReceived(string? clientId, string remote, byte[] data)
            => DataReceived?.Invoke(this, new SocketDataReceivedEventArgs { ClientId = clientId, RemoteEndPoint = remote, Data = data });

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            IsRunning = true;
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            IsRunning = false;
            return Task.CompletedTask;
        }

        public Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default)
        {
            SentFrames.Add((data, targetId));
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class StubSocketSessionFactory : ISocketSessionFactory
    {
        public StubSocketSession Session { get; } = new(SocketSessionKind.TcpServer);

        public ISocketSession Create(SocketSessionKind kind, SocketSessionSettings settings) => Session;
    }
}