using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using System.Globalization;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using DevicePoller.Services;
using Serilog.Core;
using Xunit;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;

namespace DevicePoller.Core.Tests.ViewModels.Shell;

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
    public void ViewLocator_所有页面ViewModel均可按命名空间约定解析到对应视图()
    {
        var main = CreateMain();
        var uiAssembly = typeof(MainViewModel).Assembly;
        var viewModelTypes = main.NavItems
            .Select(item => item.Page.GetType())
            .Append(typeof(MainViewModel))
            .Append(typeof(ConnectionViewModel))
            .Distinct();

        foreach (var vmType in viewModelTypes)
        {
            var expectedViewName = vmType.FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
            var viewType = uiAssembly.GetType(expectedViewName);
            Assert.NotNull(viewType);
            Assert.True(typeof(Avalonia.Controls.Control).IsAssignableFrom(viewType));
        }
    }

    private static MainViewModel CreateMain()
    {
        var project = new PollerProject();
        var factory = new StubProtocolClientFactory();
        var client = new PlcClientViewModel(factory, new NullDialogService(), project);
        var simulator = new PlcSimulatorViewModel(new NullDialogService(), project);
        var monitor = new PlcMonitorViewModel(factory, client, project, new NullDialogService());
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), project, new StubThemeService());

        return new MainViewModel(client, simulator, monitor, config, project);
    }
}
