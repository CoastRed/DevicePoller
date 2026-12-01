using Avalonia.Controls;

namespace DevicePoller.Navigation;

/// <summary>
/// 页面返回栈抽象:隔离 Avalonia NavigationPage,便于单元测试伪造栈行为
/// </summary>
public interface IPageNavigator
{
    /// <summary>当前栈中页面数</summary>
    int StackDepth { get; }

    /// <summary>是否可以返回上一页</summary>
    bool CanGoBack { get; }

    /// <summary>将页面压入返回栈</summary>
    Task PushAsync(Page page);

    /// <summary>弹出栈顶页面并返回,栈底不可弹出时返回 null</summary>
    Task<Page?> PopAsync();
}
