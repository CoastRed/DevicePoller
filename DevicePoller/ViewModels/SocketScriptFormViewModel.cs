using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>脚本模式选项（文本/十六进制）</summary>
public sealed record SocketScriptModeOption(bool UseHex, string Label);

/// <summary>脚本抽屉表单（新建与编辑共用；校验通过后由宿主保存）</summary>
public sealed partial class SocketScriptFormViewModel : ViewModelBase
{
    /// <summary>脚本类型选项（手动脚本仅由快捷指令创建）</summary>
    public static IReadOnlyList<SocketScriptType> ScriptTypeOptions { get; } =
        [SocketScriptType.Timed, SocketScriptType.AutoReply];

    /// <summary>匹配规则类型选项</summary>
    public static IReadOnlyList<SocketMatchType> MatchTypeOptions { get; } =
        [SocketMatchType.Prefix, SocketMatchType.Full, SocketMatchType.Contains];

    /// <summary>模式选项（文本/十六进制，按当前语言生成）</summary>
    public IReadOnlyList<SocketScriptModeOption> ModeOptions { get; }

    /// <summary>选中的模式</summary>
    [ObservableProperty]
    public partial SocketScriptModeOption? SelectedMode { get; set; }

    /// <summary>保存请求（宿主校验并落库）</summary>
    public event EventHandler? SaveRequested;

    /// <summary>取消请求（宿主关闭抽屉）</summary>
    public event EventHandler? CancelRequested;

    /// <summary>校验错误信息</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; }

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>脚本类型（新建默认定时）</summary>
    [ObservableProperty]
    public partial SocketScriptType ScriptType { get; set; } = SocketScriptType.Timed;

    /// <summary>是否启用（定时与自动回复脚本连接后自动生效）</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; }

    /// <summary>脚本内容（按模式解析）</summary>
    [ObservableProperty]
    public partial string Content { get; set; }

    /// <summary>定时发送间隔毫秒（文本输入，仅定时脚本可见）</summary>
    [ObservableProperty]
    public partial string IntervalText { get; set; }

    /// <summary>自动回复匹配规则类型（仅自动回复脚本可见）</summary>
    [ObservableProperty]
    public partial SocketMatchType MatchType { get; set; }

    /// <summary>自动回复匹配内容（仅自动回复脚本可见）</summary>
    [ObservableProperty]
    public partial string MatchPattern { get; set; }

    /// <summary>发送附加校验模式（脚本级）</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（脚本级）</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（脚本级，按模式解析且不参与校验）</summary>
    [ObservableProperty]
    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>当前编码模式（由选中模式决定）</summary>
    public bool UseHex => SelectedMode?.UseHex ?? false;

    /// <summary>是否为定时脚本（控制间隔输入显隐）</summary>
    public bool IsTimed => ScriptType == SocketScriptType.Timed;

    /// <summary>是否为自动回复脚本（控制规则输入显隐）</summary>
    public bool IsAutoReply => ScriptType == SocketScriptType.AutoReply;

    /// <summary>是否显示启用开关（手动脚本隐藏）</summary>
    public bool ShowEnabled => IsTimed || IsAutoReply;

    /// <summary>创建空白表单（默认定时类型 + 文本模式）</summary>
    public SocketScriptFormViewModel()
    {
        ModeOptions =
        [
            new SocketScriptModeOption(false, LangStrings.Get("Socket_TagText")),
            new SocketScriptModeOption(true, LangStrings.Get("Socket_TagHex")),
        ];
        SelectedMode = ModeOptions[0];
        Name = string.Empty;
        Content = string.Empty;
        IntervalText = string.Empty;
        MatchPattern = string.Empty;
        ErrorMessage = string.Empty;
    }

    /// <summary>类型变化后刷新联动输入显隐</summary>
    partial void OnScriptTypeChanged(SocketScriptType value)
    {
        OnPropertyChanged(nameof(IsTimed));
        OnPropertyChanged(nameof(IsAutoReply));
        OnPropertyChanged(nameof(ShowEnabled));
    }

    /// <summary>校验表单；通过返回 null，失败返回错误资源键</summary>
    public string? Validate()
    {
        if (IsTimed)
        {
            // 未输入间隔时使用占位提示的默认值
            var intervalInput = IntervalText.Trim();
            if (intervalInput.Length == 0)
            {
                intervalInput = "1000";
            }

            if (!int.TryParse(intervalInput, out var interval) || interval < 100)
            {
                return "Script_ErrorInterval";
            }

            IntervalMillisecondsValue = interval;
        }

        if (IsAutoReply && string.IsNullOrWhiteSpace(MatchPattern))
        {
            return "Script_ErrorPattern";
        }

        return string.IsNullOrWhiteSpace(Content) ? "Script_ErrorContent" : null;
    }

    /// <summary>确认后的定时间隔（校验通过后有效）</summary>
    public int IntervalMillisecondsValue { get; private set; }

    /// <summary>保存命令（触发保存请求）</summary>
    [RelayCommand]
    private void Save() => SaveRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>取消命令（触发取消请求）</summary>
    [RelayCommand]
    private void Cancel() => CancelRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>重置为新建状态</summary>
    public void ResetToNew()
    {
        Name = string.Empty;
        ScriptType = SocketScriptType.Timed;
        SelectedMode = ModeOptions[0];
        Enabled = false;
        Content = string.Empty;
        IntervalText = string.Empty;
        MatchType = SocketMatchType.Prefix;
        MatchPattern = string.Empty;
        ChecksumMode = SendChecksumMode.None;
        TerminatorMode = SendTerminatorMode.None;
        ErrorMessage = string.Empty;
    }

    /// <summary>从现有脚本条目载入</summary>
    public void LoadFrom(SocketScriptItemViewModel source)
    {
        Name = source.Name;
        ScriptType = source.ScriptType;
        SelectedMode = ModeOptions.First(m => m.UseHex == source.UseHex);
        Enabled = source.Enabled;
        Content = source.Content;
        IntervalText = source.IntervalMilliseconds.ToString();
        MatchType = source.MatchType;
        MatchPattern = source.MatchPattern;
        ChecksumMode = source.ChecksumMode;
        TerminatorMode = source.TerminatorMode;
        CustomSuffix = source.CustomSuffix;
        ErrorMessage = string.Empty;
    }

    /// <summary>把表单结果填充到脚本条目</summary>
    public void ApplyTo(SocketScriptItemViewModel target)
    {
        target.Name = Name.Trim();
        target.ScriptType = ScriptType;
        target.UseHex = UseHex;
        target.Enabled = Enabled;
        target.Content = Content;
        target.IntervalMilliseconds = IntervalMillisecondsValue;
        target.MatchType = MatchType;
        target.MatchPattern = MatchPattern.Trim();
        target.ChecksumMode = ChecksumMode;
        target.TerminatorMode = TerminatorMode;
        target.CustomSuffix = CustomSuffix;
    }
}
/// <summary>快捷指令新增草稿（快捷指令页内联表单）</summary>
public sealed partial class QuickCommandDraftViewModel : ViewModelBase
{
    /// <summary>模式选项（文本/十六进制，按当前语言生成）</summary>
    public IReadOnlyList<SocketScriptModeOption> ModeOptions { get; }

    /// <summary>选中的模式</summary>
    [ObservableProperty]
    public partial SocketScriptModeOption? SelectedMode { get; set; }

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

    /// <summary>重置为空白草稿</summary>
    public void Reset()
    {
        Name = string.Empty;
        Content = string.Empty;
        SelectedMode = ModeOptions[0];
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
