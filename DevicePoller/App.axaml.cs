using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Socket;
using DevicePoller.Core.Socket.TouchSocket;
using DevicePoller.Localization;
using DevicePoller.Navigation;
using DevicePoller.Services;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RentADeveloper.ResXLocalization;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Globalization;

namespace DevicePoller;

public partial class App : Application
{
    private static ServiceProvider? services;
    private bool _serialShutdownCompleted;

    /// <summary>可选平台串口枚举器工厂（桌面入口注入 Windows 友好名实现，其他端使用 Core 默认实现）</summary>
    public static Func<ISerialPortEnumerator>? SerialPortEnumeratorFactory { get; set; }

    /// <summary>可选自动更新服务工厂（桌面入口注入 Velopack 实现，其他端回退为不支持）</summary>
    public static Func<IUpdateService>? UpdateServiceFactory { get; set; }

    public override void Initialize()
    {
        Localizer.Current.RegisterResourceManager(StringsKeys.ResourceManager);
        Localizer.Current.EnumKeyBuilder = LocalizationEnumKeys.Build;
        // 中性 Strings.resx 为中文，运行时默认显示中文
        Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        // DevTools 依赖桌面窗口；移动端 DEBUG 下连接 DevTools 实例失败会抛出未处理异常导致闪退，仅桌面端附加
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            this.AttachDeveloperTools();
        }
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // 旧版把工程与日志放在程序目录旁，先迁移到用户数据目录；工程存储按平台创建（原生端 SQLite，数据库为空时自动导入旧版 JSON）
        AppPaths.MigrateLegacyUserData(Environment.CurrentDirectory, AppContext.BaseDirectory);
        var projectStore = ProjectStoreFactory.CreateDefault();
        var project = projectStore.Load();

        // 语言偏好必须先于任何 ViewModel 构造恢复，避免启动阶段出现混合文案
        Localizer.Current.CurrentCulture = string.IsNullOrWhiteSpace(project.Language)
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(project.Language);
        ConfigureLogging(project.Log);
        RegisterGlobalExceptionHandlers();
        if (AppPaths.LastMigrationError is { } migrationError)
        {
            Log.ForContext<App>().Warning("旧版用户数据迁移失败，将在用户数据目录重新创建：{Error}", migrationError);
        }

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(project);
        serviceCollection.AddSingleton<IProjectStore>(projectStore);
        serviceCollection.AddSingleton(new LoggingController(LevelSwitch));
        serviceCollection.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(dispose: true);
        });
        serviceCollection.AddSingleton<ISocketSessionFactory>(new TouchSocketSessionFactory());
        serviceCollection.AddSingleton<ISerialSessionFactory>(new SystemSerialSessionFactory());
        serviceCollection.AddSingleton<ISerialPortEnumerator>(_ =>
            SerialPortEnumeratorFactory?.Invoke() ?? new SystemSerialPortEnumerator());
        serviceCollection.AddSingleton<IProtocolClientFactory>(serviceProvider =>
            new ModbusProtocolClientFactory(
                serviceProvider.GetRequiredService<ILoggerFactory>(),
                project.Log.HexValuesEnabled));
        // 移动端无多窗口：对话框经主视图内的覆盖层呈现，桌面保持独立弹窗
        serviceCollection.AddSingleton<DialogHost>();
        serviceCollection.AddSingleton<IDialogHost>(static serviceProvider => serviceProvider.GetRequiredService<DialogHost>());
        serviceCollection.AddSingleton<IDialogService>(static serviceProvider =>
            FormFactor.IsMobileOS
                ? new MobileDialogService(serviceProvider.GetRequiredService<IDialogHost>())
                : new DialogService());
        serviceCollection.AddSingleton<ToastService>();
        serviceCollection.AddSingleton<IToastService>(serviceProvider => serviceProvider.GetRequiredService<ToastService>());
        serviceCollection.AddSingleton<ClipboardService>();
        serviceCollection.AddSingleton<IClipboardService>(serviceProvider => serviceProvider.GetRequiredService<ClipboardService>());
        serviceCollection.AddSingleton<NavRouteRegistry>();
        serviceCollection.AddSingleton<IShellNavigationService, ShellNavigationService>();
        serviceCollection.AddSingleton<IThemeService, ThemeService>();
        serviceCollection.AddSingleton<PlcClientViewModel>();
        serviceCollection.AddSingleton<PlcSimulatorViewModel>();
        serviceCollection.AddSingleton<PlcMonitorViewModel>();
        serviceCollection.AddSingleton<IUpdateService>(_ => UpdateServiceFactory?.Invoke() ?? new UnsupportedUpdateService());
        serviceCollection.AddSingleton<ConfigViewModel>();
        serviceCollection.AddSingleton<SocketDebugViewModel>();
        serviceCollection.AddSingleton<SerialDebugViewModel>();
        serviceCollection.AddSingleton<MainViewModel>();
        services = serviceCollection.BuildServiceProvider();

        // 启动时按工程配置应用主题
        services.GetRequiredService<IThemeService>().Apply(project.Theme.Name);

        var mainViewModel = services.GetRequiredService<MainViewModel>();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = mainViewModel,
            };
            services.GetRequiredService<ToastService>().Install(desktop.MainWindow);
            services.GetRequiredService<ClipboardService>().Install(desktop.MainWindow);
            // 退出前刷新日志并释放数据库连接（ShutdownRequested 已先完成工程保存）
            desktop.Exit += (_, _) =>
            {
                Log.CloseAndFlush();
                projectStore.Dispose();
            };
            // 主窗口就绪后延迟检查一次更新，不阻塞启动
            _ = mainViewModel.RunStartupUpdateCheckAsync();
            desktop.ShutdownRequested += (s, e) =>
            {
                // 退出前保存工程并在存在活动串口或落盘任务时异步安全收尾，避免阻塞 UI 或锁死端口
                mainViewModel.SaveProjectCommand.Execute(null);
                if (!_serialShutdownCompleted && (mainViewModel.SerialDebug.Sessions.Any(static session => session.IsActive || session.IsFileLogging) || mainViewModel.SocketDebug.Sessions.Any(static session => session.IsFileLogging)))
                {
                    e.Cancel = true;
                    _serialShutdownCompleted = true;
                    _ = ShutdownSerialAndExitAsync(mainViewModel, desktop);
                }
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime singleViewFactoryApplicationLifetime)
        {
            singleViewFactoryApplicationLifetime.MainViewFactory = () =>
            {
                var view = new MainView { DataContext = mainViewModel };
                ConfigureMainView(view);
                return view;
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            var mainView = new MainView { DataContext = mainViewModel };
            singleViewPlatform.MainView = mainView;
            ConfigureMainView(mainView);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>单视图平台（Android / iOS / 浏览器）：主视图挂载后安装 Toast 与剪贴板并绑定对话框覆盖层；Activity 重建新建主视图时再次挂载</summary>
    private void ConfigureMainView(MainView view)
    {
        var provider = services ?? throw new InvalidOperationException("服务容器未就绪，无法挂载主视图");
        var dialogHost = provider.GetRequiredService<DialogHost>();
        view.AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(view) is { } host)
            {
                provider.GetRequiredService<ToastService>().Install(host, view.Snackbar);
                provider.GetRequiredService<ClipboardService>().Install(host);
            }

            dialogHost.Attach(view.DialogLayer);
        };
        view.DetachedFromVisualTree += (_, _) => dialogHost.Detach(view.DialogLayer);
    }

    /// <summary>Serilog 全局等级开关（界面切换即时生效）</summary>
    public static LoggingLevelSwitch LevelSwitch { get; private set; } = new(LogEventLevel.Information);

    private static async Task ShutdownSerialAndExitAsync(
        MainViewModel mainViewModel,
        IClassicDesktopStyleApplicationLifetime desktop)
    {
        await mainViewModel.CleanupSessionsForExitAsync();
        Dispatcher.UIThread.Post(() => desktop.Shutdown());
    }

    /// <summary>全局异常兜底：未处理异常记 Fatal，未观察的任务异常记 Error 并标记已观察，便于事后从日志文件回溯</summary>
    private static void RegisterGlobalExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.ForContext<App>().Fatal(e.ExceptionObject as Exception, "未处理异常，进程即将终止");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.ForContext<App>().Error(e.Exception, "未观察的任务异常");
            e.SetObserved();
        };
        // 单视图平台（移动端 / 浏览器）没有桌面 Exit 事件，用进程退出兜底刷新日志
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log.CloseAndFlush();
    }

    private static void ConfigureLogging(LogSettings logSettings)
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
}