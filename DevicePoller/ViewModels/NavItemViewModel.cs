namespace DevicePoller.ViewModels;

/// <summary>汉堡菜单导航项</summary>
public sealed class NavItemViewModel(string header, string description, ViewModelBase page) : ViewModelBase
{
    /// <summary>菜单标题（已本地化）</summary>
    public string Header { get; } = header;

    /// <summary>抽屉展开态的菜单说明（已本地化）</summary>
    public string Description { get; } = description;

    /// <summary>菜单对应的页面 ViewModel（经 ViewLocator 路由到 View）</summary>
    public ViewModelBase Page { get; } = page;

    /// <summary>是否为 PLC 客户端页（导航图标切换用）</summary>
    public bool IsClientPage => Page is PlcClientViewModel;

    /// <summary>是否为 PLC 模拟器页（导航图标切换用）</summary>
    public bool IsSimulatorPage => Page is PlcSimulatorViewModel;

    /// <summary>是否为 PLC 点位监控页（导航图标切换用）</summary>
    public bool IsMonitorPage => Page is PlcMonitorViewModel;
}