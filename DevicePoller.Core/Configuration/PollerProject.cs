using DevicePoller.Core.Modbus;


namespace DevicePoller.Core.Configuration;

/// <summary>日志配置（等级持久化于工程文件）</summary>
public sealed class LogSettings
{
    /// <summary>Serilog 最低等级名（Verbose/Debug/Information/Warning/Error/Fatal）</summary>
    public string MinimumLevel { get; set; } = "Information";

    /// <summary>通讯日志是否附带值十六进制（原始帧 hex 需传输层钩子，见 PRD FR-104 说明）</summary>
    public bool HexValuesEnabled { get; set; }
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

    /// <summary>轮询定义；null 表示未配置</summary>
    public PollingConfig? Polling { get; set; }
}

/// <summary>工程文件根模型（一个 JSON = 一个工程）</summary>
public sealed class PollerProject
{
    /// <summary>配置结构版本，用于将来迁移</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>连接列表</summary>
    public List<ConnectionConfig> Connections { get; set; } = [];

    /// <summary>日志配置</summary>
    public LogSettings Log { get; set; } = new();
}
