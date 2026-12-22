using Avalonia;
using System.ComponentModel;
using DevicePoller.Navigation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using DevicePoller.ViewModels.Shell;
using DevicePoller.Views.Dialogs;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Shell;

public partial class MainView : UserControl
{
    private readonly Dictionary<NavItemViewModel, (NavigationPage Host, PageNavigator Navigator)> _pageHosts = [];
    private INotifyPropertyChanged? _observedViewModel;
    private bool _isResizingWidth;
    private double _resizeStartWidth;

    /// <summary>内容区当前显示的页面宿主，随 SelectedNavItem 切换；宿主按 MainView 实例创建，Activity 重建时新建视图不会复用旧宿主</summary>
    public static readonly StyledProperty<Control?> PageHostContentProperty =
        AvaloniaProperty.Register<MainView, Control?>(nameof(PageHostContent));

    /// <summary>内容区当前显示的页面宿主</summary>
    public Control? PageHostContent
    {
        get => GetValue(PageHostContentProperty);
        set => SetValue(PageHostContentProperty, value);
    }
    private double _resizeStartX;
    private bool _isSelectionIndicatorUpdateQueued;
    private string? _lastSelectionIndicatorTransform;
    private TopLevel? _backSubscribedTopLevel;

    /// <summary>模态覆盖层，移动端对话框 / 确认框的宿主，由 App 在挂载后绑定到 DialogHost</summary>
    internal DialogOverlayLayer DialogLayer => OverlayLayer;

    /// <summary>移动端居中 Toast 宿主（单视图平台的 Toast 由 ToastService 挂载）</summary>
    internal MobileSnackbar Snackbar => SnackbarHost;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => QueueSelectionIndicatorUpdate();
        DataContextChanged += (_, _) =>
        {
            ObserveViewModel();
            UpdatePageHost();
        };
        LayoutUpdated += (_, _) => QueueSelectionIndicatorUpdate();
    }

    // Android 返回键 / 手势：目的地内有二级页面时先弹栈，否则交给系统（退出应用）。
    // BackRequested 以 TopLevel 为源向上冒泡，须订阅在 TopLevel 上而不是本控件
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ObserveViewModel();
        UpdatePageHost();
        CollapsePaneIfNarrow();
        if (TopLevel.GetTopLevel(this) is { } topLevel)
        {
            topLevel.BackRequested += OnBackRequested;
            _backSubscribedTopLevel = topLevel;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty)
        {
            CollapsePaneIfNarrow();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // 解除对单例 ViewModel 的订阅，旧视图不再响应目的地切换，宿主随视图一起释放
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _observedViewModel = null;
        }

        PageHostContent = null;
        _pageHosts.Clear();

        if (_backSubscribedTopLevel is not null)
        {
            _backSubscribedTopLevel.BackRequested -= OnBackRequested;
            _backSubscribedTopLevel = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private async void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        // 覆盖层打开时返回键先交给对话框（表单可能先确认放弃修改），不传给页面返回栈
        if (OverlayLayer.IsOpen)
        {
            e.Handled = true;
            OverlayLayer.RequestCancel();
            return;
        }

        // 卡片菜单（Popup）收到返回键会自行关闭但不标记事件已处理：菜单打开或刚被返回键关闭时不再弹页面栈
        if (MobilePage.IsCardMenuOpen || MobilePage.WasCardMenuClosedJustNow)
        {
            e.Handled = true;
            MobilePage.CloseCardMenu();
            return;
        }

        if (DataContext is not MainViewModel { CanGoBack: true } viewModel)
        {
            return;
        }

        e.Handled = true;
        await viewModel.GoBackAsync();
    }

    // 配置入口不在功能导航列表内，列表只单向同步选中页
    #region 页面宿主

    private void ObserveViewModel()
    {
        if (ReferenceEquals(_observedViewModel, DataContext))
        {
            return;
        }

        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _observedViewModel = DataContext as INotifyPropertyChanged;
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedNavItem))
        {
            UpdatePageHost();
        }
    }

    // 宿主按目的地懒创建并缓存在本视图内；切换目的地后把对应返回栈交给导航服务（返回键 / 深层页面压栈用）
    private void UpdatePageHost()
    {
        if (DataContext is not MainViewModel { SelectedNavItem: { } item } viewModel)
        {
            PageHostContent = null;
            return;
        }

        if (!_pageHosts.TryGetValue(item, out var host))
        {
            host = MainViewModel.CreatePageHost(item.Page);
            _pageHosts[item] = host;
        }

        PageHostContent = host.Host;
        viewModel.ActivateNavigator(host.Navigator);
    }

    #endregion

    // 外壳宽度不足（平板竖屏 / 窄窗口）时自动收起侧栏：展开态会占掉 270 dp，把内容挤到不可用；只在进入窄宽时收一次，用户仍可手动展开
    private void CollapsePaneIfNarrow()
    {
        if (Bounds.Width > 0 && Bounds.Width < NarrowShellWidth
            && DataContext is MainViewModel { IsPaneOpen: true } viewModel)
        {
            viewModel.TogglePaneCommand.Execute(null);
        }
    }

    /// <summary>外壳宽度低于该值时视为窄布局（平板竖屏 800 dp）</summary>
    private const double NarrowShellWidth = 900;

    private void OnNavListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is NavItemViewModel item && DataContext is MainViewModel viewModel)
        {
            viewModel.SelectedNavItem = item;
        }

        QueueSelectionIndicatorUpdate();
    }

    private void OnNavGroupHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { DataContext: NavGroupViewModel group } || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        e.Handled = true;
        Serilog.Log.ForContext<MainView>().Debug("组头点击: {Group} 展开态={Expanded} 侧栏展开={PaneOpen}", group.Header, group.IsExpanded, viewModel.IsPaneOpen);
        foreach (var other in viewModel.NavigationGroups.Where(item => !ReferenceEquals(item, group)))
        {
            other.IsFlyoutOpen = false;
        }

        // 直连菜单点击标题即进入页面，无下级展开与悬浮菜单
        if (group.IsDirectLink)
        {
            if (group.Children.Count > 0)
            {
                viewModel.SelectedNavItem = group.Children[0];
            }

            return;
        }

        if (viewModel.IsPaneOpen)
        {
            group.IsExpanded = !group.IsExpanded;
            return;
        }

        // 收起态点击 PLC 图标直接唤出悬浮二级导航
        group.IsFlyoutOpen = !group.IsFlyoutOpen;
    }

    /// <summary>
    /// 悬浮菜单项按下即导航：悬浮菜单是纯点击菜单，与列表选中状态完全解耦，
    /// 避免选中值残留或 SelectionChanged 不触发导致的切换失效
    /// </summary>
    private void OnFlyoutItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { DataContext: NavItemViewModel item } || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        e.Handled = true;
        Serilog.Log.ForContext<MainView>().Debug("悬浮菜单导航: {Item}", item.Header);
        viewModel.SelectedNavItem = item;
        CloseFlyouts(viewModel);
    }

    private void OnResizeGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isResizingWidth = true;
        _resizeStartWidth = viewModel.PaneWidth;
        _resizeStartX = e.GetPosition(NavigationHost).X;
        e.Pointer.Capture(ResizeGrip);
        e.Handled = true;
    }

    private void OnResizeGripMoved(object? sender, PointerEventArgs e)
    {
        if (!_isResizingWidth || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        viewModel.UpdatePaneWidth(_resizeStartWidth + e.GetPosition(NavigationHost).X - _resizeStartX);
        e.Handled = true;
    }

    private void OnResizeGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        StopResize(e.Pointer);
        e.Handled = true;
    }

    private void OnResizeGripCaptureLost(object? sender, PointerCaptureLostEventArgs e) => StopResize(e.Pointer);

    private void StopResize(IPointer? pointer)
    {
        if (!_isResizingWidth)
        {
            return;
        }

        _isResizingWidth = false;
        pointer?.Capture(null);
    }

    private void QueueSelectionIndicatorUpdate()
    {
        // 布局更新期间直接改尺寸可能再次触发布局，先排队到下一帧避免递归
        if (_isSelectionIndicatorUpdateQueued)
        {
            return;
        }

        _isSelectionIndicatorUpdateQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _isSelectionIndicatorUpdateQueued = false;
            QueueSelectionIndicatorUpdate();
        }, DispatcherPriority.Background);
    }

    private void UpdateSelectionIndicator()
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.IsPaneOpen ||
            viewModel.SelectedNavItem is not { } selectedItem || !viewModel.NavItems.Contains(selectedItem))
        {
            SetSelectionIndicatorOpacity(0);
            _lastSelectionIndicatorTransform = null;
            return;
        }

        Visual? container = FindDescendants<ListBoxItem>(NavPane)
            .FirstOrDefault(item => ReferenceEquals(item.DataContext, selectedItem) &&
                                    item.IsVisible &&
                                    item.Bounds.Height > 1 &&
                                    item.Bounds.Width > 1);

        // 直连菜单没有子项容器，用一级标题行作为指示器宿主
        container ??= FindDescendants<Border>(NavPane)
            .FirstOrDefault(item => item.Classes.Contains("groupHeader") &&
                                    item.DataContext is NavGroupViewModel { IsDirectLink: true } group &&
                                    group.Children.Contains(selectedItem) &&
                                    item.IsVisible &&
                                    item.Bounds.Height > 1 &&
                                    item.Bounds.Width > 1);
        if (container == null)
        {
            SetSelectionIndicatorOpacity(0);
            _lastSelectionIndicatorTransform = null;
            return;
        }

        var origin = container.TranslatePoint(new Point(0, 0), NavPane);
        if (origin is not { } position)
        {
            SetSelectionIndicatorOpacity(0);
            _lastSelectionIndicatorTransform = null;
            return;
        }

        SetSelectionIndicatorSize(container.Bounds.Width, container.Bounds.Height);
        var transformText = $"translate({position.X:0.##}px, {position.Y:0.##}px)";
        if (!string.Equals(_lastSelectionIndicatorTransform, transformText, StringComparison.Ordinal))
        {
            SelectionIndicator.RenderTransform = TransformOperations.Parse(transformText);
            _lastSelectionIndicatorTransform = transformText;
        }

        SetSelectionIndicatorOpacity(1);
    }

    private void SetSelectionIndicatorOpacity(double opacity)
    {
        if (!Math.Abs(SelectionIndicator.Opacity - opacity).Equals(0))
        {
            SelectionIndicator.Opacity = opacity;
        }
    }

    private void SetSelectionIndicatorSize(double width, double height)
    {
        if (Math.Abs(SelectionIndicator.Width - width) > 0.01)
        {
            SelectionIndicator.Width = width;
        }

        if (Math.Abs(SelectionIndicator.Height - height) > 0.01)
        {
            SelectionIndicator.Height = height;
        }
    }

    private static void CloseFlyouts(MainViewModel viewModel)
    {
        foreach (var group in viewModel.NavigationGroups)
        {
            group.IsFlyoutOpen = false;
        }
    }

    private static IEnumerable<T> FindDescendants<T>(Visual? root)
        where T : Visual
    {
        if (root == null)
        {
            yield break;
        }

        foreach (var child in root.GetVisualChildren())
        {
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in FindDescendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
