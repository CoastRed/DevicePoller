using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using Semi.Avalonia;
using System.Globalization;

namespace DevicePoller.RenderingTests;

/// <summary>无头渲染宿主：资源与样式清单镜像自 App.axaml，跳过桌面启动流程（数据迁移、数据库、服务容器、窗口）</summary>
public sealed class RenderTestApp : Application
{
    #region 样式与资源清单

    /// <summary>与 App.axaml 的 ResourceInclude 一致；与 RenderHostFidelityTests 共同保证快照代表真实外观</summary>
    public static readonly string[] ResourceSources = ["avares://DevicePoller.App/Themes/Light.axaml"];

    /// <summary>与 App.axaml 的 StyleInclude 一致（Semi 主题另以 SemiTheme 实例加入）</summary>
    public static readonly string[] StyleSources =
    [
        "avares://Semi.Avalonia.DataGrid/Index.axaml",
        "avares://DevicePoller.App/Styles/ButtonStyles.axaml",
        "avares://DevicePoller.App/Styles/ModalStyles.axaml",
        "avares://DevicePoller.App/Styles/ScriptEditorStyles.axaml",
        "avares://DevicePoller.App/Styles/CommonStyles.axaml",
        "avares://DevicePoller.App/Styles/SidebarStyles.axaml",
        "avares://DevicePoller.App/Styles/MobileStyles.axaml",
        "avares://DevicePoller.App/Styles/WindowChromeStyles.axaml",
    ];

    #endregion

    #region 初始化

    public override void Initialize()
    {
        Localizer.Current.RegisterResourceManager(StringsKeys.ResourceManager);
        Localizer.Current.EnumKeyBuilder = LocalizationEnumKeys.Build;
        Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
        AvaloniaXamlLoader.Load(this);

        var baseUri = new Uri("avares://DevicePoller.RenderingTests/");
        foreach (var source in ResourceSources)
        {
            Resources.MergedDictionaries.Add(new ResourceInclude(baseUri) { Source = new Uri(source) });
        }

        DataTemplates.Add(new ViewLocator());
        Styles.Add(new SemiTheme());
        foreach (var source in StyleSources)
        {
            Styles.Add(new StyleInclude(baseUri) { Source = new Uri(source) });
        }
    }

    /// <summary>无头平台 + Skia 真实渲染，字体与桌面端一致</summary>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<RenderTestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();

    #endregion
}