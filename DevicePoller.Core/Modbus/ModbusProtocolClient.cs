using DevicePoller.Core.Abstractions;
using FluentModbus;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// 基于 FluentModbus 的 IProtocolClient 实现
/// 对外只暴露 Core 自有类型，FluentModbus 类型全部隔离在本类内部。
/// TCP 连接与串口对象由本类创建并释放（库不会关闭外部传入的对象）；寄存器固定按大端收发，字序见 WordOrderProtocolClient
/// </summary>
public sealed class ModbusProtocolClient : IProtocolClient, ITimeoutAdjustable
{
    #region 字段与生命周期

    // 与库自建 TCP 连接时的默认建连超时一致
    private const int ConnectTimeoutMilliseconds = 1000;

    private readonly ModbusConnectionSettings _settings;
    private ModbusClient? _client;
    private TcpClient? _tcp;
    private SerialPort? _serial;
    private int _timeoutMilliseconds;
    private bool _disposed;

    public ModbusProtocolClient(ModbusConnectionSettings settings)
    {
        _settings = settings;
        _timeoutMilliseconds = settings.TimeoutMilliseconds;
    }

    public int TimeoutMilliseconds
    {
        set
        {
            if (_timeoutMilliseconds == value)
            {
                return;
            }

            _timeoutMilliseconds = value;
            if (_tcp is not null)
            {
                _tcp.ReceiveTimeout = value;
                _tcp.SendTimeout = value;
            }

            if (_serial is not null)
            {
                _serial.ReadTimeout = value;
                _serial.WriteTimeout = value;
            }
        }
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

        Disconnect();
        _client = _settings.Transport switch
        {
            ModbusTransport.Tcp => CreateTcpClient(),
            ModbusTransport.Rtu => CreateRtuClient(),
            ModbusTransport.RtuOverTcp => CreateRtuOverTcpClient(),
            _ => throw new ArgumentOutOfRangeException(nameof(_settings), _settings.Transport, "未知传输类型"),
        };
    }

    public void Disconnect()
    {
        switch (_client)
        {
            case ModbusTcpClient tcpClient:
                tcpClient.Dispose();
                break;
            case ModbusRtuOverTcpClient rtuOverTcpClient:
                rtuOverTcpClient.Dispose();
                break;
            case ModbusRtuClient rtuClient:
                rtuClient.Close();
                rtuClient.Dispose();
                break;
        }

        _client = null;
        _tcp?.Dispose();
        _tcp = null;
        _serial?.Dispose();
        _serial = null;
    }

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => UnpackCoilBytes(UseClient().ReadCoils(slaveId, start, count), count);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => UnpackCoilBytes(UseClient().ReadDiscreteInputs(slaveId, start, count), count);

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => UseClient().ReadHoldingRegisters<ushort>(slaveId, start, count).ToArray();

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => UseClient().ReadInputRegisters<ushort>(slaveId, start, count).ToArray();

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => UseClient().WriteSingleCoil(slaveId, start, value);

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => UseClient().WriteMultipleCoils(slaveId, start, values);

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => UseClient().WriteSingleRegister(slaveId, start, value);

    // FluentModbus 批量写会就地改写输入数组为上线字节序，克隆以保护调用方数据
    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
        => UseClient().WriteMultipleRegisters(slaveId, start, (ushort[])values.Clone());

    #endregion

    #region 私有辅助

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

        // 对端关闭空闲连接后库仍报告已连接，发请求前重连，避免首个写请求结果不明
        if (_tcp is not null && IsPeerClosed(_tcp.Client))
        {
            Disconnect();
            Connect();
        }

        return _client!;
    }

    // DevicePoller.Core.Socket 命名空间与套接字类型重名，这里写全名
    private static bool IsPeerClosed(System.Net.Sockets.Socket socket)
    {
        try
        {
            return socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0;
        }
        catch (SocketException)
        {
            return true;
        }
    }

    private ModbusClient CreateTcpClient()
    {
        var tcp = OpenSocket();
        var client = new ModbusTcpClient();
        client.Initialize(tcp, ModbusEndianness.BigEndian);
        return client;
    }

    private ModbusClient CreateRtuOverTcpClient()
    {
        var tcp = OpenSocket();
        var client = new ModbusRtuOverTcpClient();
        client.Initialize(tcp, ModbusEndianness.BigEndian);
        return client;
    }

    // 建立带超时的套接字连接并记入 _tcp，由 Disconnect 释放
    private TcpClient OpenSocket()
    {
        var endPoint = ResolveEndPoint(_settings.Host, _settings.Port);
        var tcp = new TcpClient(endPoint.AddressFamily);
        try
        {
            var connecting = tcp.BeginConnect(endPoint.Address, endPoint.Port, null, null);
            if (!connecting.AsyncWaitHandle.WaitOne(ConnectTimeoutMilliseconds))
            {
                throw new TimeoutException($"连接超时：{endPoint}");
            }

            tcp.EndConnect(connecting);
            // 外部传入的连接不会套用客户端的超时设置，需直接设置在套接字上
            tcp.ReceiveTimeout = _timeoutMilliseconds;
            tcp.SendTimeout = _timeoutMilliseconds;
            _tcp = tcp;
            return tcp;
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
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
        var serial = new SerialPort(_settings.PortName)
        {
            BaudRate = _settings.BaudRate,
            Parity = MapParity(_settings.Parity),
            StopBits = MapStopBits(_settings.StopBits),
            Handshake = Handshake.None,
            ReadTimeout = _timeoutMilliseconds,
            WriteTimeout = _timeoutMilliseconds,
        };
        try
        {
            var client = new ModbusRtuClient();
            client.Initialize(new TappingRtuSerialPort(new ModbusRtuSerialPort(serial)), ModbusEndianness.BigEndian);
            _serial = serial;
            return client;
        }
        catch
        {
            serial.Dispose();
            throw;
        }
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
