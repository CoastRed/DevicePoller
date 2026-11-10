using DevicePoller.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Modbus;

/// <summary>Modbus 客户端工厂：创建带通讯日志装饰的客户端</summary>
public sealed class ModbusProtocolClientFactory : IProtocolClientFactory
{
    private readonly ILoggerFactory loggerFactory;
    private readonly bool hexEnabled;

    public ModbusProtocolClientFactory(ILoggerFactory loggerFactory, bool hexEnabled = false)
    {
        this.loggerFactory = loggerFactory;
        this.hexEnabled = hexEnabled;
    }

    public IProtocolClient Create(ModbusConnectionSettings settings)
        => new LoggingProtocolClient(
            new ModbusProtocolClient(settings),
            loggerFactory.CreateLogger("DevicePoller.Modbus"),
            hexEnabled);
}
