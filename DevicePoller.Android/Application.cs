using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Avalonia.Media;
using DevicePoller.Services;

namespace DevicePoller.Android
{
    [Application]
    public class Application : AvaloniaAndroidApplication<App>
    {
        protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        {
            // 平板判定取系统最小宽度（旋转不变）：≥600 dp 视为平板，走桌面外壳与桌面 View；须在 UI 创建前注入
            FormFactor.TabletDetector = () => (Resources?.Configuration?.SmallestScreenWidthDp ?? 0) >= 600;
            // 导入工程后须结束进程重新加载：Activity 重建不会重新读取工程
            App.Configure(new PlatformServices(exitProcess: static () => global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid())));

            // 安卓系统 CJK 回退在 Normal 字重下无法加载字形（小字号中文显示为方块），改为内置 Noto Sans SC 作为首选回退
            return base.CustomizeAppBuilder(builder)
            .WithInterFont()
            .With(new FontManagerOptions
            {
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("avares://DevicePoller.App/Assets/Fonts#Noto Sans SC") },
                ],
            });
        }
    }
}
