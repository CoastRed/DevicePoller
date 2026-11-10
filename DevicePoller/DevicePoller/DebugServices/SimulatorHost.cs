#if DEBUG
using DevicePoller.Core.Modbus;

namespace DevicePoller.DebugServices;

/// <summary>内置 Modbus TCP 模拟从站，供本地手动读写验证（仅 Debug 构建）</summary>
public static class SimulatorHost
{
    private const int Port = 1502;
    private static ModbusSlaveSimulator? simulator;

    public static void EnsureStarted()
    {
        if (simulator is not null)
        {
            return;
        }

        simulator = new ModbusSlaveSimulator();
        simulator.Start(Port);
        for (var i = 0; i < 20; i++)
        {
            simulator.SetHoldingRegister((ushort)i, (ushort)(100 + i));
        }

        Console.WriteLine($"[DevicePoller] 内置模拟从站已启动 127.0.0.1:{Port}（单元 1，保持寄存器 0-19 预置 100..119）");
    }
}
#endif
