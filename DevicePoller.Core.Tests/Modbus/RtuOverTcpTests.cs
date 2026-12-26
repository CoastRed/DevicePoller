using System.Net;
using System.Net.Sockets;
using System.Text;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Plc;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

/// <summary>RTU over TCP：收发 RTU 帧、按地址端口共享通道、配置持久化与界面选项</summary>
public sealed class RtuOverTcpTests
{
    private static ModbusConnectionSettings Settings(int port, int timeout = 2000) => new()
    {
        Transport = ModbusTransport.RtuOverTcp,
        Host = IPAddress.Loopback.ToString(),
        Port = port,
        TimeoutMilliseconds = timeout,
    };

    private static IProtocolClient Connect(ModbusConnectionSettings settings)
    {
        var client = new ModbusProtocolClientFactory(NullLoggerFactory.Instance).Create(settings);
        client.Connect();
        return client;
    }

    [Fact]
    public void 读写走RTU帧_分包回复能组帧()
    {
        using var slave = new RtuOverTcpSlave();
        using var client = Connect(Settings(slave.Port));

        var values = client.ReadHoldingRegisters(1, 2, 2);
        client.WriteSingleRegister(1, 5, 0x00FF);

        Assert.Equal([(ushort)0x1202, (ushort)0x1203], values);
        Assert.Equal(RtuOverTcpSlave.WithCrc(0x01, 0x03, 0x00, 0x02, 0x00, 0x02), slave.Requests[0]);
        Assert.Equal(RtuOverTcpSlave.WithCrc(0x01, 0x06, 0x00, 0x05, 0x00, 0xFF), slave.Requests[1]);
    }

    [Fact]
    public void 从站无响应按超时归类()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var transport = new ModbusProtocolClient(Settings(((IPEndPoint)listener.LocalEndpoint).Port, 300));
            transport.Connect();

            var error = Assert.ThrowsAny<Exception>(() => transport.ReadHoldingRegisters(1, 0, 1));

            Assert.Equal(CommunicationFailureKind.Timeout, CommunicationFailure.Classify(error));
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void 同一地址端口共享一个通道_不同端口各自独立()
    {
        var transports = new List<StubProtocolClient>();
        var factory = new ModbusProtocolClientFactory(NullLoggerFactory.Instance, createTransport: _ =>
        {
            var transport = new StubProtocolClient { IsConnectedValue = false };
            transports.Add(transport);
            return transport;
        });

        factory.Create(Settings(4001), "A").Connect();
        factory.Create(Settings(4001), "B").Connect();
        factory.Create(Settings(4002), "C").Connect();

        Assert.Equal(2, transports.Count);
    }

    [Fact]
    public void 工程往返保留传输类型_仅含新类型时提高结构版本()
    {
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "网关", Settings = Settings(4001) }],
        };
        using var stream = new MemoryStream();
        PollerProjectStore.Write(project, stream);
        var json = Encoding.UTF8.GetString(stream.ToArray());
        stream.Position = 0;

        Assert.True(PollerProjectStore.TryRead(stream, out var loaded, out _));
        Assert.Equal(ModbusTransport.RtuOverTcp, Assert.Single(loaded.Connections).Settings.Transport);
        Assert.Contains("\"SchemaVersion\": 6", json);

        // 不含新类型的工程仍可被上一版本导入
        loaded.Connections[0].Settings = new ModbusConnectionSettings();
        using var downgraded = new MemoryStream();
        PollerProjectStore.Write(loaded, downgraded);
        Assert.Contains("\"SchemaVersion\": 5", Encoding.UTF8.GetString(downgraded.ToArray()));
    }

    [Fact]
    public void 对话框与模拟器的传输选项()
    {
        var dialog = new ConnectionDialogViewModel("连接 1", []) { TransportDisplay = ModbusTransportDisplay.RtuOverTcp };
        dialog.Port = "4001";
        dialog.ConfirmCommand.Execute(null);

        Assert.True(dialog.UsesNetwork);
        Assert.False(dialog.IsRtu);
        Assert.Equal(ModbusTransport.RtuOverTcp, dialog.Result!.Settings.Transport);
        Assert.Equal(
            Enum.GetValues<ModbusTransport>(),
            ModbusTransportDisplay.All.Select(ModbusTransportDisplay.ToTransport));
        Assert.All(Enum.GetValues<ModbusTransport>(), transport
            => Assert.Equal(transport, ModbusTransportDisplay.ToTransport(ModbusTransportDisplay.From(transport))));
        // 模拟器没有 RTU over TCP 从站
        Assert.Equal([ModbusTransportDisplay.Tcp, ModbusTransportDisplay.Rtu], PlcSimulatorViewModel.ProtocolDisplayOptions);
    }
}
