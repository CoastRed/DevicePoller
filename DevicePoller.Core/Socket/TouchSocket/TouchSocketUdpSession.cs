using System.Net;
using global::TouchSocket.Core;
using global::TouchSocket.Sockets;

namespace DevicePoller.Core.Socket.TouchSocket;

/// <summary>基于 TouchSocket 的 UDP 调试会话（绑定本机端口，向固定目标发送数据报）</summary>
internal sealed class TouchSocketUdpSession : ISocketSession
{
    #region 字段与构造

    private readonly UdpSession _udp = new();
    private readonly SocketSessionSettings _settings;
    private volatile bool _running;

    public TouchSocketUdpSession(SocketSessionSettings settings)
    {
        _settings = settings;
    }

    #endregion

    #region 会话信息与事件

    /// <summary>会话类型为 UDP</summary>
    public SocketSessionKind Kind => SocketSessionKind.Udp;

    /// <summary>端口是否已绑定</summary>
    public bool IsRunning => _running;

    /// <summary>接收数据事件</summary>
    public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

    /// <summary>状态变化事件（UDP 以启动/停止表示）</summary>
    public event EventHandler<SocketStateChangedEventArgs>? StateChanged;

    #endregion

    #region 连接管理

    /// <summary>绑定本机端口并订阅接收事件</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_running)
        {
            return;
        }

        _udp.Received = OnReceived;
        var bindHost = _settings.UdpBindHost;
        await _udp.SetupAsync(new TouchSocketConfig()
            .SetBindIPHost($"{bindHost}:{_settings.LocalPort}")).ConfigureAwait(false);
        await _udp.StartAsync(cancellationToken).ConfigureAwait(false);
        _running = true;
        StateChanged?.Invoke(this, new SocketStateChangedEventArgs
        {
            IsConnected = true,
            Message = $"{bindHost}:{_settings.LocalPort}",
        });
    }

    /// <summary>解除本机端口绑定</summary>
    public async Task StopAsync()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        await _udp.StopAsync(CancellationToken.None).ConfigureAwait(false);
        StateChanged?.Invoke(this, new SocketStateChangedEventArgs { IsConnected = false, Message = string.Empty });
    }

    /// <summary>向配置的目标地址发送数据报</summary>
    public async Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default)
    {
        if (!_running || data.Length == 0)
        {
            return;
        }

        var target = new IPEndPoint(IPAddress.Parse(_settings.RemoteHost), _settings.RemotePort);
        await _udp.SendAsync(target, data, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>释放底层会话资源</summary>
    public async ValueTask DisposeAsync()
    {
        if (_running)
        {
            await StopAsync().ConfigureAwait(false);
        }

        _udp.Dispose();
    }

    #endregion

    #region 私有辅助

    /// <summary>数据报到达事件转发（复制内存后抛出）</summary>
    private Task OnReceived(IUdpSession session, UdpReceivedDataEventArgs e)
    {
        DataReceived?.Invoke(this, new SocketDataReceivedEventArgs
        {
            RemoteEndPoint = e.EndPoint?.ToString() ?? string.Empty,
            Data = e.Memory.ToArray(),
        });
        return Task.CompletedTask;
    }

    #endregion
}