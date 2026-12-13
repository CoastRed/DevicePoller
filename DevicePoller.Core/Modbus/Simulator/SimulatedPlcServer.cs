using System.IO.Ports;
using System.Net;
using FluentModbus;

namespace DevicePoller.Core.Modbus.Simulator;

/// <summary>
/// 单个虚拟 PLC 的 Modbus 从站运行时（多实例并行；支持 Modbus TCP 与 Modbus RTU）
/// 四个原始数据区（线圈/离散输入/输入寄存器/保持寄存器）按从站持有一块默认 0 的缓冲，
/// 主站访问未配置地址照常按 0 响应；数据类型与字序仅在读取解码/编辑编码时使用，不进入存储；
/// 启动时预注册 1..响应上限的从站，误配从站号返回全 0 数据而非断开连接
/// </summary>
public sealed class SimulatedPlcServer : IDisposable
{
    #region 字段与构造

    /// <summary>默认响应从站上限（预注册 1..N，未配置从站号返回全 0 数据而非断连）</summary>
    public const int DefaultMaxResponsiveUnitId = 32;

    private readonly object _sync = new();
    private readonly HashSet<byte> _units = [];
    private readonly HashSet<byte> _registeredUnits = [];
    private ModbusServer? _server;
    private bool _disposed;

    /// <summary>主站写入导致数据变化（从站号、区类型、变更地址列表）</summary>
    public event Action<byte, ModbusFunctionCode, IReadOnlyList<int>>? DataChanged;

    /// <summary>是否运行中</summary>
    public bool IsRunning { get; private set; }

    /// <summary>当前协议</summary>
    public ModbusTransport Transport { get; private set; } = ModbusTransport.Tcp;

    /// <summary>端点描述（运行后有效：TCP 为 地址:端口，RTU 为 串口@波特率）</summary>
    public string EndpointDisplay { get; private set; } = string.Empty;

    public void Dispose()
    {
        Stop();
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    #endregion

    #region 启停控制

    /// <summary>启动 Modbus TCP 从站（绑定指定地址与端口；预注册 1..响应上限从站防误配断连）</summary>
    public void StartTcp(int port, string host, int maxResponsiveUnitId = DefaultMaxResponsiveUnitId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateResponsiveLimit(maxResponsiveUnitId);

        if (!IPAddress.TryParse(string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim(), out var address))
        {
            throw new ArgumentException("绑定地址无效", nameof(host));
        }

        var server = new ModbusTcpServer();
        ConfigureServer(server);
        var units = BuildRegisteredUnits(maxResponsiveUnitId);
        try
        {
            foreach (var unit in units)
            {
                server.AddUnit(unit);
            }

            server.Start(new IPEndPoint(address, port));
        }
        catch (Exception)
        {
            // 启动失败（地址占用等）时释放已挂接事件的服务器实例
            server.CoilsChanged -= OnCoilsChanged;
            server.RegistersChanged -= OnRegistersChanged;
            server.Dispose();
            throw;
        }

        StartCore(server, units, ModbusTransport.Tcp, $"{address}:{port}");
    }

    /// <summary>启动 Modbus RTU 从站（占用指定串口；预注册 1..响应上限从站防误配断连）</summary>
    public void StartRtu(string portName, int baudRate, SerialParity parity, SerialStopBits stopBits, int maxResponsiveUnitId = DefaultMaxResponsiveUnitId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateResponsiveLimit(maxResponsiveUnitId);

        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new ArgumentException("串口名不能为空", nameof(portName));
        }

        var units = BuildRegisteredUnits(maxResponsiveUnitId);
        var server = new ModbusRtuServer([.. units], isAsynchronous: true);
        ConfigureServer(server);
        try
        {
            server.BaudRate = baudRate;
            server.Parity = ToPortsParity(parity);
            server.StopBits = ToPortsStopBits(stopBits);
            server.Start(portName.Trim());
        }
        catch (Exception)
        {
            // 启动失败（串口不存在/被占用等）时释放已挂接事件的服务器实例
            server.CoilsChanged -= OnCoilsChanged;
            server.RegistersChanged -= OnRegistersChanged;
            server.Dispose();
            throw;
        }

        StartCore(server, units, ModbusTransport.Rtu, $"{portName.Trim()}@{baudRate}");
    }

    /// <summary>按默认绑定地址 127.0.0.1 启动 TCP 从站（兼容旧调用）</summary>
    public void Start(int port) => StartTcp(port, "127.0.0.1");

    /// <summary>停止虚拟 PLC（配置与原始值保留，重启后延续）</summary>
    public void Stop()
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                return;
            }

            _server.CoilsChanged -= OnCoilsChanged;
            _server.RegistersChanged -= OnRegistersChanged;
            _server.Stop();
            _server.Dispose();
            _server = null;
            _registeredUnits.Clear();
            IsRunning = false;
            EndpointDisplay = string.Empty;
        }
    }

    private void StartCore(ModbusServer server, List<byte> units, ModbusTransport transport, string endpoint)
    {
        lock (_sync)
        {
            _server = server;
            _registeredUnits.Clear();
            foreach (var unit in units)
            {
                _registeredUnits.Add(unit);
            }

            Transport = transport;
            EndpointDisplay = endpoint;
            IsRunning = true;
        }
    }

    private void ConfigureServer(ModbusServer server)
    {
        server.EnableRaisingEvents = true;
        server.CoilsChanged += OnCoilsChanged;
        server.RegistersChanged += OnRegistersChanged;
    }

    #endregion

    #region 从站管理

    /// <summary>确保从站存在（运行中动态添加）</summary>
    public void EnsureUnit(byte unitId)
    {
        lock (_sync)
        {
            if (!_units.Add(unitId))
            {
                return;
            }

            if (_server is not null && _registeredUnits.Add(unitId))
            {
                _server.AddUnit(unitId);
            }
        }
    }

    /// <summary>移除从站（数据清零；预注册范围内保留响应，误配从站号仍得到全 0）</summary>
    public void RemoveUnit(byte unitId)
    {
        lock (_sync)
        {
            _units.Remove(unitId);
            if (_server is null || !_registeredUnits.Contains(unitId))
            {
                return;
            }

            _server.GetCoilBuffer<bool>(unitId).Clear();
            _server.GetDiscreteInputBuffer<bool>(unitId).Clear();
            _server.GetInputRegisterBuffer<ushort>(unitId).Clear();
            _server.GetHoldingRegisterBuffer<ushort>(unitId).Clear();
        }
    }

    /// <summary>合并预注册范围与配置从站，生成服务端注册列表</summary>
    private List<byte> BuildRegisteredUnits(int maxResponsiveUnitId)
    {
        lock (_sync)
        {
            return
            [
                .. Enumerable.Range(1, maxResponsiveUnitId).Select(i => (byte)i),
                .. _units.Where(u => u == 0 || u > maxResponsiveUnitId),
            ];
        }
    }

    private static void ValidateResponsiveLimit(int maxResponsiveUnitId)
    {
        if (maxResponsiveUnitId is < 1 or > 247)
        {
            throw new ArgumentOutOfRangeException(nameof(maxResponsiveUnitId), "响应从站上限须为 1-247");
        }
    }

    #endregion

    #region 数据读写

    /// <summary>写线圈（运行中生效；界面编辑入口）</summary>
    public void WriteCoil(byte unitId, ushort address, bool value)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法写入缓冲");
            }

            _server.GetCoilBuffer<bool>(unitId)[address] = value;
        }
    }

    /// <summary>写离散输入（运行中生效；界面编辑入口）</summary>
    public void WriteDiscreteInput(byte unitId, ushort address, bool value)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法写入缓冲");
            }

            _server.GetDiscreteInputBuffer<bool>(unitId)[address] = value;
        }
    }

    /// <summary>写输入寄存器（运行中生效；界面编辑入口）</summary>
    public void WriteInputRegister(byte unitId, ushort address, ushort value)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法写入缓冲");
            }

            WriteRegisterWord(_server.GetInputRegisterBuffer<byte>(unitId), address, value);
        }
    }

    /// <summary>写保持寄存器（运行中生效；界面编辑入口）</summary>
    public void WriteRegister(byte unitId, ushort address, ushort value)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法写入缓冲");
            }

            WriteRegisterWord(_server.GetHoldingRegisterBuffer<byte>(unitId), address, value);
        }
    }

    /// <summary>读线圈（仅运行中有效）</summary>
    public bool ReadCoil(byte unitId, ushort address)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法读取缓冲");
            }

            return _server.GetCoilBuffer<bool>(unitId)[address];
        }
    }

    /// <summary>读离散输入（仅运行中有效）</summary>
    public bool ReadDiscreteInput(byte unitId, ushort address)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法读取缓冲");
            }

            return _server.GetDiscreteInputBuffer<bool>(unitId)[address];
        }
    }

    /// <summary>读输入寄存器（仅运行中有效）</summary>
    public ushort ReadInputRegister(byte unitId, ushort address)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法读取缓冲");
            }

            return ReadRegisterWord(_server.GetInputRegisterBuffer<byte>(unitId), address);
        }
    }

    /// <summary>读保持寄存器（仅运行中有效）</summary>
    public ushort ReadRegister(byte unitId, ushort address)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法读取缓冲");
            }

            return ReadRegisterWord(_server.GetHoldingRegisterBuffer<byte>(unitId), address);
        }
    }

    #endregion

    #region 主站写入事件

    private void OnCoilsChanged(object? sender, CoilsChangedEventArgs e)
        => DataChanged?.Invoke(e.UnitIdentifier, ModbusFunctionCode.ReadCoils, e.Coils);

    private void OnRegistersChanged(object? sender, RegistersChangedEventArgs e)
        => DataChanged?.Invoke(e.UnitIdentifier, ModbusFunctionCode.ReadHoldingRegisters, e.Registers);

    #endregion

    #region 私有辅助

    /// <summary>从字节缓冲按 Modbus 规范大端读寄存器（ushort 视图受本机字节序影响，禁止直接使用）</summary>
    private static ushort ReadRegisterWord(Span<byte> bytes, ushort address)
        => (ushort)(bytes[address * 2] << 8 | bytes[address * 2 + 1]);

    /// <summary>按 Modbus 规范大端把寄存器写入字节缓冲</summary>
    private static void WriteRegisterWord(Span<byte> bytes, ushort address, ushort value)
    {
        bytes[address * 2] = (byte)(value >> 8);
        bytes[address * 2 + 1] = (byte)value;
    }

    /// <summary>协议校验位 → System.IO.Ports 校验位</summary>
    private static Parity ToPortsParity(SerialParity parity)
        => parity switch
        {
            SerialParity.Even => Parity.Even,
            SerialParity.Odd => Parity.Odd,
            _ => Parity.None,
        };

    /// <summary>协议停止位 → System.IO.Ports 停止位</summary>
    private static StopBits ToPortsStopBits(SerialStopBits stopBits)
        => stopBits == SerialStopBits.Two ? StopBits.Two : StopBits.One;

    #endregion
}
