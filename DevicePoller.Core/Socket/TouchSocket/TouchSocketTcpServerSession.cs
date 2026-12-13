using global::TouchSocket.Core;
using global::TouchSocket.Sockets;

namespace DevicePoller.Core.Socket.TouchSocket;

/// <summary>基于 TouchSocket 的 TCP 服务端调试会话（监听端口，支持多客户端）</summary>
internal sealed class TouchSocketTcpServerSession : ISocketSession
{
    #region 字段与构造

    private readonly TcpService _service = new();
    private readonly SocketSessionSettings _settings;
    private volatile bool _running;

    public TouchSocketTcpServerSession(SocketSessionSettings settings)
    {
        _settings = settings;
    }

    #endregion

    #region 会话信息与事件

    /// <summary>会话类型为 TCP 服务端</summary>
    public SocketSessionKind Kind => SocketSessionKind.TcpServer;

    /// <summary>会话是否正在监听</summary>
    public bool IsRunning => _running;

    /// <summary>接收数据事件</summary>
    public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

    /// <summary>连接状态变化事件</summary>
    public event EventHandler<SocketStateChangedEventArgs>? StateChanged;

    #endregion

    #region 连接管理

    /// <summary>启动监听并订阅客户端连接事件</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_running)
        {
            return;
        }

        _service.Received = OnClientReceived;
        _service.Connected = OnClientConnected;
        _service.Closed = OnClientClosed;
        await _service.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts($"{_settings.Host}:{_settings.Port}")).ConfigureAwait(false);
        await _service.StartAsync(cancellationToken).ConfigureAwait(false);
        _running = true;
        StateChanged?.Invoke(this, new SocketStateChangedEventArgs { IsConnected = true, Message = $"{_settings.Host}:{_settings.Port}" });
    }

    /// <summary>停止监听并断开全部客户端</summary>
    public async Task StopAsync()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        await _service.StopAsync(CancellationToken.None).ConfigureAwait(false);
        StateChanged?.Invoke(this, new SocketStateChangedEventArgs { IsConnected = false, Message = string.Empty });
    }

    /// <summary>发送数据；targetId 为 null 时向全部客户端广播</summary>
    public async Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default)
    {
        if (!_running || data.Length == 0)
        {
            return;
        }

        var clients = _service.Clients.ToArray();
        foreach (var client in clients)
        {
            if (targetId is null || client.Id == targetId)
            {
                await client.SendAsync(data, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>释放底层服务资源</summary>
    public async ValueTask DisposeAsync()
    {
        if (_running)
        {
            await StopAsync().ConfigureAwait(false);
        }

        _service.Dispose();
    }

    #endregion

    #region 私有辅助

    /// <summary>客户端连接事件转发</summary>
    private Task OnClientConnected(TcpSessionClient client, ConnectedEventArgs e)
    {
        StateChanged?.Invoke(this, new SocketStateChangedEventArgs
        {
            IsConnected = true,
            Message = client.RemoteEndPoint?.ToString() ?? client.IP,
            ClientId = client.Id,
        });
        return Task.CompletedTask;
    }

    /// <summary>客户端断开事件转发</summary>
    private Task OnClientClosed(TcpSessionClient client, ClosedEventArgs e)
    {
        StateChanged?.Invoke(this, new SocketStateChangedEventArgs
        {
            IsConnected = false,
            Message = client.RemoteEndPoint?.ToString() ?? client.IP,
            ClientId = client.Id,
        });
        return Task.CompletedTask;
    }

    /// <summary>客户端数据到达事件转发（复制内存后抛出）</summary>
    private Task OnClientReceived(TcpSessionClient client, ReceivedDataEventArgs e)
    {
        DataReceived?.Invoke(this, new SocketDataReceivedEventArgs
        {
            RemoteEndPoint = client.RemoteEndPoint?.ToString() ?? client.IP,
            Data = e.Memory.ToArray(),
            ClientId = client.Id,
        });
        return Task.CompletedTask;
    }

    #endregion
}