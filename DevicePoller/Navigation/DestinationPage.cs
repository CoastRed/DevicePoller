using Avalonia.Controls;
using Avalonia.Media;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.Navigation;

/// <summary>
/// 目的地页面包装:承载页面 ViewModel,隐藏内置导航栏,
/// 并把 Page 生命周期事件转发给实现 INavigationAware 的 DataContext
/// </summary>
public sealed class DestinationPage : ContentPage
{
    #region 字段与构造

    /// <summary>压栈时透传的导航参数,供 INavigationAware.OnNavigatedTo 使用</summary>
    public object? Parameter { get; init; }

    /// <summary>默认透明背景：覆盖 ContentPage 主题底色，让内容宿主层透明</summary>
    public DestinationPage(ViewModelBase viewModel)
    {
        Background = Brushes.Transparent;
        DataContext = viewModel;
        Content = viewModel;
        NavigationPage.SetHasNavigationBar(this, false);
    }

    #endregion

    #region 生命周期转发

    /// <inheritdoc />
    protected override void OnNavigatingFrom(NavigatingFromEventArgs args)
    {
        base.OnNavigatingFrom(args);
        (DataContext as INavigationAware)?.OnNavigatingFrom(args);
    }

    /// <inheritdoc />
    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);
        (DataContext as INavigationAware)?.OnNavigatedTo(Parameter);
    }

    /// <inheritdoc />
    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        (DataContext as INavigationAware)?.OnNavigatedFrom(args);
    }

    #endregion
}
