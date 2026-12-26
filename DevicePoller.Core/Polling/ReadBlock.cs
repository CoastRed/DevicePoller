using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Polling;

/// <summary>一次读请求覆盖的地址段；PointIndexes 为其包含的点位在输入列表中的下标</summary>
public sealed record ReadBlock(byte SlaveId, ModbusFunctionCode FunctionCode, ushort Start, ushort Count, IReadOnlyList<int> PointIndexes);
