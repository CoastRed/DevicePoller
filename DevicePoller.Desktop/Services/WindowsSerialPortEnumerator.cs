using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using DevicePoller.Core.Serial;

namespace DevicePoller.Desktop.Services;

/// <summary>
/// Windows 桌面端串口枚举增强实现：通过原生 SetupAPI 读取设备友好描述（如 USB-SERIAL CH340 (COM3)）
/// 非 Windows 平台或查询异常时自动回退到 SystemSerialPortEnumerator
/// </summary>
public sealed partial class WindowsSerialPortEnumerator : ISerialPortEnumerator
{
    #region 常量与 P/Invoke

    private static readonly Guid GuidDevClassPorts = new("4d36e978-e325-11ce-bfc1-08002be10318");
    private const uint DigcfPresent = 0x00000002;
    private const uint SpdrpFriendlyName = 0x0000000C;

    private readonly SystemSerialPortEnumerator _fallback = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevinfoData
    {
        public uint CbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid classGuid,
        string? enumerator,
        IntPtr hwndParent,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(
        IntPtr deviceInfoSet,
        uint memberIndex,
        ref SpDevinfoData deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceRegistryProperty(
        IntPtr deviceInfoSet,
        ref SpDevinfoData deviceInfoData,
        uint property,
        out uint propertyRegDataType,
        byte[]? propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [GeneratedRegex(@"\((COM\d+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex ComPortRegex();

    #endregion

    #region 枚举实现

    /// <inheritdoc />
    public IReadOnlyList<SerialPortInfo> GetPorts()
    {
        var basePorts = _fallback.GetPorts();
        if (!OperatingSystem.IsWindows())
        {
            return basePorts;
        }

        try
        {
            var friendlyMap = QueryWindowsFriendlyNames();
            if (friendlyMap.Count == 0)
            {
                return basePorts;
            }

            var merged = new Dictionary<string, SerialPortInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var port in basePorts)
            {
                var display = friendlyMap.TryGetValue(port.PortName, out var friendly)
                    ? friendly
                    : port.DisplayName;
                merged[port.PortName] = new SerialPortInfo(port.PortName, display);
            }

            foreach (var (portName, display) in friendlyMap)
            {
                merged.TryAdd(portName, new SerialPortInfo(portName, display));
            }

            return merged.Values
                .OrderBy(static p => p.PortName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return basePorts;
        }
    }

    private static Dictionary<string, string> QueryWindowsFriendlyNames()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var classGuid = GuidDevClassPorts;
        var infoSet = SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, DigcfPresent);
        if (infoSet == IntPtr.Zero || infoSet == new IntPtr(-1))
        {
            return result;
        }

        try
        {
            var devInfo = new SpDevinfoData { CbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
            for (uint index = 0; SetupDiEnumDeviceInfo(infoSet, index, ref devInfo); index++)
            {
                SetupDiGetDeviceRegistryProperty(infoSet, ref devInfo, SpdrpFriendlyName, out _, null, 0, out var requiredSize);
                if (requiredSize == 0 || requiredSize > 4096)
                {
                    continue;
                }

                var buffer = new byte[requiredSize];
                if (!SetupDiGetDeviceRegistryProperty(infoSet, ref devInfo, SpdrpFriendlyName, out _, buffer, requiredSize, out _))
                {
                    continue;
                }

                var friendlyName = Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
                if (string.IsNullOrEmpty(friendlyName))
                {
                    continue;
                }

                var match = ComPortRegex().Match(friendlyName);
                if (match.Success)
                {
                    var portName = match.Groups[1].Value.ToUpperInvariant();
                    result[portName] = friendlyName;
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(infoSet);
        }

        return result;
    }

    #endregion
}