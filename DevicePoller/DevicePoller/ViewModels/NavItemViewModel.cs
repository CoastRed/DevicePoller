namespace DevicePoller.ViewModels;

/// <summary>汉堡菜单导航项</summary>
public sealed class NavItemViewModel(string header, ViewModelBase page) : ViewModelBase
{
    /// <summary>菜单标题（已本地化）</summary>
    public string Header { get; } = header;

    /// <summary>菜单对应的页面 ViewModel（经 ViewLocator 路由到 View）</summary>
    public ViewModelBase Page { get; } = page;
}
