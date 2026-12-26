using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Core.Logging;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Socket;
using DevicePoller.Core.Socket.TouchSocket;
using DevicePoller.Navigation;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;
using DevicePoller.ViewModels.Socket;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;

namespace DevicePoller.Services;

/// <summary>应用层服务装配：集中登记全部单例，App 只负责启动顺序与窗口生命周期</summary>
public static class ServiceRegistration
{
    /// <summary>
    /// 登记全部应用服务并返回容器：工程与存储为启动期已创建的实例，平台差异经 platform 注入
    /// </summary>
    public static ServiceProvider BuildProvider(PollerProject project, IProjectStore projectStore, LoggingLevelSwitch levelSwitch, PlatformServices platform)
    {
        var services = new ServiceCollection();
        services.AddSingleton(project);
        services.AddSingleton(projectStore);
        services.AddSingleton(new LoggingController(levelSwitch));
        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(dispose: true);
        });
        AddCommunicationServices(services, project, platform);
        AddShellServices(services, platform);
        AddHistoryServices(services);
        AddViewModels(services);
        return services.BuildServiceProvider();
    }

    #region 通讯与协议

    private static void AddCommunicationServices(IServiceCollection services, PollerProject project, PlatformServices platform)
    {
        services.AddSingleton<ISocketSessionFactory>(new TouchSocketSessionFactory());
        services.AddSingleton<ISerialSessionFactory>(new SystemSerialSessionFactory());
        services.AddSingleton<ISerialPortEnumerator>(_ =>
            platform.SerialPortEnumeratorFactory?.Invoke() ?? new SystemSerialPortEnumerator());
        services.AddSingleton<CommunicationTraceHub>();
        services.AddSingleton<IProtocolClientFactory>(serviceProvider =>
            new ModbusProtocolClientFactory(
                serviceProvider.GetRequiredService<ILoggerFactory>(),
                project.Log.HexValuesEnabled,
                traceHub: serviceProvider.GetRequiredService<CommunicationTraceHub>()));
    }

    #endregion

    #region 历史录制

    // 浏览器端无本地数据库，手机端按需求只做超限提示；未登记时监控页按不支持录制处理
    private static void AddHistoryServices(IServiceCollection services)
    {
        if (OperatingSystem.IsBrowser() || FormFactor.DeviceClass == DeviceClass.Phone)
        {
            return;
        }

        services.AddSingleton(serviceProvider => new HistoryRecorder(
            new SqliteHistoryStore(AppPaths.HistoryDatabaseFilePath),
            serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DevicePoller.History")));
    }

    #endregion

    #region 外壳服务

    private static void AddShellServices(IServiceCollection services, PlatformServices platform)
    {
        // 移动端无多窗口：对话框经主视图内的覆盖层呈现，桌面保持独立弹窗
        services.AddSingleton<DialogHost>();
        services.AddSingleton<IDialogHost>(static serviceProvider => serviceProvider.GetRequiredService<DialogHost>());
        services.AddSingleton<IDialogService>(static serviceProvider =>
            FormFactor.IsMobileOS
                ? new MobileDialogService(serviceProvider.GetRequiredService<IDialogHost>())
                : new DialogService());
        services.AddSingleton<ToastService>();
        services.AddSingleton<IToastService>(serviceProvider => serviceProvider.GetRequiredService<ToastService>());
        services.AddSingleton<ClipboardService>();
        services.AddSingleton<IClipboardService>(serviceProvider => serviceProvider.GetRequiredService<ClipboardService>());
        services.AddSingleton<NavRouteRegistry>();
        services.AddSingleton<IShellNavigationService, ShellNavigationService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IUpdateService>(_ => platform.UpdateServiceFactory?.Invoke() ?? new UnsupportedUpdateService());
    }

    #endregion

    #region ViewModel

    private static void AddViewModels(IServiceCollection services)
    {
        services.AddSingleton<PlcClientViewModel>();
        services.AddSingleton<PlcSimulatorViewModel>();
        services.AddSingleton<PlcMonitorViewModel>();
        services.AddSingleton<ConfigViewModel>();
        services.AddSingleton<SocketDebugViewModel>();
        services.AddSingleton<SerialDebugViewModel>();
        services.AddSingleton<MainViewModel>();
    }

    #endregion
}