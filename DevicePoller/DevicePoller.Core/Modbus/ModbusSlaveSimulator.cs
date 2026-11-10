using System.Net;
using FluentModbus;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// Modbus TCP 从站模拟器（静态寄存器表 + 手动编辑）
/// 每次启动新建服务器实例；寄存器区容量 1000
/// </summary>
public sealed class ModbusSlaveSimulator : IDisposable
{
    private const byte UnitId = 1;
    private ModbusTcpServer? server;

    /// <summary>是否运行中</summary>
    public bool IsRunning { get; private set; }

    /// <summary>监听端口（运行后有效）</summary>
    public int Port { get; private set; }

    /// <summary>启动模拟从站（绑定 127.0.0.1）</summary>
    public void Start(int port)
    {
        if (IsRunning)
        {
            return;
        }

        server = new ModbusTcpServer();
        server.AddUnit(UnitId);
        server.Start(new IPEndPoint(IPAddress.Loopback, port));
        Port = port;
        IsRunning = true;
    }

    /// <summary>停止模拟从站</summary>
    public void Stop()
    {
        server?.Stop();
        server?.Dispose();
        server = null;
        IsRunning = false;
    }

    /// <summary>写保持寄存器（UI 手动编辑入口）</summary>
    public void SetHoldingRegister(ushort address, ushort value)
    {
        ObjectDisposedException.ThrowIf(server is null, this);
        server.GetHoldingRegisterBuffer<ushort>(UnitId)[address] = value;
    }

    /// <summary>读保持寄存器（UI 显示入口）</summary>
    public ushort GetHoldingRegister(ushort address)
    {
        ObjectDisposedException.ThrowIf(server is null, this);
        return server.GetHoldingRegisterBuffer<ushort>(UnitId)[address];
    }

    public void Dispose()
    {
        Stop();
    }
}
