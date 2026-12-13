using Avalonia.Controls;
using DevicePoller.Navigation;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.Core.Tests.Navigation;

/// <summary>内存伪造返回栈,模拟 NavigationPage 的压栈/弹栈行为</summary>
public sealed class FakePageNavigator : IPageNavigator
{
    #region 字段与构造

    private readonly List<Page> _stack = [];

    #endregion

    #region 公共属性

    /// <inheritdoc />
    public int StackDepth => _stack.Count;

    /// <inheritdoc />
    public bool CanGoBack => _stack.Count > 1;

    #endregion

    #region 返回栈操作

    /// <inheritdoc />
    public Task PushAsync(Page page)
    {
        _stack.Add(page);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<Page?> PopAsync()
    {
        if (_stack.Count <= 1)
        {
            return Task.FromResult<Page?>(null);
        }

        var top = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        return Task.FromResult<Page?>(top);
    }

    #endregion
}

/// <summary>记录生命周期调用顺序与导航参数的测试 ViewModel</summary>
public sealed class NavigationAwareStubViewModel : ViewModelBase, INavigationAware
{
    /// <summary>生命周期调用记录(按发生顺序)</summary>
    public List<string> Calls { get; } = [];

    /// <summary>OnNavigatedTo 收到的导航参数</summary>
    public object? LastParameter { get; private set; }

    /// <summary>置为 true 时 OnNavigatingFrom 阻止导航</summary>
    public bool CancelNavigation { get; set; }

    /// <inheritdoc />
    public void OnNavigatingFrom(NavigatingFromEventArgs args)
    {
        Calls.Add("NavigatingFrom");
        if (CancelNavigation)
        {
            args.Cancel = true;
        }
    }

    /// <inheritdoc />
    public void OnNavigatedTo(object? parameter)
    {
        Calls.Add("NavigatedTo");
        LastParameter = parameter;
    }

    /// <inheritdoc />
    public void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        Calls.Add("NavigatedFrom");
    }
}
