using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

public partial class MainView : UserControl
{
    private bool _isResizingWidth;
    private double _resizeStartWidth;
    private double _resizeStartX;
    private bool _isSelectionIndicatorUpdateQueued;
    private string? _lastSelectionIndicatorTransform;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => QueueSelectionIndicatorUpdate();
        LayoutUpdated += (_, _) => QueueSelectionIndicatorUpdate();
    }

    // 配置入口不在功能导航列表内，列表只单向同步选中页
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

    private void OnGroupFlyoutOpened(object? sender, EventArgs e)
    {
        if (sender is Popup popup && DataContext is MainViewModel viewModel)
        {
            var list = FindDescendants<ListBox>(popup).FirstOrDefault(item => item.Classes.Contains("flyoutList"));
            if (list != null)
            {
                list.SelectedItem = viewModel.SelectedNavItem;
            }
        }
    }

    /// <summary>
    /// 悬浮菜单项点击直接导航：flyout 列表的选中值在关闭后仍保留，
    /// 再次点击同一项不会触发 SelectionChanged，必须绕开选中状态
    /// </summary>
    private void OnFlyoutItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Grid { DataContext: NavItemViewModel item } && DataContext is MainViewModel viewModel)
        {
            viewModel.SelectedNavItem = item;
            CloseFlyouts(viewModel);
        }
    }

    /// <summary>悬浮菜单关闭后清空列表选中值：避免残留选中导致下次点击同一项不触发导航</summary>
    private void OnGroupFlyoutClosed(object? sender, EventArgs e)
    {
        if (sender is Popup popup)
        {
            var list = FindDescendants<ListBox>(popup).FirstOrDefault(item => item.Classes.Contains("flyoutList"));
            list?.SelectedItem = null;
        }
    }

    private void OnFlyoutListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 || e.AddedItems[0] is not NavItemViewModel item || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        viewModel.SelectedNavItem = item;
        if (sender is ListBox { DataContext: NavGroupViewModel group })
        {
            group.IsFlyoutOpen = false;
        }
        else
        {
            CloseFlyouts(viewModel);
        }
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
