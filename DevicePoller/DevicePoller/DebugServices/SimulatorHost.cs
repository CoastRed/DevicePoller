#if DEBUG
using System.Net;
using FluentModbus;

namespace DevicePoller.DebugServices;

/// <summary>内置 Modbus TCP 模拟从站，供本地手动读写验证（仅 Debug 构建）</summary>
public static class SimulatorHost
{
    private const int Port = 1502;
    private static ModbusTcpServer? server;

    public static void EnsureStarted()
    {
        if (server is not null)
        {
            return;
        }

        server = new ModbusTcpServer();
        server.AddUnit(1);

        // 预置保持寄存器 0-19：100..119，便于读取验证
        var holdingRegisters = server.GetHoldingRegisterBuffer<ushort>(1);
        for (var i = 0; i < 20; i++)
        {
            holdingRegisters[i] = (ushort)(100 + i);
        }

        server.Start(new IPEndPoint(IPAddress.Loopback, Port));
        Console.WriteLine($"[DevicePoller] 内置模拟从站已启动 127.0.0.1:{Port}（单元 1，保持寄存器 0-19 预置 100..119）");
    }
}
#endif
