using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Avalonia.Media;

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
            // 安卓系统 CJK 回退在 Normal 字重下无法加载字形（小字号中文显示为方块），改为内置 Noto Sans SC 作为首选回退
            return base.CustomizeAppBuilder(builder)
            .WithInterFont()
            .With(new FontManagerOptions
            {
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("avares://DevicePoller.Android/Fonts#Noto Sans SC") },
                ],
            });
        }
    }
}
