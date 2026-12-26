using DevicePoller.Core.Modbus;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Socket;
using System.Text.Json.Serialization;

namespace DevicePoller.Core.Configuration;

/// <summary>日志配置（等级持久化于工程文件）</summary>
public sealed class LogSettings
{
    /// <summary>Serilog 最低等级名（Verbose/Debug/Information/Warning/Error/Fatal）</summary>
    public string MinimumLevel { get; set; } = "Information";

    /// <summary>通讯日志是否附带值十六进制（原始帧 hex 需传输层钩子，见 PRD FR-104 说明）</summary>
    public bool HexValuesEnabled { get; set; }
}

/// <summary>历史记录保留配置（本机偏好）</summary>
public sealed class HistorySettings
{
    /// <summary>保留天数</summary>
    public int RetentionDays { get; set; } = 7;

    /// <summary>历史库容量上限（MB）</summary>
    public int MaxSizeMb { get; set; } = 500;
}

/// <summary>自动更新配置（持久化于工程文件）</summary>
public sealed class UpdateSettings
{
    /// <summary>启动时是否自动检查更新</summary>
    public bool AutoCheckEnabled { get; set; } = true;
}

/// <summary>连接配置（含绑定轮询）</summary>
public sealed class ConnectionConfig
{
    /// <summary>连接显示名</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>所属分组名（空表示未分组）</summary>
    public string Group { get; set; } = string.Empty;

    /// <summary>连接参数</summary>
    public ModbusConnectionSettings Settings { get; set; } = new();

    /// <summary>只读模式：禁止对该连接发出任何写请求</summary>
    public bool IsReadOnly { get; set; }

    /// <summary>轮询时是否合并相邻点位为一个请求（连接页与监控页共用）</summary>
    public bool MergeReads { get; set; } = true;

    /// <summary>合并时允许跨过的未配置地址数</summary>
    public int MergeGap { get; set; }

    /// <summary>轮询定义；null 表示未配置</summary>
    public PollingConfig? Polling { get; set; }
}

/// <summary>监控点位定义（含标签；绑定的连接名标签由界面按分组自动附加，不可删除）</summary>
public sealed class MonitorPointConfig
{
    /// <summary>点位名称（可为空，仅用于展示）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>从站号（RTU 站点号，TCP 下为 Unit Id，默认 1）</summary>
    public byte SlaveId { get; set; } = 1;

    /// <summary>读取功能码（仅允许四个读功能码，决定读取区）</summary>
    public ModbusFunctionCode FunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; set; }

    /// <summary>解码数据类型</summary>
    public RegisterDataType DataType { get; set; } = RegisterDataType.Int16;

    /// <summary>用户标签（不含连接名标签；逗号分隔展示）</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>倍率：显示值 = 原始值 × 倍率 + 偏移</summary>
    public decimal Scale { get; set; } = 1m;

    /// <summary>偏移</summary>
    public decimal Offset { get; set; }

    /// <summary>单位</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>显示小数位；null 表示按数值本身显示</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Decimals { get; set; }

    /// <summary>位号 0～15（仅 16 位寄存器）；null 表示按整个值解析</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BitIndex { get; set; }

    /// <summary>枚举映射文本，如 "0=停止, 1=运行"</summary>
    public string EnumMap { get; set; } = string.Empty;

    /// <summary>监控运行时是否录制该点位</summary>
    public bool IsRecorded { get; set; }

    /// <summary>下限（工程值）；null 表示不检查</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? LowLimit { get; set; }

    /// <summary>上限（工程值）；null 表示不检查</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? HighLimit { get; set; }

    /// <summary>按点位的区与类型整理后的换算配置</summary>
    public PointValueTransform ToTransform() => new PointValueTransform
    {
        Scale = Scale,
        Offset = Offset,
        Unit = Unit,
        Decimals = Decimals,
        BitIndex = BitIndex,
        EnumMap = EnumMap,
    }.Normalize(FunctionCode, DataType);

    /// <summary>写入换算配置（工程导出用）</summary>
    public void SetTransform(PointValueTransform transform)
    {
        Scale = transform.Scale;
        Offset = transform.Offset;
        Unit = transform.Unit;
        Decimals = transform.Decimals;
        BitIndex = transform.BitIndex;
        EnumMap = transform.EnumMap;
    }
}

/// <summary>监控点位分组（绑定一个已保存连接，点位为一次性复制的独立副本）</summary>
public sealed class MonitorGroupConfig
{
    /// <summary>绑定的连接名（对应 ConnectionConfig.Name）</summary>
    public string ConnectionName { get; set; } = string.Empty;

    /// <summary>监控点位列表</summary>
    public List<MonitorPointConfig> Points { get; set; } = [];
}

/// <summary>监控页一键写入脚本（引用监控点位并按步骤顺序写入）</summary>
public sealed class MonitorWriteScriptConfig
{
    /// <summary>脚本名称（工程内唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>写入步骤列表；列表顺序即执行顺序，允许同一点位出现多次</summary>
    public List<MonitorWriteStepConfig> Steps { get; set; } = [];
}

/// <summary>监控页一键写入步骤：引用监控点位及其目标值</summary>
public sealed class MonitorWriteStepConfig
{
    /// <summary>目标连接名（对应 MonitorGroupConfig.ConnectionName）</summary>
    public string ConnectionName { get; set; } = string.Empty;

    /// <summary>目标从站号</summary>
    public byte SlaveId { get; set; }

    /// <summary>目标区类型（读取功能码，决定写入区）</summary>
    public ModbusFunctionCode FunctionCode { get; set; }

    /// <summary>目标数据类型；同地址多类型并存时用于消歧</summary>
    public RegisterDataType DataType { get; set; }

    /// <summary>目标元素首地址（0 基）</summary>
    public ushort Address { get; set; }

    /// <summary>写入值文本；Bool 支持 0/1/True/False</summary>
    public string ValueText { get; set; } = string.Empty;
}
/// <summary>工程文件根模型（一个 JSON = 一个工程）</summary>
public sealed class PollerProject
{
    /// <summary>配置结构版本：5 = 模拟器触发式点位流程（v3 点位继续加载，旧于 v3 丢弃模拟器数据）</summary>
    public int SchemaVersion { get; set; } = 5;

    /// <summary>连接列表</summary>
    public List<ConnectionConfig> Connections { get; set; } = [];

    /// <summary>监控点位分组列表（PLC点位监控页，独立于连接轮询配置）</summary>
    public List<MonitorGroupConfig> MonitorGroups { get; set; } = [];

    /// <summary>监控页一键写入脚本列表（PLC点位监控页，按步骤顺序写入监控点位）</summary>
    public List<MonitorWriteScriptConfig> MonitorWriteScripts { get; set; } = [];

    /// <summary>模拟器配置（PLC模拟器页，虚拟 PLC / 数据点位 / 从站原始值）</summary>
    public SimulatorConfig Simulator { get; set; } = new();

    /// <summary>界面语言设置；空表示中性中文，如 en 表示英文</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>日志配置</summary>
    public LogSettings Log { get; set; } = new();

    /// <summary>主题配置</summary>
    public ThemeSettings Theme { get; set; } = new();

    /// <summary>自动更新配置</summary>
    public UpdateSettings Update { get; set; } = new();

    /// <summary>历史记录保留配置</summary>
    public HistorySettings History { get; set; } = new();

    /// <summary>网络调试会话列表（网络调试页，持久化会话参数与预设消息）</summary>
    public List<SocketSessionConfig> SocketSessions { get; set; } = [];

    /// <summary>串口调试会话列表（串口调试页，持久化串口参数与预设脚本）</summary>
    public List<SerialSessionConfig> SerialSessions { get; set; } = [];
}

/// <summary>网络调试会话配置（含预设发送消息）</summary>
public sealed class SocketSessionConfig
{
    /// <summary>会话显示名</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>所属分组名（空表示未分组）</summary>
    public string Group { get; set; } = string.Empty;

    /// <summary>会话参数</summary>
    public SocketSessionSettings Settings { get; set; } = new();

    /// <summary>预设发送消息列表</summary>
    public List<SocketPresetMessageConfig> PresetMessages { get; set; } = [];
}

/// <summary>网络调试预设发送消息（脚本条目）</summary>
public sealed class SocketPresetMessageConfig
{
    /// <summary>消息显示名</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>消息内容（按 UseHex 决定编码解析方式）</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>内容按十六进制解析</summary>
    public bool UseHex { get; set; }

    /// <summary>文本模式下的字符编码（仅 UseHex 为 false 时生效，旧配置缺省默认 UTF-8）</summary>
    public TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    /// <summary>脚本类型（旧配置缺字段默认手动脚本）</summary>
    public DebugScriptType ScriptType { get; set; } = DebugScriptType.Manual;

    /// <summary>是否启用（定时与自动回复脚本连接后自动生效）</summary>
    public bool Enabled { get; set; }

    /// <summary>定时发送间隔毫秒（定时脚本专用，最小 100）</summary>
    public int IntervalMilliseconds { get; set; }

    /// <summary>自动回复匹配规则类型（自动回复脚本专用）</summary>
    public DebugMatchType MatchType { get; set; } = DebugMatchType.Prefix;

    /// <summary>自动回复匹配内容（自动回复脚本专用，空为未配置）</summary>

    public string MatchPattern { get; set; } = string.Empty;



    /// <summary>自动回复分组匹配规则（十六进制脚本专用，如 "1=01, 3=03"，空为未配置）</summary>

    public string GroupMatchRules { get; set; } = string.Empty;



    /// <summary>是否启用自动回复数据长度匹配（十六进制脚本专用）</summary>

    public bool MatchLengthEnabled { get; set; }



    /// <summary>自动回复数据长度匹配值（字节数精确相等）</summary>

    public int MatchLength { get; set; }

    /// <summary>发送附加校验模式（脚本级）</summary>
    public SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（脚本级）</summary>
    public SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（脚本级，按模式解析且不参与校验）</summary>
    public string CustomSuffix { get; set; } = string.Empty;

    /// <summary>自动回复延时毫秒（0~5000，仅自动回复脚本使用）</summary>
    public int ReplyDelayMilliseconds { get; set; }
}

/// <summary>串口调试会话配置（含预设发送脚本）</summary>
public sealed class SerialSessionConfig
{
    /// <summary>会话显示名</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>所属分组名（空表示未分组）</summary>
    public string Group { get; set; } = string.Empty;

    /// <summary>串口会话参数</summary>
    public SerialSessionSettings Settings { get; set; } = new();

    /// <summary>预设发送脚本列表（与网络调试共用模型）</summary>
    public List<SocketPresetMessageConfig> PresetMessages { get; set; } = [];
}
