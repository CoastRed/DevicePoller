using Avalonia.Controls;

namespace DevicePoller.Navigation;

/// <summary>
/// 页面 ViewModel 生命周期感知接口:由 <see cref="DestinationPage"/> 把 Page 生命周期转发给 DataContext
/// </summary>
public interface INavigationAware
{
    /// <summary>即将离开当前页面,把 args.Cancel 置为 true 可阻止导航</summary>
    void OnNavigatingFrom(NavigatingFromEventArgs args);

    /// <summary>已成为活动页面,parameter 为压栈时透传的导航参数</summary>
    void OnNavigatedTo(object? parameter);

    /// <summary>已离开当前页面</summary>
    void OnNavigatedFrom(NavigatedFromEventArgs args);
}
