using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Abstractions;
using FluentModbus;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// 基于 FluentModbus 的 IProtocolClient 实现
/// 对外只暴露 Core 自有类型，FluentModbus 类型全部隔离在本类内部
/// </summary>
public sealed class ModbusProtocolClient : IProtocolClient
{
    private readonly ModbusConnectionSettings settings;
    private ModbusClient? client;

    public ModbusProtocolClient(ModbusConnectionSettings settings)
    {
        this.settings = settings;
    }

    public bool IsConnected => client?.IsConnected ?? false;

    public void Connect()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (IsConnected)
        {
            return;
        }

        client = settings.Transport switch
        {
            ModbusTransport.Tcp => CreateTcpClient(),
            ModbusTransport.Rtu => CreateRtuClient(),
            _ => throw new ArgumentOutOfRangeException(nameof(settings), settings.Transport, "未知传输类型"),
        };
    }

    // FluentModbus 断开方式按传输类型不同：TCP 为 Disconnect，RTU 为 Close
    public void Disconnect()
    {
        switch (client)
        {
            case ModbusTcpClient tcpClient:
                tcpClient.Disconnect();
                tcpClient.Dispose();
                break;
            case ModbusRtuClient rtuClient:
                rtuClient.Close();
                rtuClient.Dispose();
                break;
        }

        client = null;
    }

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => UnpackCoilBytes(UseClient().ReadCoils(slaveId, start, count), count);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => UnpackCoilBytes(UseClient().ReadDiscreteInputs(slaveId, start, count), count);

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count)
        => UseClient().ReadHoldingRegisters<ushort>(slaveId, start, count).ToArray();

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count)
        => UseClient().ReadInputRegisters<ushort>(slaveId, start, count).ToArray();

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => UseClient().WriteSingleCoil(slaveId, start, value);

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => UseClient().WriteMultipleCoils(slaveId, start, values);

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => UseClient().WriteSingleRegister(slaveId, start, value);

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values)
        => UseClient().WriteMultipleRegisters(slaveId, start, values);

    public void Dispose()
    {
        Disconnect();
        disposed = true;
    }

    private bool disposed;

    // FluentModbus 线圈读取返回位打包字节（Modbus 协议 LSB 在前），解包为布尔数组
    private static bool[] UnpackCoilBytes(Span<byte> packedBytes, ushort count)
    {
        var result = new bool[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = (packedBytes[i / 8] & (1 << (i % 8))) != 0;
        }

        return result;
    }

    private ModbusClient UseClient()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (client is null || !client.IsConnected)
        {
            throw new InvalidOperationException("未建立连接，请先调用 Connect");
        }

        return client;
    }

    private ModbusClient CreateTcpClient()
    {
        var endPoint = ResolveEndPoint(settings.Host, settings.Port);
        var tcpClient = new ModbusTcpClient
        {
            ReadTimeout = settings.TimeoutMilliseconds,
            WriteTimeout = settings.TimeoutMilliseconds,
        };
        tcpClient.Connect(endPoint);
        return tcpClient;
    }

    // FluentModbus 仅支持 IP 端点连接，主机名需先解析为 IP 地址
    private static IPEndPoint ResolveEndPoint(string host, int port)
    {
        if (IPAddress.TryParse(host, out var address))
        {
            return new IPEndPoint(address, port);
        }

        var addresses = Dns.GetHostAddresses(host);
        var ip = Array.Find(addresses, a => a.AddressFamily == AddressFamily.InterNetwork)
                 ?? Array.Find(addresses, a => a.AddressFamily == AddressFamily.InterNetworkV6)
                 ?? throw new InvalidOperationException($"无法解析主机：{host}");
        return new IPEndPoint(ip, port);
    }

    private ModbusClient CreateRtuClient()
    {
        var rtuClient = new ModbusRtuClient
        {
            BaudRate = settings.BaudRate,
            Parity = MapParity(settings.Parity),
            StopBits = MapStopBits(settings.StopBits),
            ReadTimeout = settings.TimeoutMilliseconds,
            WriteTimeout = settings.TimeoutMilliseconds,
        };
        rtuClient.Connect(settings.PortName);
        return rtuClient;
    }

    private static Parity MapParity(SerialParity parity) => parity switch
    {
        SerialParity.None => Parity.None,
        SerialParity.Even => Parity.Even,
        SerialParity.Odd => Parity.Odd,
        _ => throw new ArgumentOutOfRangeException(nameof(parity), parity, "未知校验位"),
    };

    private static StopBits MapStopBits(SerialStopBits stopBits) => stopBits switch
    {
        SerialStopBits.One => StopBits.One,
        SerialStopBits.Two => StopBits.Two,
        _ => throw new ArgumentOutOfRangeException(nameof(stopBits), stopBits, "未知停止位"),
    };
}
