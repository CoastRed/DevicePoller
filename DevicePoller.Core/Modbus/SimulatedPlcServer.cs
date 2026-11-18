using System.IO.Ports;
using System.Net;
using FmFunctionCode = FluentModbus.ModbusFunctionCode;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// 单个虚拟 PLC 的 Modbus 从站运行时（多实例并行；支持 Modbus TCP 与 Modbus RTU）
/// 寄存器缓冲为全地址空间裸内存，未登记地址照常响应；数据区段仅用于界面与持久化，
/// 主站读/写请求经请求校验钩子自动登记为区段（与已有区段合并）
/// </summary>
public sealed class SimulatedPlcServer : IDisposable
{
    #region 字段与构造

    private readonly object _sync = new();
    private readonly HashSet<byte> _units = [];
    private readonly Dictionary<(byte Unit, ModbusFunctionCode Area), List<SegmentRange>> _segments = [];
    private FluentModbus.ModbusServer? _server;
    private bool _disposed;

    /// <summary>主站访问触发自动登记（从站号、区类型、起始地址、数量）</summary>
    public event Action<byte, ModbusFunctionCode, ushort, ushort>? SegmentAutoAdded;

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

    /// <summary>启动 Modbus TCP 从站（绑定指定地址与端口）</summary>
    public void StartTcp(int port, string host)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!IPAddress.TryParse(string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim(), out var address))
        {
            throw new ArgumentException("绑定地址无效", nameof(host));
        }

        var server = new FluentModbus.ModbusTcpServer();
        ConfigureServer(server);
        try
        {
            foreach (var unit in SnapshotUnits())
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

        StartCore(server, ModbusTransport.Tcp, $"{address}:{port}");
    }

    /// <summary>启动 Modbus RTU 从站（占用指定串口）</summary>
    public void StartRtu(string portName, int baudRate, SerialParity parity, SerialStopBits stopBits)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new ArgumentException("串口名不能为空", nameof(portName));
        }

        var server = new FluentModbus.ModbusRtuServer([.. SnapshotUnits()], isAsynchronous: true);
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

        StartCore(server, ModbusTransport.Rtu, $"{portName.Trim()}@{baudRate}");
    }

    /// <summary>按默认绑定地址 127.0.0.1 启动 TCP 从站（兼容旧调用）</summary>
    public void Start(int port) => StartTcp(port, "127.0.0.1");

    /// <summary>停止虚拟 PLC（配置与区段保留，重启后延续）</summary>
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
            IsRunning = false;
            EndpointDisplay = string.Empty;
        }
    }

    private void StartCore(FluentModbus.ModbusServer server, ModbusTransport transport, string endpoint)
    {
        lock (_sync)
        {
            _server = server;
            Transport = transport;
            EndpointDisplay = endpoint;
            IsRunning = true;
        }
    }

    private void ConfigureServer(FluentModbus.ModbusServer server)
    {
        server.RequestValidator = HandleRequest;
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

            _server?.AddUnit(unitId);
        }
    }

    /// <summary>移除从站（运行中动态移除，其区段镜像一并清除）</summary>
    public void RemoveUnit(byte unitId)
    {
        lock (_sync)
        {
            _units.Remove(unitId);
            foreach (var key in _segments.Keys.Where(k => k.Unit == unitId).ToList())
            {
                _segments.Remove(key);
            }

            _server?.RemoveUnit(unitId);
        }
    }

    private byte[] SnapshotUnits()
    {
        lock (_sync)
        {
            return [.. _units];
        }
    }

    #endregion

    #region 数据区段

    /// <summary>同步数据区段镜像（已合并、升序），供请求钩子判断覆盖</summary>
    public void SetSegments(byte unitId, ModbusFunctionCode area, IEnumerable<SegmentRange> ranges)
    {
        lock (_sync)
        {
            _segments[(unitId, area)] = SimulatorSegments.Merge(ranges);
        }
    }

    /// <summary>获取当前区段镜像快照（已合并、升序）</summary>
    public SegmentRange[] GetSegments(byte unitId, ModbusFunctionCode area)
    {
        lock (_sync)
        {
            return _segments.TryGetValue((unitId, area), out var ranges)
                ? [.. ranges]
                : [];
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

    /// <summary>写保持寄存器（运行中生效；界面编辑入口）</summary>
    public void WriteRegister(byte unitId, ushort address, ushort value)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法写入缓冲");
            }

            _server.GetHoldingRegisterBuffer<ushort>(unitId)[address] = value;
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

    /// <summary>读保持寄存器（仅运行中有效）</summary>
    public ushort ReadRegister(byte unitId, ushort address)
    {
        lock (_sync)
        {
            if (!IsRunning || _server is null)
            {
                throw new InvalidOperationException("虚拟 PLC 未运行，无法读取缓冲");
            }

            return _server.GetHoldingRegisterBuffer<ushort>(unitId)[address];
        }
    }

    #endregion

    #region 请求处理与事件

    /// <summary>
    /// 请求校验钩子：始终放行请求（返回 OK，保持库默认行为），
    /// 对已登记从站的读/写请求做覆盖检查，未覆盖时触发自动登记并合并区段镜像
    /// </summary>
    public FluentModbus.ModbusExceptionCode HandleRequest(
        byte unitId,
        FmFunctionCode functionCode,
        ushort address,
        ushort count)
    {
        var area = ToArea(functionCode);
        if (area is null || count == 0)
        {
            return FluentModbus.ModbusExceptionCode.OK;
        }

        lock (_sync)
        {
            if (!_units.Contains(unitId))
            {
                return FluentModbus.ModbusExceptionCode.OK;
            }

            // 越界部分钳制到 16 位地址空间上限
            var end = address > ushort.MaxValue - (count - 1)
                ? ushort.MaxValue
                : (ushort)(address + count - 1);
            var range = new SegmentRange(address, end);
            var key = (unitId, area.Value);
            var ranges = _segments.TryGetValue(key, out var existing) ? existing : [];
            if (!SimulatorSegments.Covers(ranges, range))
            {
                _segments[key] = SimulatorSegments.Merge(ranges.Append(range));
                SegmentAutoAdded?.Invoke(unitId, area.Value, address, (ushort)(end - address + 1));
            }
        }

        return FluentModbus.ModbusExceptionCode.OK;
    }

    private void OnCoilsChanged(object? sender, FluentModbus.CoilsChangedEventArgs e)
        => DataChanged?.Invoke(e.UnitIdentifier, ModbusFunctionCode.ReadCoils, e.Coils);

    private void OnRegistersChanged(object? sender, FluentModbus.RegistersChangedEventArgs e)
        => DataChanged?.Invoke(e.UnitIdentifier, ModbusFunctionCode.ReadHoldingRegisters, e.Registers);

    /// <summary>功能码 → 数据区类型（写功能码映射到对应读区）</summary>
    private static ModbusFunctionCode? ToArea(FmFunctionCode functionCode)
        => functionCode switch
        {
            FmFunctionCode.ReadCoils
            or FmFunctionCode.WriteSingleCoil
            or FmFunctionCode.WriteMultipleCoils => ModbusFunctionCode.ReadCoils,
            FmFunctionCode.ReadDiscreteInputs => ModbusFunctionCode.ReadDiscreteInputs,
            FmFunctionCode.ReadHoldingRegisters
            or FmFunctionCode.WriteSingleRegister
            or FmFunctionCode.WriteMultipleRegisters
            or FmFunctionCode.ReadWriteMultipleRegisters
            or FmFunctionCode.MaskWriteRegister => ModbusFunctionCode.ReadHoldingRegisters,
            FmFunctionCode.ReadInputRegisters => ModbusFunctionCode.ReadInputRegisters,
            _ => null,
        };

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
