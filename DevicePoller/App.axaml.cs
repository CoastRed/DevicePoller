using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Socket;
using DevicePoller.Core.Socket.TouchSocket;
using DevicePoller.Localization;
using DevicePoller.Navigation;
using DevicePoller.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RentADeveloper.ResXLocalization;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using System.Globalization;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Shell;

namespace DevicePoller;

public partial class App : Application
{
    private static ServiceProvider? services;

    public override void Initialize()
    {
        Localizer.Current.RegisterResourceManager(StringsKeys.ResourceManager);
        Localizer.Current.EnumKeyBuilder = LocalizationEnumKeys.Build;
        // 中性 Strings.resx 为中文，运行时默认显示中文
        Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var project = MainViewModel.LoadProjectOrDefault();

        // 语言偏好必须先于任何 ViewModel 构造恢复，避免启动阶段出现混合文案
        Localizer.Current.CurrentCulture = string.IsNullOrWhiteSpace(project.Language)
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(project.Language);
        ConfigureLogging(project.Log);

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(project);
        serviceCollection.AddSingleton(new LoggingController(LevelSwitch));
        serviceCollection.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(dispose: true);
        });
        serviceCollection.AddSingleton<ISocketSessionFactory>(new TouchSocketSessionFactory());
        serviceCollection.AddSingleton<IProtocolClientFactory>(serviceProvider =>
            new ModbusProtocolClientFactory(
                serviceProvider.GetRequiredService<ILoggerFactory>(),
                project.Log.HexValuesEnabled));
        serviceCollection.AddSingleton<IDialogService, DialogService>();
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
        serviceCollection.AddSingleton<ConfigViewModel>();
        serviceCollection.AddSingleton<SocketDebugViewModel>();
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
            desktop.ShutdownRequested += (s, e) =>
            {
                // 退出前保存工程（连接、轮询、日志等级）
                mainViewModel.SaveProjectCommand.Execute(null);
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime singleViewFactoryApplicationLifetime)
        {
            singleViewFactoryApplicationLifetime.MainViewFactory = () => new MainView { DataContext = mainViewModel };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView
            {
                DataContext = mainViewModel,
            };
            singleViewPlatform.MainView.AttachedToVisualTree += (s, e) =>
            {
                if (s is Visual visual && TopLevel.GetTopLevel(visual) is { } host)
                {
                    services.GetRequiredService<ToastService>().Install(host);
                    services.GetRequiredService<ClipboardService>().Install(host);
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Serilog 全局等级开关（界面切换即时生效）</summary>
    public static LoggingLevelSwitch LevelSwitch { get; private set; } = new(LogEventLevel.Information);

    private static void ConfigureLogging(LogSettings logSettings)
    {
        LevelSwitch = new LoggingLevelSwitch(LoggingController.Parse(logSettings.MinimumLevel));
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(LevelSwitch)
            .WriteTo.File(
                "logs/DevicePoller-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();
    }
}






