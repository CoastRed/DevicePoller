namespace DevicePoller.Navigation;

/// <summary>
/// 应用外壳导航服务:管理当前一级目的地内的深层页面返回栈
/// 一级目的地切换由侧栏 SelectedNavItem 驱动,服务仅负责目的地内部的压栈与返回
/// </summary>
public interface IShellNavigationService
{
    /// <summary>当前目的地是否可以返回上一页</summary>
    bool CanGoBack { get; }

    /// <summary>标记当前活动目的地的返回栈(侧栏切换目的地时调用)</summary>
    void Activate(IPageNavigator navigator);

    /// <summary>按路由压入深层页面,parameter 透传给 INavigationAware.OnNavigatedTo</summary>
    Task PushAsync(string route, object? parameter = null);

    /// <summary>返回上一页,栈底时静默忽略</summary>
    Task GoBackAsync();
}
