using System.Net;
using FluentModbus;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// Modbus TCP 从站模拟器（静态寄存器表 + 手动编辑）
/// 未启动时编辑的值进入待应用缓存，启动时生效；停止时保留状态供重启延续
/// </summary>
public sealed class ModbusSlaveSimulator : IDisposable
{
    #region 字段与生命周期

    private const byte UnitId = 1;
    private readonly Dictionary<ushort, ushort> _pendingRegisters = new();
    private readonly HashSet<ushort> _editedAddresses = new();
    private ModbusTcpServer? _server;
    private bool _disposed;

    /// <summary>是否运行中</summary>
    public bool IsRunning { get; private set; }

    /// <summary>监听端口（运行后有效）</summary>
    public int Port { get; private set; }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }

    #endregion

    #region 启停控制

    /// <summary>启动模拟从站（绑定 127.0.0.1）</summary>
    public void Start(int port)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsRunning)
        {
            return;
        }

        _server = new ModbusTcpServer();
        _server.AddUnit(UnitId);

        // 应用未启动期间编辑的值
        foreach (var (address, value) in _pendingRegisters)
        {
            _server.GetHoldingRegisterBuffer<ushort>(UnitId)[address] = value;
        }

        _pendingRegisters.Clear();
        _server.Start(new IPEndPoint(IPAddress.Loopback, port));
        Port = port;
        IsRunning = true;
    }

    /// <summary>停止模拟从站（运行期间编辑过的值保留，重启后延续）</summary>
    public void Stop()
    {
        if (!IsRunning || _server is null)
        {
            return;
        }

        foreach (var address in _editedAddresses)
        {
            _pendingRegisters[address] = _server.GetHoldingRegisterBuffer<ushort>(UnitId)[address];
        }

        _server.Stop();
        _server.Dispose();
        _server = null;
        IsRunning = false;
    }

    #endregion

    #region 寄存器读写

    /// <summary>写保持寄存器（UI 手动编辑入口）</summary>
    public void SetHoldingRegister(ushort address, ushort value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _editedAddresses.Add(address);

        if (IsRunning)
        {
            _server!.GetHoldingRegisterBuffer<ushort>(UnitId)[address] = value;
        }
        else
        {
            _pendingRegisters[address] = value;
        }
    }

    /// <summary>读保持寄存器（未启动时返回待应用值或 0）</summary>
    public ushort GetHoldingRegister(ushort address)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsRunning)
        {
            return _server!.GetHoldingRegisterBuffer<ushort>(UnitId)[address];
        }

        return _pendingRegisters.TryGetValue(address, out var value) ? value : (ushort)0;
    }

    #endregion
}
