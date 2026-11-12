using DevicePoller.Core.Client;
using DevicePoller.Core.Modbus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class ModbusProtocolClientFactoryTests
{
    [Fact]
    public void Create_返回弹性包装的Modbus客户端实例()
    {
        var factory = new ModbusProtocolClientFactory(NullLoggerFactory.Instance);

        using var client = factory.Create(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });

        Assert.IsType<ResilientProtocolClient>(client);
        Assert.False(client.IsConnected);
    }
}
