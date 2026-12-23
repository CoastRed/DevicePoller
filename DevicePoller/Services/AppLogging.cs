using DevicePoller.Core.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace DevicePoller.Services;

/// <summary>诊断日志装配：Serilog 文件 sink、全局等级开关与全局异常兜底；App 启动时调用一次</summary>
public static class AppLogging
{
    /// <summary>Serilog 全局等级开关（设置页切换即时生效）</summary>
    public static LoggingLevelSwitch LevelSwitch { get; private set; } = new(LogEventLevel.Information);

    /// <summary>按工程配置创建文件日志；日志目录在用户数据目录的 logs 下，按天滚动保留 14 个</summary>
    public static void Configure(LogSettings logSettings)
    {
        LevelSwitch = new LoggingLevelSwitch(LoggingController.Parse(logSettings.MinimumLevel));
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(LevelSwitch)
            .WriteTo.File(
                Path.Combine(AppPaths.LogsDirectory, "DevicePoller-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                // 单文件上限 50 MB 后分片；允许多实例共写同一文件，避免第二个实例落到 _001 分片
                fileSizeLimitBytes: 50 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true,
                // 每行带来源类名（静态调用经 ForContext、ILogger 为分类名），便于按来源过滤
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }

    /// <summary>全局异常兜底：未处理异常记 Fatal，未观察的任务异常记 Error 并标记已观察，便于事后从日志文件回溯</summary>
    public static void RegisterGlobalExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.ForContext("SourceContext", nameof(AppLogging)).Fatal(e.ExceptionObject as Exception, "未处理异常，进程即将终止");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.ForContext("SourceContext", nameof(AppLogging)).Error(e.Exception, "未观察的任务异常");
            e.SetObserved();
        };
        // 单视图平台（移动端 / 浏览器）没有桌面 Exit 事件，用进程退出兜底刷新日志
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log.CloseAndFlush();
    }
}