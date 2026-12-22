using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Messaging;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Socket;

/// <summary>回复片段行（引用收到的组或固定内容）</summary>
public sealed partial class ReplySegmentViewModel : ViewModelBase
{
    /// <summary>片段类型</summary>
    [ObservableProperty]
    public partial MessageReplySegmentKind Kind { get; set; }

    /// <summary>引用的组序号输入（仅引用类型）</summary>
    [ObservableProperty]
    public partial string GroupIndexText { get; set; } = string.Empty;

    /// <summary>固定内容输入（仅固定类型）</summary>
    [ObservableProperty]
    public partial string LiteralText { get; set; } = string.Empty;

    /// <summary>按示例数据生成的引用示例（如“示例：01”）</summary>
    [ObservableProperty]
    public partial string ExampleText { get; set; } = string.Empty;

    /// <summary>是否为引用类型</summary>
    public bool IsReference => Kind == MessageReplySegmentKind.Reference;

    /// <summary>是否为固定内容类型</summary>
    public bool IsLiteral => Kind == MessageReplySegmentKind.Literal;

    /// <summary>类型变化后刷新输入显隐</summary>
    partial void OnKindChanged(MessageReplySegmentKind value)
    {
        OnPropertyChanged(nameof(IsReference));
        OnPropertyChanged(nameof(IsLiteral));
    }
}
