using System.Net;
using FluentModbus;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// Modbus TCP 从站模拟器（静态寄存器表 + 手动编辑）
/// 未启动时编辑的值进入待应用缓存，启动时生效；停止时保留状态供重启延续
/// </summary>
public sealed class ModbusSlaveSimulator : IDisposable
{
    private const byte UnitId = 1;
    private readonly Dictionary<ushort, ushort> pendingRegisters = new();
    private readonly HashSet<ushort> editedAddresses = new();
    private ModbusTcpServer? server;
    private bool disposed;

    /// <summary>是否运行中</summary>
    public bool IsRunning { get; private set; }

    /// <summary>监听端口（运行后有效）</summary>
    public int Port { get; private set; }

    /// <summary>启动模拟从站（绑定 127.0.0.1）</summary>
    public void Start(int port)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (IsRunning)
        {
            return;
        }

        server = new ModbusTcpServer();
        server.AddUnit(UnitId);

        // 应用未启动期间编辑的值
        foreach (var (address, value) in pendingRegisters)
        {
            server.GetHoldingRegisterBuffer<ushort>(UnitId)[address] = value;
        }

        pendingRegisters.Clear();
        server.Start(new IPEndPoint(IPAddress.Loopback, port));
        Port = port;
        IsRunning = true;
    }

    /// <summary>停止模拟从站（运行期间编辑过的值保留，重启后延续）</summary>
    public void Stop()
    {
        if (!IsRunning || server is null)
        {
            return;
        }

        foreach (var address in editedAddresses)
        {
            pendingRegisters[address] = server.GetHoldingRegisterBuffer<ushort>(UnitId)[address];
        }

        server.Stop();
        server.Dispose();
        server = null;
        IsRunning = false;
    }

    /// <summary>写保持寄存器（UI 手动编辑入口）</summary>
    public void SetHoldingRegister(ushort address, ushort value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        editedAddresses.Add(address);

        if (IsRunning)
        {
            server!.GetHoldingRegisterBuffer<ushort>(UnitId)[address] = value;
        }
        else
        {
            pendingRegisters[address] = value;
        }
    }

    /// <summary>读保持寄存器（未启动时返回待应用值或 0）</summary>
    public ushort GetHoldingRegister(ushort address)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (IsRunning)
        {
            return server!.GetHoldingRegisterBuffer<ushort>(UnitId)[address];
        }

        return pendingRegisters.TryGetValue(address, out var value) ? value : (ushort)0;
    }

    public void Dispose()
    {
        disposed = true;
        Stop();
    }
}
