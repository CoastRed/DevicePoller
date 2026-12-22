using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>标签筛选项：标签名与勾选状态（多选过滤）</summary>
public sealed partial class TagFilterItem : ViewModelBase
{
    /// <summary>标签名</summary>
    public string Name { get; }

    /// <summary>是否勾选（勾选即纳入筛选结果）</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public TagFilterItem(string name)
    {
        Name = name;
    }
}
