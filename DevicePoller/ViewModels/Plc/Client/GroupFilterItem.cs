using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>分组筛选项：分组名与勾选状态（多选过滤）</summary>
public sealed partial class GroupFilterItem : ViewModelBase
{
    /// <summary>分组显示名（未分组连接随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>是否为未分组桶（与真实分组名区分）</summary>
    public bool IsUngrouped { get; }

    /// <summary>是否勾选（勾选即纳入筛选结果）</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public GroupFilterItem(string name, bool isUngrouped)
    {
        Name = name;
        IsUngrouped = isUngrouped;
    }

    /// <summary>语言热切换后刷新未分组显示名</summary>
    internal void RefreshLocalization()
    {
        if (IsUngrouped)
        {
            Name = LangStrings.Get("Group_Ungrouped");
        }
    }
}
