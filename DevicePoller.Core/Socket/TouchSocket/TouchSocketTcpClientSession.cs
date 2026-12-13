using global::TouchSocket.Core;
using global::TouchSocket.Sockets;

namespace DevicePoller.Core.Socket.TouchSocket;

/// <summary>基于 TouchSocket 的 TCP 客户端调试会话（连接远端服务器）</summary>
internal sealed class TouchSocketTcpClientSession : ISocketSession
{
    #region 字段与构造

    private readonly TcpClient _client = new();
    private readonly SocketSessionSettings _settings;
    private volatile bool _running;

    public TouchSocketTcpClientSession(SocketSessionSettings settings)
    {
        _settings = settings;
    }

    #endregion

    #region 会话信息与事件

    /// <summary>会话类型为 TCP 客户端</summary>
    public SocketSessionKind Kind => SocketSessionKind.TcpClient;

    /// <summary>是否已连接远端服务器</summary>
    public bool IsRunning => _running && _client.Online;

    /// <summary>接收数据事件</summary>
    public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

    /// <summary>连接状态变化事件</summary>
    public event EventHandler<SocketStateChangedEventArgs>? StateChanged;

    #endregion

    #region 连接管理

    /// <summary>连接远端服务器并订阅收发事件</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_running)
        {
            return;
        }

        var remote = $"{_settings.Host}:{_settings.Port}";
        _client.Received = OnReceived;
        _client.Connected = (_, _) =>
        {
            _running = true;
            StateChanged?.Invoke(this, new SocketStateChangedEventArgs { IsConnected = true, Message = remote });
            return Task.CompletedTask;
        };
        _client.Closed = (_, _) =>
        {
            _running = false;
            StateChanged?.Invoke(this, new SocketStateChangedEventArgs { IsConnected = false, Message = remote });
            return Task.CompletedTask;
        };
        await _client.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost($"tcp://{remote}")).ConfigureAwait(false);
        await _client.ConnectAsync(cancellationToken).ConfigureAwait(false);
        _running = true;
    }

    /// <summary>断开远端连接</summary>
    public async Task StopAsync()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        await _client.CloseAsync("用户手动断开", CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>向远端服务器发送数据</summary>
    public async Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default)
    {
        if (!_running || data.Length == 0)
        {
            return;
        }

        await _client.SendAsync(data, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>释放底层客户端资源</summary>
    public async ValueTask DisposeAsync()
    {
        if (_running)
        {
            await StopAsync().ConfigureAwait(false);
        }

        _client.Dispose();
    }

    #endregion

    #region 私有辅助

    /// <summary>数据到达事件转发（复制内存后抛出）</summary>
    private Task OnReceived(ITcpClient client, ReceivedDataEventArgs e)
    {
        DataReceived?.Invoke(this, new SocketDataReceivedEventArgs
        {
            RemoteEndPoint = client.RemoteEndPoint?.ToString() ?? string.Empty,
            Data = e.Memory.ToArray(),
        });
        return Task.CompletedTask;
    }

    #endregion
}