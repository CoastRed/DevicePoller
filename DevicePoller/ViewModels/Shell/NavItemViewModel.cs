using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Navigation;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.ViewModels.Shell;

/// <summary>汉堡菜单导航项</summary>
public sealed partial class NavItemViewModel : ViewModelBase
{
    /// <summary>菜单标题（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string Header { get; set; }

    /// <summary>抽屉展开态的菜单说明（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string Description { get; set; }

    /// <summary>菜单对应的页面 ViewModel（经 ViewLocator 路由到 View）</summary>
    public ViewModelBase Page { get; }

    /// <summary>目的地返回栈宿主（MainViewModel 构造时创建，内容区实际显示对象）</summary>
    public NavigationPage? PageHost { get; internal set; }

    /// <summary>目的地返回栈适配器（供导航服务操作当前活动目的地）</summary>
    public IPageNavigator? Navigator { get; internal set; }

    /// <summary>是否为 PLC 客户端页（导航图标切换用）</summary>
    public bool IsClientPage => Page is PlcClientViewModel;

    /// <summary>是否为 PLC 模拟器页（导航图标切换用）</summary>
    public bool IsSimulatorPage => Page is PlcSimulatorViewModel;

    /// <summary>是否为 PLC 点位监控页（导航图标切换用）</summary>
    public bool IsMonitorPage => Page is PlcMonitorViewModel;

    /// <summary>是否为设置页（导航图标切换用）</summary>
    public bool IsConfigPage => Page is ConfigViewModel;

    /// <summary>是否为网络调试页（导航图标切换用）</summary>
    public bool IsSocketPage => Page is SocketDebugViewModel;

    /// <summary>是否为串口调试页（导航图标切换用）</summary>
    public bool IsSerialPage => Page is SerialDebugViewModel;

    /// <summary>菜单在分组内的序号（用于依次展开动画）</summary>
    public int MenuIndex { get; }

    /// <summary>是否为分组内第 1 个菜单（用于依次展开动画）</summary>
    public bool IsEnterStage0 => MenuIndex == 0;

    /// <summary>是否为分组内第 2 个菜单（用于依次展开动画）</summary>
    public bool IsEnterStage1 => MenuIndex == 1;

    /// <summary>是否为分组内第 3 个菜单（用于依次展开动画）</summary>
    public bool IsEnterStage2 => MenuIndex == 2;

    public NavItemViewModel(string header, string description, ViewModelBase page, int menuIndex = 0)
    {
        Header = header;
        Description = description;
        Page = page;
        MenuIndex = menuIndex;
    }
}