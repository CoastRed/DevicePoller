using Serilog.Core;
using Serilog.Events;

namespace DevicePoller.Services;

/// <summary>运行时日志等级控制（界面切换即时生效，持久化由工程文件负责）</summary>
public sealed class LoggingController
{
    #region 字段与构造

    private readonly LoggingLevelSwitch _levelSwitch;

    public LoggingController(LoggingLevelSwitch levelSwitch)
    {
        _levelSwitch = levelSwitch;
    }

    #endregion

    #region 等级切换与解析

    /// <summary>按等级名切换（Verbose/Debug/Information/Warning/Error/Fatal）</summary>
    public void Apply(string levelName)
        => _levelSwitch.MinimumLevel = Parse(levelName);

    /// <summary>等级名解析（非法名称回退 Information）</summary>
    public static LogEventLevel Parse(string levelName)
        => levelName switch
        {
            "Verbose" => LogEventLevel.Verbose,
            "Debug" => LogEventLevel.Debug,
            "Warning" => LogEventLevel.Warning,
            "Error" => LogEventLevel.Error,
            "Fatal" => LogEventLevel.Fatal,
            _ => LogEventLevel.Information,
        };

    /// <summary>可选等级名（UI 下拉）；Verbose 暂无原始帧 hex 实现，当前与 Debug 内容相同</summary>
    public static string[] LevelOptions { get; } = ["Verbose", "Debug", "Information", "Warning", "Error", "Fatal"];

    #endregion
}
