using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.Views.Mobile;

/// <summary>移动端“列表 → 详情”导航辅助：复用目的地已有的 NavigationPage 返回栈，页面内容由 ViewLocator 按形态解析</summary>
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

    /// <summary>把来源控件所在的 NavigationPage 压入一个带标题的新页面；无导航宿主时（设计器 / 单元测试）忽略</summary>
    public static async Task PushAsync(Control source, ViewModelBase viewModel, string? header = null)
    {
        if (source.FindAncestorOfType<ContentPage>()?.Navigation is not { } navigation)
        {
            return;
        }

        await navigation.PushAsync(new ContentPage { Content = viewModel, Header = header }).ConfigureAwait(false);
    }
}