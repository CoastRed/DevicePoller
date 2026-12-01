namespace DevicePoller.ViewModels;

/// <summary>汉堡菜单导航项</summary>
public sealed class NavItemViewModel(string header, string description, ViewModelBase page, int menuIndex = 0) : ViewModelBase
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

    /// <summary>是否为设置页（导航图标切换用）</summary>
    public bool IsConfigPage => Page is ConfigViewModel;

    /// <summary>菜单在分组内的序号（用于依次展开动画）</summary>
    public int MenuIndex { get; } = menuIndex;

    /// <summary>是否为分组内第 1 个菜单（用于依次展开动画）</summary>
    public bool IsEnterStage0 => MenuIndex == 0;

    /// <summary>是否为分组内第 2 个菜单（用于依次展开动画）</summary>
    public bool IsEnterStage1 => MenuIndex == 1;

    /// <summary>是否为分组内第 3 个菜单（用于依次展开动画）</summary>
    public bool IsEnterStage2 => MenuIndex == 2;
}
