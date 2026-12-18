using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using DevicePoller.ViewModels.Base;
using System.Windows.Input;

namespace DevicePoller.Views.Mobile;

/// <summary>卡片"更多"菜单项：标题、命令、参数、可用性与危险样式</summary>
public sealed record MobileMenuItem(string Header, ICommand? Command, object? Parameter = null, bool IsEnabled = true, bool IsDangerous = false);

/// <summary>移动端"列表 → 详情"导航辅助：复用目的地已有的 NavigationPage 返回栈，页面内容由 ViewLocator 按形态解析</summary>
public static class MobilePage
{
    /// <summary>从点击事件源找到所在列表项的 DataContext；点击落在按钮等交互元素上时返回 null，避免与按钮操作冲突</summary>
    public static T? FindListItem<T>(object? source)
        where T : class
    {
        if (source is not Visual visual || visual.FindAncestorOfType<Button>() is not null)
        {
            return null;
        }

        return visual.FindAncestorOfType<ListBoxItem>()?.DataContext as T;
    }

    /// <summary>从卡片内按钮等交互元素找到所在列表项的 DataContext（供卡片"更多"按钮使用）</summary>
    public static T? FindItem<T>(object? source)
        where T : class
        => source is Visual visual ? visual.FindAncestorOfType<ListBoxItem>()?.DataContext as T : null;

    /// <summary>在锚点按钮下方弹出卡片操作菜单（点击外部关闭）；命令以强类型从视图代码后置传入，避免反射式跨层绑定</summary>
    public static void ShowCardMenu(Control anchor, params MobileMenuItem[] items)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var item in items)
        {
            var menuItem = new MenuItem
            {
                Command = item.Command,
                CommandParameter = item.Parameter,
                IsEnabled = item.IsEnabled,
            };
            // 危险项用显式红色 TextBlock 作 Header：主题模板对 Header 的悬停 / 禁用前景覆盖不到控件内部
            if (item.IsDangerous && anchor.TryFindResource("StatusRedBrush", out var dangerBrush) && dangerBrush is IBrush brush)
            {
                menuItem.Header = new TextBlock { Text = item.Header, Foreground = brush };
            }
            else
            {
                menuItem.Header = item.Header;
            }

            menu.Items.Add(menuItem);
        }

        menu.ShowAt(anchor);
    }

    /// <summary>把来源控件所在的 NavigationPage 压入一个带标题的新页面；无导航宿主时（设计器 / 单元测试）忽略</summary>
    public static async Task PushAsync(Control source, ViewModelBase viewModel, string? header = null)
    {
        if (source.FindAncestorOfType<ContentPage>()?.Navigation is not { } navigation)
        {
            return;
        }

        await navigation.PushAsync(new ContentPage { Content = viewModel, Header = header }).ConfigureAwait(false);
    }

    /// <summary>弹出来源控件所在的当前页面；无导航宿主时（设计器 / 单元测试）忽略</summary>
    public static Task<Page?> PopAsync(Control source)
        => source.FindAncestorOfType<ContentPage>()?.Navigation is { } navigation
            ? navigation.PopAsync()
            : Task.FromResult<Page?>(null);

    /// <summary>压入一个不带导航栏的全屏内容页（标签筛选这类自带标题带与底栏的选择页）；无导航宿主时忽略</summary>
    public static async Task PushFullscreenAsync(Control source, Control content)
    {
        if (source.FindAncestorOfType<ContentPage>()?.Navigation is not { } navigation)
        {
            return;
        }

        var page = new ContentPage { Content = content };
        NavigationPage.SetHasNavigationBar(page, false);
        await navigation.PushAsync(page).ConfigureAwait(false);
    }
}
