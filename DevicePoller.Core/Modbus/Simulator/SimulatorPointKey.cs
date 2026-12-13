namespace DevicePoller.Core.Modbus.Simulator;

/// <summary>模拟器类型化点位的唯一键（虚拟 PLC 内唯一）</summary>
public readonly record struct SimulatorPointKey(
    byte Unit,
    ModbusFunctionCode FunctionCode,
    RegisterDataType DataType,
    ushort Address);

