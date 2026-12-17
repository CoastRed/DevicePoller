using System.IO.Ports;

namespace DevicePoller.Core.Serial;

/// <summary>系统可用串口信息</summary>
public sealed record SerialPortInfo(string PortName, string DisplayName)
{
    /// <summary>供可编辑下拉框选中时回填纯端口名</summary>
    public override string ToString() => PortName;

    /// <summary>仅包含端口名的快捷构造</summary>
    public static SerialPortInfo FromPortName(string portName) => new(portName, portName);
}

/// <summary>系统串口枚举器抽象（桌面端可注入带设备友好描述的增强实现）</summary>
public interface ISerialPortEnumerator
{
    /// <summary>枚举当前可用串口列表</summary>
    IReadOnlyList<SerialPortInfo> GetPorts();
}

/// <summary>基于 System.IO.Ports 的默认串口枚举实现；Android / iOS / 浏览器不支持串口，直接返回空列表</summary>
public sealed class SystemSerialPortEnumerator : ISerialPortEnumerator
{
    /// <inheritdoc />
    public IReadOnlyList<SerialPortInfo> GetPorts()
    {
        // 安卓上 /sys/class/tty 受 SELinux 保护，System.IO.Ports 枚举会直接抛出访问被拒绝，必须提前按能力短路
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsBrowser())
        {
            return [];
        }

        try
        {
            return SerialPort.GetPortNames()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
                .Select(SerialPortInfo.FromPortName)
                .ToArray();
        }
        catch
        {
            return [];
        }
    }
}