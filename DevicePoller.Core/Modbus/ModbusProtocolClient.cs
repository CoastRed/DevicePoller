using DevicePoller.Core.Abstractions;
using FluentModbus;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// 基于 FluentModbus 的 IProtocolClient 实现
/// 对外只暴露 Core 自有类型，FluentModbus 类型全部隔离在本类内部
/// </summary>
public sealed class ModbusProtocolClient : IProtocolClient
{
    #region 字段与生命周期

    private readonly ModbusConnectionSettings _settings;
    private ModbusClient? _client;
    private bool _disposed;

    public ModbusProtocolClient(ModbusConnectionSettings settings)
    {
        _settings = settings;
    }

    public void Dispose()
    {
        Disconnect();
        _disposed = true;
    }

    #endregion

    #region 连接管理

    public bool IsConnected => _client?.IsConnected ?? false;

    public void Connect()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsConnected)
        {
            return;
        }

        _client = _settings.Transport switch
        {
            ModbusTransport.Tcp => CreateTcpClient(),
            ModbusTransport.Rtu => CreateRtuClient(),
            _ => throw new ArgumentOutOfRangeException(nameof(_settings), _settings.Transport, "未知传输类型"),
        };
    }

    // FluentModbus 断开方式按传输类型不同：TCP 为 Disconnect，RTU 为 Close
    public void Disconnect()
    {
        switch (_client)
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

        _client = null;
    }

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => UnpackCoilBytes(UseClient().ReadCoils(slaveId, start, count), count);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => UnpackCoilBytes(UseClient().ReadDiscreteInputs(slaveId, start, count), count);

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => ApplyWordOrder(UseClient().ReadHoldingRegisters<ushort>(slaveId, start, count).ToArray(), blockRegisters);

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => ApplyWordOrder(UseClient().ReadInputRegisters<ushort>(slaveId, start, count).ToArray(), blockRegisters);

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => UseClient().WriteSingleCoil(slaveId, start, value);

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => UseClient().WriteMultipleCoils(slaveId, start, values);

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => UseClient().WriteSingleRegister(slaveId, start, value);

    // FluentModbus 批量写会就地改写输入数组为上线字节序，克隆以保护调用方数据
    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
        => UseClient().WriteMultipleRegisters(slaveId, start, (ushort[])ApplyWordOrder(values, blockRegisters).Clone());

    #endregion

    #region 私有辅助

    // 排列方式在协议实现层处理，上层按标准大端解释数据
    // BADC 由 FluentModbus 的 LittleEndian 直接处理；CDAB/DCBA 在大端基础上按块重排
    // ABCD 由 FluentModbus 的 BigEndian 直接处理
    private ushort[] ApplyWordOrder(ushort[] regs, int blockRegisters)
        => blockRegisters > 0 && _settings.RegisterWordOrder != RegisterWordOrder.BADC && _settings.RegisterWordOrder != RegisterWordOrder.ABCD
            ? RegisterWordOrderCodec.Apply(_settings.RegisterWordOrder, regs, blockRegisters)
            : regs;

    /// <summary>排列方式 → FluentModbus 端序映射：ABCD→大端；BADC→小端；CDAB/DCBA 无直接对应，用大端后按块重排</summary>
    private ModbusEndianness MapEndianness()
        => _settings.RegisterWordOrder == RegisterWordOrder.BADC
            ? ModbusEndianness.LittleEndian
            : ModbusEndianness.BigEndian;

    /// <summary>FluentModbus 线圈读取返回位打包字节（Modbus 协议 LSB 在前），解包为布尔数组</summary>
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
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_client is null || !_client.IsConnected)
        {
            throw new InvalidOperationException("未建立连接，请先调用 Connect");
        }

        return _client;
    }

    private ModbusClient CreateTcpClient()
    {
        var endPoint = ResolveEndPoint(_settings.Host, _settings.Port);
        var tcpClient = new ModbusTcpClient
        {
            ReadTimeout = _settings.TimeoutMilliseconds,
            WriteTimeout = _settings.TimeoutMilliseconds,
        };
        tcpClient.Connect(endPoint, MapEndianness());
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
            BaudRate = _settings.BaudRate,
            Parity = MapParity(_settings.Parity),
            StopBits = MapStopBits(_settings.StopBits),
            ReadTimeout = _settings.TimeoutMilliseconds,
            WriteTimeout = _settings.TimeoutMilliseconds,
        };
        rtuClient.Connect(_settings.PortName, MapEndianness());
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

    #endregion
}
