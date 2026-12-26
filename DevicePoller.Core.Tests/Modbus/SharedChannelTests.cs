using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

/// <summary>同一串口的多个连接共享一个传输：只打开一次、按引用关闭、请求串行、超时各自生效</summary>
public sealed class SharedChannelTests
{
    private readonly List<StubProtocolClient> _transports = [];
    private readonly ModbusProtocolClientFactory _factory;

    public SharedChannelTests()
    {
        _factory = new ModbusProtocolClientFactory(NullLoggerFactory.Instance, createTransport: _ =>
        {
            var transport = new StubProtocolClient { IsConnectedValue = false };
            _transports.Add(transport);
            return transport;
        });
    }

    private IProtocolClient Create(string name, string port = "COM3", int baudRate = 9600, int timeout = 1000)
        => _factory.Create(new ModbusConnectionSettings
        {
            Transport = ModbusTransport.Rtu,
            PortName = port,
            BaudRate = baudRate,
            TimeoutMilliseconds = timeout,
        }, name);

    [Fact]
    public void 同一串口只打开一次_全部归还后关闭()
    {
        var first = Create("A");
        var second = Create("B");
        first.Connect();
        second.Connect();

        var transport = Assert.Single(_transports);
        Assert.Equal(1, transport.ConnectCount);

        first.Dispose();
        Assert.Equal(0, transport.DisposeCount);
        second.ReadHoldingRegisters(2, 0, 1);

        second.Dispose();
        Assert.Equal(1, transport.DisposeCount);
    }

    [Fact]
    public void 不同串口与TCP连接各用各的传输()
    {
        Create("A").Connect();
        Create("B", port: "COM4").Connect();
        _factory.Create(new ModbusConnectionSettings(), "C").Connect();
        _factory.Create(new ModbusConnectionSettings(), "D").Connect();

        Assert.Equal(4, _transports.Count);
    }

    [Fact]
    public void 串口参数冲突_拒绝打开并指明占用连接()
    {
        Create("一号表").Connect();

        var error = Assert.Throws<InvalidOperationException>(() => Create("二号表", baudRate: 19200).Connect());

        Assert.Contains("一号表", error.Message);
    }

    [Fact]
    public void 请求按各自连接的超时执行()
    {
        var first = Create("A", timeout: 300);
        var second = Create("B", timeout: 2000);
        first.Connect();
        second.Connect();
        var transport = _transports[0];
        transport.Timeouts.Clear();

        first.ReadHoldingRegisters(1, 0, 1);
        second.ReadHoldingRegisters(2, 0, 1);

        Assert.Equal([300, 2000], transport.Timeouts);
    }

    [Fact]
    public void 一方超时复位传输后_另一方仍可读()
    {
        var first = Create("A");
        var second = Create("B");
        first.Connect();
        second.Connect();
        var transport = _transports[0];
        transport.FailReadHoldingTimes = 2;
        transport.ReadHoldingException = new TimeoutException();

        Assert.Throws<TimeoutException>(() => first.ReadHoldingRegisters(1, 0, 1));
        second.ReadHoldingRegisters(2, 0, 1);

        Assert.True(transport.DisconnectCount >= 1, "超时后应复位传输");
        Assert.True(transport.IsConnected);
        Assert.Equal(0, transport.DisposeCount);
    }

    [Fact]
    public void 两个连接并发请求在通道上串行()
    {
        var first = Create("A");
        var second = Create("B");
        first.Connect();
        second.Connect();
        _transports[0].OperationDelayMilliseconds = 20;

        Parallel.For(0, 8, i => (i % 2 == 0 ? first : second).ReadHoldingRegisters(1, 0, 1));

        Assert.Equal(8, _transports[0].TotalOperations);
        Assert.Equal(1, _transports[0].MaxConcurrent);
    }
}
