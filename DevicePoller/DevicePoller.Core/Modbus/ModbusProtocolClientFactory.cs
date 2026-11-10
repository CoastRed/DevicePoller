using DevicePoller.Core.Abstractions;

namespace DevicePoller.Core.Modbus;

/// <summary>Modbus 客户端工厂</summary>
public sealed class ModbusProtocolClientFactory : IProtocolClientFactory
{
    public IProtocolClient Create(ModbusConnectionSettings settings)
        => new ModbusProtocolClient(settings);
}
