using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Shell;
using DevicePoller.Views.Shell;
using Microsoft.Extensions.DependencyInjection;
using RentADeveloper.ResXLocalization;
using Serilog;
using System.Globalization;

namespace DevicePoller;

/// <summary>应用入口：启动顺序（迁移 → 工程 → 日志 → 服务容器 → 主视图）与窗口生命周期；服务登记见 ServiceRegistration，日志装配见 AppLogging</summary>
public partial class App : Application
{
    private static ServiceProvider? services;
    private bool _serialShutdownCompleted;

    /// <summary>平台壳注入的可选实现；桌面入口在 Avalonia 启动前经 Configure 提供，之后只读</summary>
    public static PlatformServices Platform { get; private set; } = new();

    /// <summary>平台壳在启动前注入实现（Program.Main 中、BuildAvaloniaApp 之前调用）</summary>
    public static void Configure(PlatformServices platform) => Platform = platform;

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
        AppLogging.Configure(project.Log);
        AppLogging.RegisterGlobalExceptionHandlers();
        if (AppPaths.LastMigrationError is { } migrationError)
        {
            Log.ForContext<App>().Warning("旧版用户数据迁移失败，将在用户数据目录重新创建：{Error}", migrationError);
        }

        services = ServiceRegistration.BuildProvider(project, projectStore, AppLogging.LevelSwitch, Platform);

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
                services.GetService<HistoryRecorder>()?.Dispose();
                Log.CloseAndFlush();
                projectStore.Dispose();
            };
            mainViewModel.Config.ExitApplication = async () =>
            {
                await mainViewModel.CleanupSessionsForExitAsync();
                desktop.Shutdown();
            };
            // 主窗口就绪后延迟检查一次更新，不阻塞启动
            _ = mainViewModel.RunStartupUpdateCheckAsync();
            _ = mainViewModel.WarnIfProjectIsNewerAsync();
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

        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime)
        {
            if (Platform.ExitProcess is { } exitProcess)
            {
                mainViewModel.Config.ExitApplication = async () =>
                {
                    await mainViewModel.CleanupSessionsForExitAsync();
                    exitProcess();
                };
            }

            _ = mainViewModel.WarnIfProjectIsNewerAsync();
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

    private static async Task ShutdownSerialAndExitAsync(
        MainViewModel mainViewModel,
        IClassicDesktopStyleApplicationLifetime desktop)
    {
        await mainViewModel.CleanupSessionsForExitAsync();
        Dispatcher.UIThread.Post(() => desktop.Shutdown());
    }
}