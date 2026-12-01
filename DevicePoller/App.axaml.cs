using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using DevicePoller.Views;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Microsoft.Extensions.Logging;

namespace DevicePoller;

public partial class App : Application
{
    private static ServiceProvider? services;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var project = MainViewModel.LoadProjectOrDefault();
        ConfigureLogging(project.Log);

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(project);
        serviceCollection.AddSingleton(new LoggingController(LevelSwitch));
        serviceCollection.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(dispose: true);
        });
        serviceCollection.AddSingleton<IProtocolClientFactory>(serviceProvider =>
            new ModbusProtocolClientFactory(
                serviceProvider.GetRequiredService<ILoggerFactory>(),
                project.Log.HexValuesEnabled));
        serviceCollection.AddSingleton<IDialogService, DialogService>();
        serviceCollection.AddSingleton<IThemeService, ThemeService>();
        serviceCollection.AddSingleton<PlcClientViewModel>();
        serviceCollection.AddSingleton<PlcSimulatorViewModel>();
        serviceCollection.AddSingleton<PlcMonitorViewModel>();
        serviceCollection.AddSingleton<ConfigViewModel>();
        serviceCollection.AddSingleton<MainViewModel>();
        services = serviceCollection.BuildServiceProvider();

        // 启动时按工程配置应用主题（模式与品牌色）
        services.GetRequiredService<IThemeService>().Apply(project.Theme.Name);

        var mainViewModel = services.GetRequiredService<MainViewModel>();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = mainViewModel,
            };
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






