using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using System.Globalization;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views;
using DevicePoller.Views.Plc;
using DevicePoller.Views.Settings;
using DevicePoller.Views.Socket;
using Serilog.Core;
using Xunit;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;

namespace DevicePoller.Core.Tests.ViewModels.Shell;

/// <summary>外壳与路由测试；FormFactor 覆盖为静态状态，与 FormFactorTests 串行执行</summary>
[Collection("FormFactor")]
public sealed class MainViewModelTests
{
    [Fact]
    public void 导航菜单_PLC归纳为一级分组且设置直连无下级()
    {
        var main = CreateMain();

        Assert.Equal(3, main.NavigationGroups.Count);

        var plcGroup = Assert.Single(main.NavigationGroups, item => item.Header == "PLC");
        Assert.False(plcGroup.IsExpanded);
        Assert.Equal(new[] { main.NavItems[0], main.NavItems[1], main.NavItems[2] }, plcGroup.Children);

        var settingsGroup = Assert.Single(main.NavigationGroups, item => item.IsDirectLink);
        Assert.True(settingsGroup.IsDirectLink);

        var settingsItem = Assert.Single(settingsGroup.Children);
        Assert.Same(main.Config, settingsItem.Page);
        Assert.Equal(6, main.NavItems.Count);
        var commGroup = Assert.Single(main.NavigationGroups, item => item.IsSocketGroup);
        Assert.Equal(LangStrings.Get("Main_CommGroup"), commGroup.Header);
        Assert.Equal(2, commGroup.Children.Count);
        var socketItem = main.NavItems[3];
        var serialItem = main.NavItems[4];
        Assert.Same(main.SocketDebug, socketItem.Page);
        Assert.Same(main.SerialDebug, serialItem.Page);
        Assert.Same(settingsItem, main.NavItems[5]);

        Assert.Same(main.NavItems[0].Page, main.SelectedNavItem?.Page);
    }

    [Fact]
    public void 侧边栏_展开收起与拖宽保持同步()
    {
        var main = CreateMain();
        var plcGroup = main.NavigationGroups.Single(item => item.Header == "PLC");

        main.TogglePaneCommand.Execute(null);

        Assert.True(main.IsPaneOpen);
        Assert.All(main.NavigationGroups, group => Assert.False(group.IsExpanded));
        Assert.Equal(MainViewModel.DefaultPaneWidth, main.PaneWidth);
        Assert.Equal(MainViewModel.DefaultPaneWidth, main.ExpandedPaneWidth);

        plcGroup.IsExpanded = true;
        main.UpdatePaneWidth(350);

        Assert.Equal(350, main.PaneWidth);
        Assert.Equal(350, main.ExpandedPaneWidth);

        main.TogglePaneCommand.Execute(null);

        Assert.False(main.IsPaneOpen);
        Assert.False(plcGroup.IsExpanded);
        Assert.Equal(MainViewModel.CollapsedPaneWidth, main.PaneWidth);
        Assert.Equal(350, main.ExpandedPaneWidth);

        main.TogglePaneCommand.Execute(null);
        Assert.All(main.NavigationGroups, group => Assert.False(group.IsExpanded));
        main.UpdatePaneWidth(500);

        Assert.Equal(MainViewModel.MaxPaneWidth, main.PaneWidth);
    }

    [Fact]
    public void 侧边栏_展开态选中子菜单保留侧栏用于指示器()
    {
        var main = CreateMain();

        main.TogglePaneCommand.Execute(null);
        main.SelectedNavItem = main.NavItems[1];

        Assert.True(main.IsPaneOpen);
        Assert.Equal(main.ExpandedPaneWidth, main.PaneWidth);
    }

    [Fact]
    public void 侧边栏_收起态选中子菜单后保持收起并关闭悬浮菜单()
    {
        var main = CreateMain();
        var plcGroup = main.NavigationGroups.Single(item => item.Header == "PLC");

        plcGroup.IsFlyoutOpen = true;
        main.SelectedNavItem = main.NavItems[1];

        Assert.False(main.IsPaneOpen);
        Assert.False(plcGroup.IsFlyoutOpen);
        Assert.Equal(MainViewModel.CollapsedPaneWidth, main.PaneWidth);
    }

    [Fact]
    public void 选中设置菜单_切换到配置页()
    {
        var main = CreateMain();
        var settingsItem = main.NavItems[^1];

        main.SelectedNavItem = settingsItem;

        Assert.Same(settingsItem, main.SelectedNavItem);
        Assert.Same(main.Config, main.SelectedNavItem?.Page);
    }

    [Fact]
    public void 语言热切换_刷新主导航标题与说明()
    {
        var main = CreateMain();
        var originalCulture = Localizer.Current.CurrentCulture;

        try
        {
            Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
            var chineseClientTitle = main.NavItems[0].Header;

            Localizer.Current.CurrentCulture = CultureInfo.GetCultureInfo("en");

            Assert.NotEqual(chineseClientTitle, main.NavItems[0].Header);
            Assert.Equal(LangStrings.Get("Main_TabClient"), main.NavItems[0].Header);
            Assert.Equal(LangStrings.Get("Main_ClientDescription"), main.NavItems[0].Description);
            Assert.Equal(LangStrings.Get("Main_CommGroup"), main.NavigationGroups[1].Header);
            Assert.Equal(LangStrings.Get("Main_TabSerial"), main.SerialDebugNavItem?.Header);
            Assert.Equal(LangStrings.Get("Main_Settings"), main.NavItems[^1].Header);
        }
        finally
        {
            Localizer.Current.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void 二级菜单目标高度_按分组展开态与子项数精确计算()
    {
        var main = CreateMain();
        var plcGroup = main.NavigationGroups.Single(item => item.IsPlcGroup);
        var settingsGroup = main.NavigationGroups.Single(item => item.IsDirectLink);
        var notified = new List<string?>();
        plcGroup.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        var expectedHeight = plcGroup.Children.Count * NavGroupViewModel.SubMenuItemHeight
            + NavGroupViewModel.SubMenuHeightPadding;
        Assert.Equal(expectedHeight, plcGroup.SubMenuExpandedHeight);
        Assert.Equal(0, plcGroup.SubMenuHeight);

        plcGroup.IsExpanded = true;

        Assert.Equal(expectedHeight, plcGroup.SubMenuHeight);
        Assert.Contains(nameof(NavGroupViewModel.SubMenuHeight), notified);

        plcGroup.IsExpanded = false;
        Assert.Equal(0, plcGroup.SubMenuHeight);

        settingsGroup.IsExpanded = true;
        Assert.Equal(0, settingsGroup.SubMenuExpandedHeight);
        Assert.Equal(0, settingsGroup.SubMenuHeight);
    }

    [Fact]
    public void ViewLocator_所有页面ViewModel均已显式登记路由()
    {
        var main = CreateMain();

        // Native AOT 下 ViewLocator 不再使用反射，漏登记会导致页面显示 NotFound 占位，此处守护
        var pageTypes = main.NavItems
            .Select(item => item.Page.GetType())
            .Append(typeof(MainViewModel))
            .Append(typeof(ConnectionViewModel))
            .Distinct();

        foreach (var vmType in pageTypes)
        {
            Assert.True(ViewLocator.IsRegistered(vmType), $"页面 ViewModel 未登记路由: {vmType.FullName}");
        }
    }


    [Fact]
    public async Task 启动检查更新_确认后跳转设置页并开始下载()
    {
        var stub = new StubUpdateService { CheckResult = new UpdateCheckResult(UpdateState.UpdateAvailable, "0.3.0") };
        var dialog = new NullDialogService { UpdatePromptResult = true };
        var main = CreateMain(updateService: stub, dialogService: dialog);

        await main.RunStartupUpdateCheckAsync(TimeSpan.Zero);

        Assert.Same(main.Config, main.SelectedNavItem?.Page);
        Assert.Equal(1, stub.DownloadCount);
        Assert.Equal(UpdateState.ReadyToRestart, main.Config.UpdateStatus);
    }

    [Fact]
    public async Task 启动检查更新_选择稍后不下载且关闭自动检查后不再检查()
    {
        var stub = new StubUpdateService { CheckResult = new UpdateCheckResult(UpdateState.UpdateAvailable, "0.3.0") };
        var main = CreateMain(updateService: stub, dialogService: new NullDialogService());

        await main.RunStartupUpdateCheckAsync(TimeSpan.Zero);
        Assert.Equal(0, stub.DownloadCount);
        Assert.Equal(UpdateState.UpdateAvailable, main.Config.UpdateStatus);

        main.Config.IsAutoUpdateCheckEnabled = false;
        await main.RunStartupUpdateCheckAsync(TimeSpan.Zero);
        Assert.Equal(1, stub.CheckCount);
    }

    [Fact]
    public void ViewLocator_按设备档位解析视图_仅手机档使用移动视图()
    {
        // 手机档：登记了移动 View 的页面取移动路由，未登记的沿用桌面 View
        Assert.Equal(typeof(PlcClientMobileView), ViewLocator.GetViewType(typeof(PlcClientViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(ConnectionMobileView), ViewLocator.GetViewType(typeof(ConnectionViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(PlcMonitorMobileView), ViewLocator.GetViewType(typeof(PlcMonitorViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(PlcSimulatorMobileView), ViewLocator.GetViewType(typeof(PlcSimulatorViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(SocketDebugMobileView), ViewLocator.GetViewType(typeof(SocketDebugViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(MonitorGroupMobileView), ViewLocator.GetViewType(typeof(MonitorGroupViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(MonitorPointMobileView), ViewLocator.GetViewType(typeof(MonitorPointRow), DeviceClass.Phone));
        Assert.Equal(typeof(SocketSessionMobileView), ViewLocator.GetViewType(typeof(SocketSessionViewModel), DeviceClass.Phone));
        Assert.Equal(typeof(PlcSimulatorPlcMobileView), ViewLocator.GetViewType(typeof(VirtualPlcViewModel), DeviceClass.Phone));
        Assert.Null(ViewLocator.GetViewType(typeof(ConfigViewModel), DeviceClass.Phone));

        // 平板与桌面：始终走桌面路由，平板复用桌面 View 并由容器查询加固
        Assert.Equal(typeof(PlcClientView), ViewLocator.GetViewType(typeof(PlcClientViewModel), DeviceClass.Tablet));
        Assert.Equal(typeof(PlcMonitorView), ViewLocator.GetViewType(typeof(PlcMonitorViewModel), DeviceClass.Tablet));
        Assert.Equal(typeof(ConnectionView), ViewLocator.GetViewType(typeof(ConnectionViewModel), DeviceClass.Tablet));
        Assert.Equal(typeof(ConnectionView), ViewLocator.GetViewType(typeof(ConnectionViewModel), DeviceClass.Desktop));
        Assert.Equal(typeof(PlcClientView), ViewLocator.GetViewType(typeof(PlcClientViewModel), DeviceClass.Desktop));
        Assert.Equal(typeof(ConfigView), ViewLocator.GetViewType(typeof(ConfigViewModel), DeviceClass.Desktop));
        Assert.False(ViewLocator.HasMobileView(typeof(ConfigViewModel)));
        Assert.True(ViewLocator.IsRegistered(typeof(MonitorPointRow)));
    }

    [Fact]
    public void 外壳布局_手机档为顶栏加底部Tab_平板隐藏拖宽把手_桌面不变()
    {
        try
        {
            FormFactor.DeviceClassOverride = DeviceClass.Phone;
            var phone = CreateMain();
            Assert.True(phone.IsPhoneShell);
            Assert.False(phone.IsTouchShell);

            FormFactor.DeviceClassOverride = DeviceClass.Tablet;
            var tablet = CreateMain();
            Assert.False(tablet.IsPhoneShell);
            Assert.True(tablet.IsTouchShell);
            tablet.IsPaneOpen = true;
            Assert.False(tablet.CanResizePane);

            FormFactor.DeviceClassOverride = DeviceClass.Desktop;
            var desktop = CreateMain();
            Assert.False(desktop.IsPhoneShell);
            Assert.False(desktop.IsTouchShell);
            desktop.IsPaneOpen = true;
            Assert.True(desktop.CanResizePane);
        }
        finally
        {
            FormFactor.DeviceClassOverride = null;
        }
    }
    [Fact]
    public void 配置页变更日志设置_保存工程时保留等级与hex开关()
    {
        var store = new StubProjectStore();
        var main = CreateMain(projectStore: store);

        main.Config.LogLevel = "Warning";
        main.Config.HexValuesEnabled = true;
        main.SaveProjectCommand.Execute(null);

        Assert.NotNull(store.LastSaved);
        Assert.Equal("Warning", store.LastSaved.Log.MinimumLevel);
        Assert.True(store.LastSaved.Log.HexValuesEnabled);
    }

    [Fact]
    public void 切换主题_保存工程时保留主题()
    {
        var store = new StubProjectStore();
        var main = CreateMain(projectStore: store);

        main.Config.Theme = "Dark";

        Assert.Equal("Dark", store.LastSaved?.Theme.Name);
    }

    private static MainViewModel CreateMain(IUpdateService? updateService = null, IDialogService? dialogService = null, StubProjectStore? projectStore = null)
    {
        var project = new PollerProject();
        var factory = new StubProtocolClientFactory();
        var client = new PlcClientViewModel(factory, new NullDialogService(), project);
        var simulator = new PlcSimulatorViewModel(new NullDialogService(), project);
        var monitor = new PlcMonitorViewModel(factory, client, project, new NullDialogService());
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), project, new StubThemeService(), updateService ?? new StubUpdateService());

        return new MainViewModel(client, simulator, monitor, config, project, projectStore ?? new StubProjectStore(), dialogService: dialogService);
    }
}
