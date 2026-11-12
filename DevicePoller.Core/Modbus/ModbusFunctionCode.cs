namespace DevicePoller.Core.Modbus;

/// <summary>Modbus 功能码分组（读四区 + 写两区）</summary>
public enum ModbusFunctionCode
{
    /// <summary>01 读线圈</summary>
    ReadCoils,

    /// <summary>02 读离散输入</summary>
    ReadDiscreteInputs,

    /// <summary>03 读保持寄存器</summary>
    ReadHoldingRegisters,

    /// <summary>04 读输入寄存器</summary>
    ReadInputRegisters,

    /// <summary>05/15 写线圈</summary>
    WriteCoils,

    /// <summary>06/16 写保持寄存器</summary>
    WriteHoldingRegisters,
}
