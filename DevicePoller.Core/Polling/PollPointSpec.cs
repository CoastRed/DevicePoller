using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Polling;

/// <summary>待读取点位：从站、读功能码、首地址与数据类型</summary>
public readonly record struct PollPointSpec(byte SlaveId, ModbusFunctionCode FunctionCode, ushort Address, RegisterDataType DataType)
{
    /// <summary>是否位区（线圈 / 离散输入）</summary>
    public bool IsBit => FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;

    /// <summary>占用的地址数</summary>
    public int Width => IsBit ? 1 : RegisterDataTypeInfo.RegisterCount(DataType);
}
