using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.History;

/// <summary>一条历史曲线的身份：连接与点位坐标；单位变化视为新曲线，名称只用于展示</summary>
public sealed record HistorySeries(
    string ConnectionName,
    byte SlaveId,
    ModbusFunctionCode FunctionCode,
    ushort Address,
    RegisterDataType DataType,
    int? BitIndex,
    string Name,
    string Unit);

/// <summary>一个采样：Value 为工程值（long、double，或超出长整型范围时的文本）；读取失败为 null</summary>
public sealed record HistorySample(HistorySeries Series, DateTimeOffset Time, object? Value);
