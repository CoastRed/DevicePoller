using System.Text.RegularExpressions;
using Xunit;

namespace DevicePoller.RenderingTests;

/// <summary>渲染宿主保真守卫：RenderTestApp 引入的资源 / 样式 / 主题 / ViewLocator 必须与 App.axaml 完全一致，否则快照不代表真实外观</summary>
public sealed class RenderHostFidelityTests
{
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

    [Fact]
    public void 渲染宿主的样式与资源清单与_App_一致()
    {
        var app = File.ReadAllText(Path.Combine(RepoRoot, "DevicePoller", "App.axaml"));

        var expected = Regex.Matches(app, @"<(?:Style|Resource)Include\s+Source=""([^""]+)""").Select(m => m.Groups[1].Value).ToList();
        var actual = RenderTestApp.ResourceSources.Concat(RenderTestApp.StyleSources).ToList();
        Assert.Equal(expected, actual);

        Assert.Contains("<semi:SemiTheme />", app);
        Assert.Contains("<local:ViewLocator />", app);
    }
}