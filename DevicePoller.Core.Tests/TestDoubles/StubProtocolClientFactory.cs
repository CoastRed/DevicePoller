using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>协议客户端桩工厂：每次创建独立实例，客户端之间互不共享状态</summary>
public sealed class StubProtocolClientFactory : IProtocolClientFactory
{
    public IProtocolClient Create(ModbusConnectionSettings settings, string? connectionName = null)
        => new StubProtocolClient();
}