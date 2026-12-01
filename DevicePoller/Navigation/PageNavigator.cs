using Avalonia.Controls;

namespace DevicePoller.Navigation;

/// <summary>基于 Avalonia NavigationPage 的返回栈适配器</summary>
public sealed class PageNavigator(NavigationPage host) : IPageNavigator
{
    #region 公共属性

    /// <inheritdoc />
    public int StackDepth => host.StackDepth;

    /// <inheritdoc />
    public bool CanGoBack => host.CanGoBack;

    #endregion

    #region 返回栈操作

    /// <inheritdoc />
    public async Task PushAsync(Page page)
    {
        await host.PushAsync(page).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Page?> PopAsync()
    {
        return await host.PopAsync().ConfigureAwait(false);
    }

    #endregion
}
