using System;
using Avalonia;
using DevicePoller.Desktop.Services;
using HotAvalonia;
using Velopack;

namespace DevicePoller.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // 必须最先执行：处理安装 / 卸载 / 更新完成等启动期钩子命令
        VelopackApp.Build().Run();
        App.SerialPortEnumeratorFactory = static () => new WindowsSerialPortEnumerator();
        App.UpdateServiceFactory = static () => new VelopackUpdateService();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
#if DEBUG
            // 热重载仅用于开发期；Release / Native AOT 发布不启用，避免运行时代码修补与裁剪冲突
            .UseHotReload()
#endif
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}