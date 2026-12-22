using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Messaging;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Socket;

/// <summary>快捷指令新增草稿（快捷指令页内联表单）</summary>
public sealed partial class QuickCommandDraftViewModel : ViewModelBase
{
    /// <summary>模式选项（文本/十六进制，按当前语言生成）</summary>
    public IReadOnlyList<SocketScriptModeOption> ModeOptions { get; }

    /// <summary>选中的模式</summary>
    [ObservableProperty]
    public partial SocketScriptModeOption? SelectedMode { get; set; }

    /// <summary>文本模式下的字符编码</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    /// <summary>指令名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>指令内容（按模式解析）</summary>
    [ObservableProperty]
    public partial string Content { get; set; }

    /// <summary>发送附加校验模式</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>校验错误信息</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; }

    /// <summary>当前编码模式（文本/十六进制）</summary>
    public bool UseHex => SelectedMode?.UseHex ?? false;

    /// <summary>是否为文本模式（仅文本模式显示文本编码下拉）</summary>
    public bool IsTextMode => !UseHex;

    partial void OnSelectedModeChanged(SocketScriptModeOption? value)
    {
        OnPropertyChanged(nameof(UseHex));
        OnPropertyChanged(nameof(IsTextMode));
    }

    /// <summary>创建空白草稿（默认文本模式）</summary>
    public QuickCommandDraftViewModel()
    {
        ModeOptions =
        [
            new SocketScriptModeOption(false, LangStrings.Get("Socket_TagText")),
            new SocketScriptModeOption(true, LangStrings.Get("Socket_TagHex")),
        ];
        SelectedMode = ModeOptions[0];
        Name = string.Empty;
        Content = string.Empty;
        ErrorMessage = string.Empty;
    }

    /// <summary>从已有快捷指令装载草稿（编辑表单）</summary>
    public void LoadFrom(SocketScriptItemViewModel source)
    {
        Name = source.Name;
        Content = source.Content;
        SelectedMode = ModeOptions.First(option => option.UseHex == source.UseHex);
        TextEncoding = source.TextEncoding;
        ChecksumMode = source.ChecksumMode;
        TerminatorMode = source.TerminatorMode;
        ErrorMessage = string.Empty;
    }

    /// <summary>重置为空白草稿</summary>
    public void Reset()
    {
        Name = string.Empty;
        Content = string.Empty;
        SelectedMode = ModeOptions[0];
        TextEncoding = TextEncodingKind.Utf8;
        ChecksumMode = SendChecksumMode.None;
        TerminatorMode = SendTerminatorMode.None;
        ErrorMessage = string.Empty;
    }

    /// <summary>校验草稿；通过返回 null，失败返回错误资源键</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            return "Script_ErrorName";
        }

        return string.IsNullOrWhiteSpace(Content) ? "Script_ErrorContent" : null;
    }
}
