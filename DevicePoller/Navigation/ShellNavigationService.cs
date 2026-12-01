using DevicePoller.ViewModels;

namespace DevicePoller.Navigation;

/// <summary>应用外壳导航服务实现:驱动当前活动目的地内部的深层页面返回栈</summary>
public sealed class ShellNavigationService(NavRouteRegistry routeRegistry) : IShellNavigationService
{
    #region 字段与构造

    private IPageNavigator? _activeNavigator;

    #endregion

    #region 公共属性

    /// <inheritdoc />
    public bool CanGoBack => _activeNavigator?.CanGoBack ?? false;

    #endregion

    #region 导航操作

    /// <inheritdoc />
    public void Activate(IPageNavigator navigator)
    {
        _activeNavigator = navigator;
    }

    /// <inheritdoc />
    public async Task PushAsync(string route, object? parameter = null)
    {
        var navigator = _activeNavigator
            ?? throw new InvalidOperationException("尚未激活任何导航目的地,无法压入深层页面");
        var viewModel = routeRegistry.Resolve(route);
        await navigator.PushAsync(new DestinationPage(viewModel) { Parameter = parameter }).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task GoBackAsync()
    {
        if (_activeNavigator is not { } navigator || !navigator.CanGoBack)
        {
            return;
        }

        await navigator.PopAsync().ConfigureAwait(false);
    }

    #endregion
}
