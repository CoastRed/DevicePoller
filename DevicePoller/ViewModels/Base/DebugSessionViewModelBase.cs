using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Messaging;

namespace DevicePoller.ViewModels.Base;

/// <summary>
/// 通讯调试会话（Socket / 串口）共享基类：工程变更通知与随工程保存的发送选项
/// 选项变化一律通知外壳保存工程，派生类的差异行为经 OnSendOptionsChanged 等虚钩子补充
/// </summary>
public abstract partial class DebugSessionViewModelBase : LocalizationAwareViewModelBase
{
    #region 工程变更通知

    /// <summary>配置发生需要持久化变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    protected void RaiseProjectChanged() => ProjectChanged?.Invoke(this, EventArgs.Empty);

    #endregion

    #region 发送选项

    /// <summary>文本编码选项（仅文本模式生效）</summary>
    public static IReadOnlyList<TextEncodingKind> TextEncodingOptions { get; } =
        [TextEncodingKind.Utf8, TextEncodingKind.Gbk, TextEncodingKind.Ascii];

    /// <summary>发送附加校验模式选项</summary>
    public static IReadOnlyList<SendChecksumMode> ChecksumOptions { get; } =
    [
        SendChecksumMode.None,
        SendChecksumMode.Crc16Modbus,
        SendChecksumMode.Crc16Ccitt,
        SendChecksumMode.Crc16X25,
        SendChecksumMode.Sum8,
        SendChecksumMode.XorBcc,
        SendChecksumMode.Lrc,
    ];

    /// <summary>发送附加结束符模式选项</summary>
    public static IReadOnlyList<SendTerminatorMode> TerminatorOptions { get; } =
    [
        SendTerminatorMode.None,
        SendTerminatorMode.Cr,
        SendTerminatorMode.Lf,
        SendTerminatorMode.Crlf,
    ];

    /// <summary>发送附加校验模式（随工程保存）</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（随工程保存）</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（按当前编码模式解析，随工程保存）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomSuffix))]
    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>是否有自定义尾串（控制清除按钮显示）</summary>
    public bool HasCustomSuffix => !string.IsNullOrEmpty(CustomSuffix);

    /// <summary>文本收发字符编码（默认 UTF-8，切换后仅对后续收发生效，随工程保存）</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    partial void OnChecksumModeChanged(SendChecksumMode value)
    {
        RaiseProjectChanged();
        OnSendOptionsChanged();
    }

    partial void OnTerminatorModeChanged(SendTerminatorMode value)
    {
        RaiseProjectChanged();
        OnSendOptionsChanged();
    }

    partial void OnCustomSuffixChanged(string value)
    {
        RaiseProjectChanged();
        OnSendOptionsChanged();
    }

    partial void OnTextEncodingChanged(TextEncodingKind value) => RaiseProjectChanged();

    /// <summary>校验 / 结束符 / 自定义尾串变化后的派生扩展点（如刷新发送栏摘要）；默认无操作</summary>
    protected virtual void OnSendOptionsChanged()
    {
    }

    #endregion
}