using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Configuration;

/// <summary>轮询点位定义（一个点位 = 一个读取变量）</summary>
public sealed class PollPointConfig
{
    /// <summary>从站号（RTU 站点号，TCP 下为 Unit Id；老配置默认 1）</summary>
    public byte SlaveId { get; set; } = 1;

    /// <summary>读取功能码（仅允许四个读功能码，决定读取区）</summary>
    public ModbusFunctionCode FunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; set; }

    /// <summary>解码数据类型（决定占用的寄存器数与组合方式）</summary>
    public RegisterDataType DataType { get; set; } = RegisterDataType.Int16;
}

/// <summary>轮询定义（点位列表 + 周期，绑定在连接上）；调度逻辑由 UI 层自由实现</summary>
public sealed class PollingConfig
{
    /// <summary>轮询点位列表</summary>
    public List<PollPointConfig> Points { get; set; } = [];

    /// <summary>轮询周期（毫秒，建议不低于 50）</summary>
    public int IntervalMs { get; set; } = 500;
}
