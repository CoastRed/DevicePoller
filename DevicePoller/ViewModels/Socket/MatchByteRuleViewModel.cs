using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Socket;

/// <summary>字节匹配条件行（第 N 组 = 两位十六进制）</summary>
public sealed partial class MatchByteRuleViewModel : ViewModelBase
{
    /// <summary>组序号输入（1 基）</summary>
    [ObservableProperty]
    public partial string GroupIndexText { get; set; } = string.Empty;

    /// <summary>期望值输入（两位十六进制）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; } = string.Empty;
}
