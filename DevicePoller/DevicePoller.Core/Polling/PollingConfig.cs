using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Polling;

/// <summary>轮询任务定义（绑定在连接上）</summary>
public sealed class PollingConfig
{
    /// <summary>轮询的功能码（仅允许四个读功能码）</summary>
    public ModbusFunctionCode FunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>起始地址</summary>
    public ushort StartAddress { get; set; }

    /// <summary>读取数量</summary>
    public ushort Count { get; set; } = 10;

    /// <summary>轮询周期（毫秒，下限 50）</summary>
    public int IntervalMs { get; set; } = 500;
}

