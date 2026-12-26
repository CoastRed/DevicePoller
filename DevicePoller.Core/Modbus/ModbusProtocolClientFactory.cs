using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// Modbus 客户端工厂：自外向内为弹性（串行化与自动重连）→ 日志（重连尝试均留痕）→ 字序 → 传输；
/// RTU 经共享通道注册表复用同一串口
/// </summary>
public sealed class ModbusProtocolClientFactory : IProtocolClientFactory
{
    #region 字段与构造

    private readonly ILoggerFactory _loggerFactory;
    private readonly bool _hexEnabled;
    private readonly Func<ModbusConnectionSettings, IProtocolClient> _createTransport;
    private readonly SharedChannelRegistry _channels = new();

    /// <summary>createTransport 仅供测试替换底层传输</summary>
    public ModbusProtocolClientFactory(
        ILoggerFactory loggerFactory,
        bool hexEnabled = false,
        Func<ModbusConnectionSettings, IProtocolClient>? createTransport = null)
    {
        _loggerFactory = loggerFactory;
        _hexEnabled = hexEnabled;
        _createTransport = createTransport ?? (static settings => new ModbusProtocolClient(settings));
    }

    #endregion

    #region 客户端创建

    public IProtocolClient Create(ModbusConnectionSettings settings, string? connectionName = null)
    {
        var logger = _loggerFactory.CreateLogger("DevicePoller.Modbus");
        var channel = settings.Transport == ModbusTransport.Rtu
            ? new ChannelLeaseClient(_channels, settings, connectionName ?? string.Empty, _createTransport)
            : _createTransport(settings);
        var transport = new WordOrderProtocolClient(channel, settings.RegisterWordOrder);
        return new ResilientProtocolClient(
            new LoggingProtocolClient(transport, logger, _hexEnabled, connectionName),
            logger,
            connectionName);
    }

    #endregion
}
