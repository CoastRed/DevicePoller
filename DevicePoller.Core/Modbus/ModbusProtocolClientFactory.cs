using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Modbus;

/// <summary>Modbus 客户端工厂：弹性装饰在外层（串行化与自动重连），日志在内层（重连尝试均留痕）</summary>
public sealed class ModbusProtocolClientFactory : IProtocolClientFactory
{
    #region 字段与构造

    private readonly ILoggerFactory _loggerFactory;
    private readonly bool _hexEnabled;

    public ModbusProtocolClientFactory(ILoggerFactory loggerFactory, bool hexEnabled = false)
    {
        _loggerFactory = loggerFactory;
        _hexEnabled = hexEnabled;
    }

    #endregion

    #region 客户端创建

    public IProtocolClient Create(ModbusConnectionSettings settings, string? connectionName = null)
    {
        var logger = _loggerFactory.CreateLogger("DevicePoller.Modbus");
        var transport = new WordOrderProtocolClient(new ModbusProtocolClient(settings), settings.RegisterWordOrder);
        return new ResilientProtocolClient(
            new LoggingProtocolClient(transport, logger, _hexEnabled, connectionName),
            logger,
            connectionName);
    }

    #endregion
}
