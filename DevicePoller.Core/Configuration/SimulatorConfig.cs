using System.Text.Json.Serialization;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Modbus.Simulator;

namespace DevicePoller.Core.Configuration;

#region 模拟器配置

/// <summary>模拟器配置根节点（工程文件 Simulator 字段）</summary>
public sealed class SimulatorConfig
{
    /// <summary>虚拟 PLC 列表（每个实例独立端口/串口，可并行运行）</summary>
    public List<SimulatedServerConfig> Servers { get; set; } = [];

    /// <summary>一键写入脚本列表（步骤按列表顺序执行）</summary>
    public List<SimulatorWriteScriptConfig> WriteScripts { get; set; } = [];
}

/// <summary>虚拟 PLC（一个 Modbus 从站服务实例）</summary>
public sealed class SimulatedServerConfig
{
    /// <summary>显示名称（全局唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>标签（用于筛选与分组展示）</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>传输协议</summary>
    public ModbusTransport Protocol { get; set; } = ModbusTransport.Tcp;

    /// <summary>TCP 监听端口（Modbus 标准 502）</summary>
    public int Port { get; set; } = 502;

    /// <summary>TCP 绑定地址（默认 127.0.0.1）</summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>RTU 串口名（Windows 为 COMx）</summary>
    public string PortName { get; set; } = "COM1";

    /// <summary>RTU 波特率（默认 9600）</summary>
    public int BaudRate { get; set; } = 9600;

    /// <summary>RTU 校验位</summary>
    public SerialParity Parity { get; set; } = SerialParity.None;

    /// <summary>RTU 停止位</summary>
    public SerialStopBits StopBits { get; set; } = SerialStopBits.One;

    /// <summary>
    /// 数据顺序（PLC 级）：决定该 PLC 全部数据点位从存储读取/写入时的字序；
    /// 存储本身只存原始 16 位字与位，与字序无关
    /// </summary>
    public RegisterWordOrder WordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>响应从站上限（预注册 1..N；未配置从站号返回全 0 数据而非断连）</summary>
    public int MaxResponsiveUnitId { get; set; } = SimulatedPlcServer.DefaultMaxResponsiveUnitId;

    /// <summary>数据点位列表（类型化定义，直接属于虚拟 PLC；值仍保存在从站原始存储）</summary>
    public List<SimulatedPointConfig> Points { get; set; } = [];

    /// <summary>从站原始值存储列表</summary>
    public List<SimulatedSlaveStorageConfig> Slaves { get; set; } = [];
}

/// <summary>持久化数据点位：定义 UnitId、区类型、地址与数据类型；不保存当前值</summary>
public sealed class SimulatedPointConfig
{
    /// <summary>从站号 UnitId（1-247，PLC 内唯一）</summary>
    public byte UnitId { get; set; } = 1;

    /// <summary>点位名称（可选）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>区类型（四个读功能码之一，决定数据区）</summary>
    public ModbusFunctionCode FunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>点位首地址（0 基，寄存器/位地址）</summary>
    public ushort Address { get; set; }

    /// <summary>数据类型（位区固定 Bool；寄存器区不可为 Bool）</summary>
    public RegisterDataType DataType { get; set; } = RegisterDataType.UInt16;
    /// <summary>点位绑定脚本；无脚本时为 null</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimulatedPointScriptConfig? Script { get; set; }
}

/// <summary>
/// 虚拟从站原始值存储。线圈/离散输入存位，输入/保持寄存器存 16 位字；
/// 与数据类型、字序无关，供同地址多类型点位共享
/// </summary>
public sealed class SimulatedSlaveStorageConfig
{
    /// <summary>从站号 UnitId（1-247，PLC 内唯一）</summary>
    public byte UnitId { get; set; } = 1;

    /// <summary>线圈区原始位值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, bool> CoilValues { get; set; } = [];

    /// <summary>离散输入区原始位值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, bool> DiscreteInputValues { get; set; } = [];

    /// <summary>输入寄存器区原始字值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, ushort> InputRegisterValues { get; set; } = [];

    /// <summary>保持寄存器区原始字值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, ushort> HoldingRegisterValues { get; set; } = [];
}

#endregion

#region 点位脚本配置

/// <summary>点位触发条件比较符</summary>
public enum SimulatorComparisonOperator
{
    /// <summary>等于</summary>
    Equal,

    /// <summary>不等于</summary>
    NotEqual,

    /// <summary>大于</summary>
    GreaterThan,

    /// <summary>大于等于</summary>
    GreaterThanOrEqual,

    /// <summary>小于</summary>
    LessThan,

    /// <summary>小于等于</summary>
    LessThanOrEqual,
}

/// <summary>触发流程步骤类型</summary>
public enum SimulatorPointStepType
{
    /// <summary>写入目标点位</summary>
    Write,

    /// <summary>等待指定毫秒</summary>
    Delay,
}

/// <summary>点位绑定脚本：长期自动随机脚本与触发式同步流程</summary>
public sealed class SimulatedPointScriptConfig
{
    /// <summary>随机变化配置；null 或 Enabled=false 表示不启用</summary>
    public SimulatorRandomChangeConfig? RandomChange { get; set; }

    /// <summary>触发式同步流程列表；按保存顺序评估</summary>
    public List<SimulatedPointTriggerScriptConfig> TriggerScripts { get; set; } = [];

    /// <summary>
    /// v4 兼容触发规则；仅用于加载迁移，保存前由 PollerProjectStore 清空
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SimulatedPointTriggerConfig>? Triggers { get; set; }
}

/// <summary>触发式同步流程：源点位新值满足条件后按步骤顺序执行</summary>
public sealed class SimulatedPointTriggerScriptConfig
{
    /// <summary>流程名称；同一数据点位的触发流程内唯一</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>是否启用流程</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>比较操作符</summary>
    public SimulatorComparisonOperator Operator { get; set; } = SimulatorComparisonOperator.Equal;

    /// <summary>比较值文本；按源点位数据类型解析</summary>
    public string ValueText { get; set; } = "0";

    /// <summary>顺序流程步骤；写入立即执行，延迟步骤等待后继续</summary>
    public List<SimulatedPointStepConfig> Steps { get; set; } = [];
}

/// <summary>触发流程步骤；按 StepType 使用目标写入或延迟字段</summary>
public sealed class SimulatedPointStepConfig
{
    /// <summary>步骤类型</summary>
    public SimulatorPointStepType StepType { get; set; } = SimulatorPointStepType.Write;

    /// <summary>写入目标从站号</summary>
    public byte TargetUnitId { get; set; }

    /// <summary>写入目标区类型</summary>
    public ModbusFunctionCode TargetFunctionCode { get; set; }

    /// <summary>写入目标数据类型；同地址多类型并存时用于消歧</summary>
    public RegisterDataType TargetDataType { get; set; }

    /// <summary>写入目标元素首地址（0 基）</summary>
    public ushort TargetAddress { get; set; }

    /// <summary>写入值表达式；Bool 点位仅允许 True/False/1/0</summary>
    public string ValueExpression { get; set; } = "0";

    /// <summary>延迟毫秒（1-3600000）；0 表示立即进入下一步</summary>
    public int DelayMilliseconds { get; set; }
}

/// <summary>自动运行随机规则模式</summary>
public enum SimulatorRandomChangeMode
{
    /// <summary>在最小值和最大值范围内随机</summary>
    Range,

    /// <summary>在给定值列表中随机</summary>
    Values,
}

/// <summary>点位自动运行规则；运行中按固定间隔生成新值</summary>
public sealed class SimulatorRandomChangeConfig
{
    /// <summary>是否启用自动运行规则</summary>
    public bool Enabled { get; set; }

    /// <summary>随机模式</summary>
    public SimulatorRandomChangeMode Mode { get; set; } = SimulatorRandomChangeMode.Range;

    /// <summary>变化间隔毫秒（100-3600000）</summary>
    public int IntervalMilliseconds { get; set; } = 1000;

    /// <summary>给定值文本；按源点位数据类型解析，逗号分隔</summary>
    public string GivenValuesText { get; set; } = string.Empty;

    /// <summary>数值点位最小值文本</summary>
    public string MinValueText { get; set; } = "0";

    /// <summary>数值点位最大值文本</summary>
    public string MaxValueText { get; set; } = "100";

    /// <summary>Bool 点位 True 概率百分比（0-100）</summary>
    public int TrueProbabilityPercent { get; set; } = 50;
}

/// <summary>v4 触发规则；仅用于加载旧工程并迁移到 TriggerScripts</summary>
public sealed class SimulatedPointTriggerConfig
{
    /// <summary>比较操作符</summary>
    public SimulatorComparisonOperator Operator { get; set; } = SimulatorComparisonOperator.Equal;

    /// <summary>比较值文本；按源点位数据类型解析</summary>
    public string ValueText { get; set; } = "0";

    /// <summary>延迟毫秒（0-3600000）；迁移为延迟步骤</summary>
    public int DelayMilliseconds { get; set; }

    /// <summary>满足条件后执行的动作列表</summary>
    public List<SimulatedPointActionConfig> Actions { get; set; } = [];
}

/// <summary>v4 联动动作；迁移为 Write 步骤</summary>
public sealed class SimulatedPointActionConfig
{
    /// <summary>目标从站号</summary>
    public byte TargetUnitId { get; set; }

    /// <summary>目标区类型</summary>
    public ModbusFunctionCode TargetFunctionCode { get; set; }

    /// <summary>目标数据类型；同地址多类型并存时用于消歧</summary>
    public RegisterDataType TargetDataType { get; set; }

    /// <summary>目标元素首地址（0 基）</summary>
    public ushort TargetAddress { get; set; }

    /// <summary>目标值表达式；Bool 点位仅允许 True/False/1/0</summary>
    public string ValueExpression { get; set; } = "0";
}

#endregion
#region 一键写入脚本配置

/// <summary>一键写入脚本：把不同虚拟 PLC 的点位按可控顺序写入指定值</summary>
public sealed class SimulatorWriteScriptConfig
{
    /// <summary>脚本名称（工程内唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>写入步骤列表；列表顺序即执行顺序，允许同一点位出现多次</summary>
    public List<SimulatorWriteStepConfig> Steps { get; set; } = [];
}

/// <summary>一键写入步骤：引用已配置的类型化点位及其目标值</summary>
public sealed class SimulatorWriteStepConfig
{
    /// <summary>目标虚拟 PLC 名称</summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>目标从站号</summary>
    public byte SlaveId { get; set; }

    /// <summary>目标区类型</summary>
    public ModbusFunctionCode FunctionCode { get; set; }

    /// <summary>目标数据类型；同地址多类型并存时用于消歧</summary>
    public RegisterDataType DataType { get; set; }

    /// <summary>目标元素首地址（0 基）</summary>
    public ushort Address { get; set; }

    /// <summary>写入值文本；Bool 支持 0/1/True/False</summary>
    public string ValueText { get; set; } = string.Empty;
}

#endregion
