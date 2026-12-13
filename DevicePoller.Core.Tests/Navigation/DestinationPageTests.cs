using Avalonia.Animation;
using Avalonia.Controls;
using DevicePoller.Navigation;
using Xunit;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.Core.Tests.Navigation;

public sealed class DestinationPageTests
{
    [Fact]
    public async Task 压栈时转发OnNavigatedTo并透传参数()
    {
        var navigator = CreateNavigator();
        var vm = new NavigationAwareStubViewModel();

        await navigator.PushAsync(new DestinationPage(vm) { Parameter = "参数" });

        Assert.Contains("NavigatedTo", vm.Calls);
        Assert.Equal("参数", vm.LastParameter);
    }

    [Fact]
    public async Task 弹栈时依次触发NavigatingFrom与NavigatedFrom()
    {
        var navigator = CreateNavigator();
        var vm = new NavigationAwareStubViewModel();
        await navigator.PushAsync(new DestinationPage(vm));

        await navigator.PopAsync();

        var navigatedFromIndex = vm.Calls.IndexOf("NavigatedFrom");
        var navigatingFromIndex = vm.Calls.IndexOf("NavigatingFrom");
        Assert.NotEqual(-1, navigatingFromIndex);
        Assert.NotEqual(-1, navigatedFromIndex);
        Assert.True(navigatingFromIndex < navigatedFromIndex, "NavigatingFrom 应先于 NavigatedFrom");
    }

    [Fact]
    public async Task NavigatingFrom设置Cancel后导航中断()
    {
        var navigator = CreateNavigator();
        var vm = new NavigationAwareStubViewModel { CancelNavigation = true };
        await navigator.PushAsync(new DestinationPage(vm));
        Assert.Equal(2, navigator.StackDepth);

        await navigator.PopAsync();

        Assert.Equal(2, navigator.StackDepth);
        Assert.DoesNotContain("NavigatedFrom", vm.Calls);
    }

    /// <summary>创建仅含根页的返回栈,关闭过渡动画避免依赖视觉树</summary>
    private static IPageNavigator CreateNavigator()
    {
        var host = new NavigationPage
        {
            Content = new DestinationPage(new ViewModelStub()),
            PageTransition = null,
        };
        return new PageNavigator(host);
    }

    private sealed class ViewModelStub : ViewModelBase
    {
    }
}
