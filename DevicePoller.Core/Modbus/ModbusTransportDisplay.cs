namespace DevicePoller.Core.Modbus;

/// <summary>传输类型显示名（完整名称，供 UI 展示与对话框选项）</summary>
public static class ModbusTransportDisplay
{
    /// <summary>Modbus Tcp 显示名</summary>
    public const string Tcp = "Modbus Tcp";

    /// <summary>Modbus Rtu 显示名</summary>
    public const string Rtu = "Modbus Rtu";

    /// <summary>Modbus Rtu over Tcp 显示名</summary>
    public const string RtuOverTcp = "Rtu over Tcp";

    /// <summary>全部显示名（对话框下拉顺序）</summary>
    public static string[] All { get; } = [Tcp, Rtu, RtuOverTcp];

    /// <summary>枚举 → 显示名</summary>
    public static string From(ModbusTransport transport) => transport switch
    {
        ModbusTransport.Rtu => Rtu,
        ModbusTransport.RtuOverTcp => RtuOverTcp,
        _ => Tcp,
    };

    /// <summary>显示名 → 枚举（未知回退 Tcp）</summary>
    public static ModbusTransport ToTransport(string displayName) => displayName switch
    {
        Rtu => ModbusTransport.Rtu,
        RtuOverTcp => ModbusTransport.RtuOverTcp,
        _ => ModbusTransport.Tcp,
    };
}
