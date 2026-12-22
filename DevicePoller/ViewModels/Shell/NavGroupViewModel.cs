using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.ViewModels.Shell;

/// <summary>汉堡菜单一级导航分组</summary>
public sealed partial class NavGroupViewModel : ViewModelBase
{
    /// <summary>分组标题（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string Header { get; set; }

    /// <summary>分组下的导航项（直连菜单仅含一个页面项）</summary>
    public IReadOnlyList<NavItemViewModel> Children { get; }

    /// <summary>是否为无下级菜单的一级直连菜单（点击标题直接进入页面）</summary>
    public bool IsDirectLink { get; }

    /// <summary>是否为网络调试分组（一级徽章显示图标用）</summary>
    public bool IsSocketGroup => Children.Count > 0 && Children[0].Page is SocketDebugViewModel;

    /// <summary>是否为 PLC 分组（一级徽章显示文字用）</summary>
    public bool IsPlcGroup => !IsDirectLink && !IsSocketGroup;

    /// <summary>单个二级导航项行高（Grid 58 + ListBoxItem 上下外边距 4）</summary>
    public const double SubMenuItemHeight = 62;

    /// <summary>二级菜单展开高度安全余量（避免高 DPI 下裁切底部圆角）</summary>
    public const double SubMenuHeightPadding = 4;

    /// <summary>分组子菜单展开状态</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubMenuHeight))]
    public partial bool IsExpanded { get; set; }

    /// <summary>二级菜单展开后的自然高度（始终恒定，避免动画期间虚拟化或重排导致子项突现）</summary>
    public double SubMenuExpandedHeight => IsDirectLink
        ? 0
        : Children.Count * SubMenuItemHeight + SubMenuHeightPadding;

    /// <summary>二级菜单裁剪容器当前目标高度（在 0 与展开自然高度间过渡）</summary>
    public double SubMenuHeight => IsExpanded ? SubMenuExpandedHeight : 0;

    /// <summary>展开状态变化诊断日志（Debug，排查重复切换导致的动画闪烁）</summary>
    partial void OnIsExpandedChanged(bool value)
        => Serilog.Log.ForContext<NavGroupViewModel>().Debug("分组展开状态: {Group} -> {Expanded}", Header, value);

    /// <summary>收起态悬浮二级菜单显示状态</summary>
    [ObservableProperty]
    public partial bool IsFlyoutOpen { get; set; }

    public NavGroupViewModel(string header, IReadOnlyList<NavItemViewModel> children, bool isDirectLink = false)
    {
        Header = header;
        Children = children;
        IsDirectLink = isDirectLink;
    }
}