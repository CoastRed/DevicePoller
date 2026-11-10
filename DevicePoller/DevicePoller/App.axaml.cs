using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using DevicePoller.DebugServices;
using DevicePoller.ViewModels;
using DevicePoller.Views;
using Microsoft.Extensions.DependencyInjection;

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
#if DEBUG
        // 环境变量 DEVICEPOLLER_SIMULATOR=1 时启动内置模拟从站（127.0.0.1:1502）
        if (Environment.GetEnvironmentVariable("DEVICEPOLLER_SIMULATOR") == "1")
        {
            SimulatorHost.EnsureStarted();
        }
#endif

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton<IProtocolClientFactory, ModbusProtocolClientFactory>();
        serviceCollection.AddSingleton<MainViewModel>();
        services = serviceCollection.BuildServiceProvider();

        var mainViewModel = services.GetRequiredService<MainViewModel>();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = mainViewModel,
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
}
