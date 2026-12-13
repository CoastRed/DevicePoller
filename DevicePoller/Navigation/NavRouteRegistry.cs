
using DevicePoller.ViewModels.Base;

namespace DevicePoller.Navigation;

/// <summary>
/// 路由键到页面 ViewModel 工厂的注册表,深层页面在此注册
/// 工厂通常从 DI 解析 ViewModel,深层页建议注册为 Transient
/// </summary>
public sealed class NavRouteRegistry
{
    #region 字段与构造

    private readonly Dictionary<string, Func<ViewModelBase>> _factories = new(StringComparer.Ordinal);

    #endregion

    #region 路由注册

    /// <summary>注册路由工厂,重复注册同一路由抛出异常</summary>
    public void Register(string route, Func<ViewModelBase> factory)
    {
        _factories.Add(route, factory);
    }

    /// <summary>解析路由对应的 ViewModel,未注册时抛出明确异常</summary>
    public ViewModelBase Resolve(string route)
    {
        if (!_factories.TryGetValue(route, out var factory))
        {
            throw new InvalidOperationException($"未注册的导航路由: {route}");
        }

        return factory();
    }

    #endregion
}
