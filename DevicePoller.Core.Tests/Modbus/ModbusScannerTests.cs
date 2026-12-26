using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.Core.Tests.TestDoubles;
using FluentModbus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ModbusFunctionCode = DevicePoller.Core.Modbus.ModbusFunctionCode;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class ModbusScannerTests
{
    private const ModbusFunctionCode Holding = ModbusFunctionCode.ReadHoldingRegisters;

    private readonly ModbusProtocolClientFactory _factory = new(NullLoggerFactory.Instance);

    [Fact]
    public async Task 扫描内置模拟器_发现响应范围内的从站()
    {
        var port = GetFreePort();
        using var simulator = new SimulatedPlcServer();
        simulator.StartTcp(port, "127.0.0.1", maxResponsiveUnitId: 3);
        using var client = _factory.CreateProbe(Settings(port));

        var online = new List<byte>();
        await foreach (var step in new ModbusScanner(client).ScanSlavesAsync(1, 6, Holding))
        {
            if (step.IsOnline)
            {
                online.Add(step.SlaveId);
            }
        }

        Assert.Equal([1, 2, 3], online);
    }

    [Theory]
    [InlineData(ModbusExceptionCode.IllegalDataAddress, true)]
    [InlineData(ModbusExceptionCode.GatewayPathUnavailable, false)]
    [InlineData(ModbusExceptionCode.GatewayTargetDeviceFailedToRespond, false)]
    public async Task 异常应答_在线_网关报告目标缺失除外(ModbusExceptionCode code, bool online)
    {
        using var server = StartServer(out var port, (_, _) => code);
        using var client = _factory.CreateProbe(Settings(port));

        var step = await FirstAsync(new ModbusScanner(client).ScanSlavesAsync(1, 1, Holding));

        Assert.Equal(online, step.IsOnline);
    }

    [Fact]
    public async Task 超时_判为无设备且只请求一次_随后重建连接()
    {
        var stub = new StubProtocolClient { IsConnectedValue = false, FailReadHoldingTimes = 1, ReadHoldingException = new TimeoutException() };

        var steps = new List<SlaveScanStep>();
        await foreach (var step in new ModbusScanner(stub).ScanSlavesAsync(1, 2, Holding))
        {
            steps.Add(step);
        }

        Assert.Equal([false, true], steps.Select(s => s.IsOnline));
        Assert.Equal(2, stub.TotalOperations);
        Assert.Equal(2, stub.ConnectCount);
        Assert.Equal(1, stub.DisconnectCount);
    }

    [Fact]
    public async Task 地址扫描_失败块二分_列出可读区间()
    {
        // 只有 [10,19] 与 [130,139] 可读
        using var server = StartServer(out var port, (address, quantity) =>
            (address >= 10 && address + quantity <= 20) || (address >= 130 && address + quantity <= 140)
                ? ModbusExceptionCode.OK
                : ModbusExceptionCode.IllegalDataAddress);
        using var client = _factory.CreateProbe(Settings(port));

        var readable = new List<int>();
        var resolved = 0;
        await foreach (var step in new ModbusScanner(client).ScanAddressesAsync(1, Holding, 0, 199))
        {
            Assert.Equal(resolved, step.Start);
            resolved += step.Count;
            if (step.IsReadable)
            {
                readable.AddRange(Enumerable.Range(step.Start, step.Count));
            }
        }

        Assert.Equal(200, resolved);
        Assert.Equal([.. Enumerable.Range(10, 10), .. Enumerable.Range(130, 10)], readable);
    }

    [Fact]
    public async Task 地址扫描_功能码不支持时中止()
    {
        using var server = StartServer(out var port, (_, _) => ModbusExceptionCode.IllegalFunction);
        using var client = _factory.CreateProbe(Settings(port));

        var error = await Assert.ThrowsAsync<ScanAbortedException>(
            () => FirstAsync(new ModbusScanner(client).ScanAddressesAsync(1, Holding, 0, 10)));

        Assert.Equal("Scan_IllegalFunction", error.ReasonKey);
    }

    [Fact]
    public async Task 地址扫描_从站无应答时重试一次后中止()
    {
        var stub = new StubProtocolClient { FailReadHoldingTimes = 5, ReadHoldingException = new TimeoutException() };

        var error = await Assert.ThrowsAsync<ScanAbortedException>(
            () => FirstAsync(new ModbusScanner(stub).ScanAddressesAsync(1, Holding, 0, 999)));

        Assert.Equal("Scan_NoResponse", error.ReasonKey);
        Assert.Equal(2, stub.TotalOperations);
    }

    [Fact]
    public async Task 取消后不再发请求()
    {
        var stub = new StubProtocolClient();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new ModbusScanner(stub).ScanSlavesAsync(1, 247, Holding, cancellation.Token))
            {
                cancellation.Cancel();
            }
        });

        Assert.Equal(1, stub.TotalOperations);
    }

    private static async Task<T> FirstAsync<T>(IAsyncEnumerable<T> source)
    {
        await foreach (var item in source)
        {
            return item;
        }

        throw new InvalidOperationException("没有结果");
    }

    private static ModbusConnectionSettings Settings(int port)
        => new() { Transport = ModbusTransport.Tcp, Host = "127.0.0.1", Port = port, TimeoutMilliseconds = 200 };

    private static ModbusTcpServer StartServer(out int port, Func<int, int, ModbusExceptionCode> validate)
    {
        port = GetFreePort();
        var server = new ModbusTcpServer { RequestValidator = (_, _, address, quantity) => validate(address, quantity) };
        server.AddUnit(1);
        server.Start(new IPEndPoint(IPAddress.Loopback, port));
        return server;
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
