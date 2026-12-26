using DevicePoller.Core.Abstractions;

namespace DevicePoller.Core.Modbus;

/// <summary>按端点共享传输通道：同一串口（或 RTU over TCP 的同一地址端口）只打开一次，按引用计数关闭</summary>
public sealed class SharedChannelRegistry
{
    #region 字段

    private readonly object _sync = new();

    private readonly Dictionary<string, Channel> _channels =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    #endregion

    #region 租用与归还

    /// <summary>取得端点通道；串口参数与现有使用者不一致时抛出 InvalidOperationException</summary>
    public Channel Acquire(ModbusConnectionSettings settings, string holder, Func<ModbusConnectionSettings, IProtocolClient> createTransport)
    {
        var key = settings.Transport == ModbusTransport.Rtu
            ? settings.PortName.Trim()
            : $"{settings.Host.Trim()}:{settings.Port}";
        lock (_sync)
        {
            if (!_channels.TryGetValue(key, out var channel))
            {
                channel = new Channel(key, settings, createTransport(settings));
                _channels.Add(key, channel);
            }
            else if (!channel.HasSameSerialParameters(settings))
            {
                throw new InvalidOperationException($"串口 {key} 已由连接「{string.Join("、", channel.Holders)}」以不同的波特率、校验位或停止位打开");
            }

            channel.Holders.Add(holder);
            return channel;
        }
    }

    /// <summary>归还通道，最后一个使用者归还时关闭传输</summary>
    public void Release(Channel channel, string holder)
    {
        lock (_sync)
        {
            channel.Holders.Remove(holder);
            if (channel.Holders.Count == 0)
            {
                _channels.Remove(channel.Key);
                // 在锁内关闭，避免并发的租用在端口释放前重新打开
                channel.Transport.Dispose();
            }
        }
    }

    #endregion

    /// <summary>一个被共享的传输通道</summary>
    public sealed class Channel(string key, ModbusConnectionSettings settings, IProtocolClient transport)
    {
        public string Key { get; } = key;

        public IProtocolClient Transport { get; } = transport;

        /// <summary>串行化通道上的全部请求</summary>
        public SemaphoreSlim Gate { get; } = new(1, 1);

        internal List<string> Holders { get; } = [];

        internal bool HasSameSerialParameters(ModbusConnectionSettings other)
            => other.BaudRate == settings.BaudRate && other.Parity == settings.Parity && other.StopBits == settings.StopBits;
    }
}
