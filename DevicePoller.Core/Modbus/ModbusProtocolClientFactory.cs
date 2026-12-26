using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// Modbus 客户端工厂：自外向内为弹性（串行化与自动重连）→ 日志（重连尝试均留痕）→ 字序 → 传输；
/// RTU 与 RTU over TCP 经共享通道注册表复用同一端点（总线上一次只能有一个请求）
/// </summary>
public sealed class ModbusProtocolClientFactory : IProtocolClientFactory
{
    #region 字段与构造

    private readonly ILoggerFactory _loggerFactory;
    private readonly bool _hexEnabled;
    private readonly Func<ModbusConnectionSettings, IProtocolClient> _createTransport;
    private readonly SharedChannelRegistry _channels = new();

    private readonly CommunicationTraceHub? _traceHub;

    /// <summary>createTransport 仅供测试替换底层传输</summary>
    public ModbusProtocolClientFactory(
        ILoggerFactory loggerFactory,
        bool hexEnabled = false,
        Func<ModbusConnectionSettings, IProtocolClient>? createTransport = null,
        CommunicationTraceHub? traceHub = null)
    {
        _traceHub = traceHub;
        _loggerFactory = loggerFactory;
        _hexEnabled = hexEnabled;
        _createTransport = createTransport ?? (static settings => new ModbusProtocolClient(settings));
    }

    #endregion

    #region 客户端创建

    public IProtocolClient Create(ModbusConnectionSettings settings, string? connectionName = null)
    {
        var logger = _loggerFactory.CreateLogger("DevicePoller.Modbus");
        var transport = new WordOrderProtocolClient(CreateProbe(settings, connectionName), settings.RegisterWordOrder);
        return new ResilientProtocolClient(
            new LoggingProtocolClient(transport, logger, _hexEnabled, connectionName, _traceHub),
            logger,
            connectionName);
    }

    // 扫描大量空从站时，重试与失败日志只会拖慢速度并刷屏；串口端点仍走共享通道
    public IProtocolClient CreateProbe(ModbusConnectionSettings settings, string? connectionName = null)
        => settings.Transport is ModbusTransport.Rtu or ModbusTransport.RtuOverTcp
            ? new ChannelLeaseClient(_channels, settings, connectionName ?? string.Empty, _createTransport)
            : _createTransport(settings);

    #endregion
}
