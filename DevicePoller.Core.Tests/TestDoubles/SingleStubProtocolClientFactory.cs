using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>协议客户端桩工厂：全部调用共享同一实例，便于断言连接与写入计数</summary>
internal sealed class SingleStubProtocolClientFactory : IProtocolClientFactory
{
    public StubProtocolClient Client { get; } = new();

    public IProtocolClient Create(ModbusConnectionSettings settings, string? connectionName = null)
        => Client;
}