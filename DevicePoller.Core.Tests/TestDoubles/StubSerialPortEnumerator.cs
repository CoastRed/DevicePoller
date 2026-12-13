using DevicePoller.Core.Serial;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>串口枚举器测试桩（支持动态切换模拟可用串口列表）</summary>
public sealed class StubSerialPortEnumerator(params SerialPortInfo[] initialPorts) : ISerialPortEnumerator
{
    public List<SerialPortInfo> Ports { get; } = [.. initialPorts];

    public int RefreshCount { get; private set; }

    public IReadOnlyList<SerialPortInfo> GetPorts()
    {
        RefreshCount++;
        return Ports.ToArray();
    }
}