using DevicePoller.Navigation;
using Xunit;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.Core.Tests.Navigation;

public sealed class ShellNavigationServiceTests
{
    [Fact]
    public async Task PushAsync_未激活目的地时抛出明确异常()
    {
        var service = new ShellNavigationService(new NavRouteRegistry());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PushAsync("detail"));

        Assert.Contains("尚未激活", exception.Message);
    }

    [Fact]
    public async Task PushAsync_未注册路由时抛出明确异常()
    {
        var service = new ShellNavigationService(new NavRouteRegistry());
        service.Activate(new FakePageNavigator());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PushAsync("unknown"));

        Assert.Contains("未注册的导航路由", exception.Message);
    }

    [Fact]
    public async Task PushAsync_压入深层页面且参数透传到页面()
    {
        var (service, navigator, registry) = await CreateActivatedService();
        var stub = new NavigationAwareStubViewModel();
        registry.Register("detail", () => stub);

        await service.PushAsync("detail", "参数值");

        Assert.Equal(2, navigator.StackDepth);
        Assert.True(service.CanGoBack);
        var pushedPage = Assert.IsType<DestinationPage>(await navigator.PopAsync());
        Assert.Equal("参数值", pushedPage.Parameter);
    }

    [Fact]
    public async Task GoBackAsync_返回后栈深恢复且CanGoBack为false()
    {
        var (service, navigator, registry) = await CreateActivatedService();
        registry.Register("detail", () => new NavigationAwareStubViewModel());
        await service.PushAsync("detail");

        await service.GoBackAsync();

        Assert.Equal(1, navigator.StackDepth);
        Assert.False(service.CanGoBack);
    }

    [Fact]
    public async Task GoBackAsync_栈底时静默忽略()
    {
        var (service, navigator, _) = await CreateActivatedService();

        await service.GoBackAsync();

        Assert.Equal(1, navigator.StackDepth);
    }

    [Fact]
    public async Task Activate_切换目的地后导航指向新栈()
    {
        var (service, _, _) = await CreateActivatedService();
        var otherNavigator = new FakePageNavigator();

        service.Activate(otherNavigator);

        Assert.False(service.CanGoBack);
    }

    /// <summary>创建已激活首屏栈的服务(栈底为根页,栈深 1)</summary>
    private static async Task<(ShellNavigationService Service, FakePageNavigator Navigator, NavRouteRegistry Registry)> CreateActivatedService()
    {
        var registry = new NavRouteRegistry();
        var service = new ShellNavigationService(registry);
        var navigator = new FakePageNavigator();
        await navigator.PushAsync(new DestinationPage(new ViewModelStub()));
        service.Activate(navigator);
        return (service, navigator, registry);
    }

    private sealed class ViewModelStub : ViewModelBase
    {
    }
}



