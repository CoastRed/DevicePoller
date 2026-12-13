using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Socket;

/// <summary>网络调试脚本条目（手动/定时/自动回复）</summary>
public partial class SocketScriptItemViewModel : ObservableObject
{
    /// <summary>启用开关切换（宿主据此实时启停自动化）</summary>
    public event EventHandler? EnabledChanged;

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>脚本内容（按模式标记解析）</summary>
    [ObservableProperty]
    public partial string Content { get; set; }

    /// <summary>内容按十六进制解析（脚本与该模式绑定）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextMode))]
    [NotifyPropertyChangedFor(nameof(ModeDisplay))]
    public partial bool UseHex { get; set; }

    /// <summary>文本模式下的字符编码（仅非十六进制脚本生效）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EncodingDisplay))]
    public partial TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    /// <summary>是否启用（定时与自动回复脚本连接后自动生效）</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; }

    /// <summary>脚本类型</summary>
    [ObservableProperty]
    public partial DebugScriptType ScriptType { get; set; }

    /// <summary>定时发送间隔毫秒（定时脚本专用）</summary>
    [ObservableProperty]
    public partial int IntervalMilliseconds { get; set; }

    /// <summary>自动回复匹配规则类型（自动回复脚本专用）</summary>
    [ObservableProperty]
    public partial DebugMatchType MatchType { get; set; }

    /// <summary>自动回复匹配内容（自动回复脚本专用）</summary>
    [ObservableProperty]
    public partial string MatchPattern { get; set; }

    /// <summary>发送附加校验模式（脚本级，默认不附加）</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（脚本级，默认不附加）</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（脚本级，按模式解析且不参与校验）</summary>

    [ObservableProperty]

    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>自动回复延时毫秒（0~5000，仅自动回复脚本专用）</summary>
    [ObservableProperty]
    public partial int ReplyDelayMilliseconds { get; set; }



    /// <summary>自动回复分组匹配规则（十六进制脚本专用，如 "1=01, 3=03"）</summary>

    [ObservableProperty]

    public partial string GroupMatchRules { get; set; }



    /// <summary>是否启用自动回复数据长度匹配（十六进制脚本专用）</summary>

    [ObservableProperty]

    public partial bool MatchLengthEnabled { get; set; }



    /// <summary>自动回复数据长度匹配输入（正整数字节数）</summary>

    [ObservableProperty]

    public partial string MatchLengthText { get; set; }



    /// <summary>解析后的长度匹配值（未填或非法为 0）</summary>

    public int MatchLengthValue

        => int.TryParse(MatchLengthText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) && length > 0

            ? length

            : 0;

    /// <summary>创建脚本条目</summary>
    public SocketScriptItemViewModel()
    {
        Name = string.Empty;
        Content = string.Empty;
        MatchPattern = string.Empty;
        GroupMatchRules = string.Empty;
        MatchLengthText = string.Empty;
    }

    /// <summary>是否为自动化脚本（定时或自动回复，手动脚本无启用开关）</summary>
    public bool IsAutomated => ScriptType != DebugScriptType.Manual;

    /// <summary>类型显示文本（创建时语言定格）</summary>
    public string TypeDisplay => LangStrings.Get(ScriptType switch
    {
        DebugScriptType.Timed => "Script_TypeTimed",
        DebugScriptType.AutoReply => "Script_TypeAutoReply",
        _ => "Script_TypeManual",
    });

    /// <summary>模式显示文本（创建时语言定格）</summary>
    public string ModeDisplay => LangStrings.Get(UseHex ? "Socket_TagHex" : "Socket_TagText");

    /// <summary>是否为文本模式脚本（控制文本编码标签显隐）</summary>
    public bool IsTextMode => !UseHex;

    /// <summary>文本编码显示标签（UTF-8 / GBK / ASCII）</summary>
    public string EncodingDisplay => TextEncoding switch
    {
        TextEncodingKind.Gbk => "GBK",
        TextEncodingKind.Ascii => "ASCII",
        _ => "UTF-8",
    };

    /// <summary>从工程配置创建条目</summary>
    public static SocketScriptItemViewModel FromConfig(SocketPresetMessageConfig config)
        => new()
        {
            Name = config.Name,
            Content = config.Content,
            UseHex = config.UseHex,
            TextEncoding = config.TextEncoding,
            Enabled = config.Enabled,
            ScriptType = config.ScriptType,
            IntervalMilliseconds = config.IntervalMilliseconds,
            MatchType = config.MatchType,
            MatchPattern = config.MatchPattern,
            GroupMatchRules = config.GroupMatchRules,
            MatchLengthEnabled = config.MatchLengthEnabled,
            MatchLengthText = config.MatchLength > 0 ? config.MatchLength.ToString(CultureInfo.InvariantCulture) : string.Empty,
            ChecksumMode = config.ChecksumMode,
            TerminatorMode = config.TerminatorMode,
            CustomSuffix = config.CustomSuffix,
            ReplyDelayMilliseconds = config.ReplyDelayMilliseconds,
        };

    /// <summary>导出为工程配置</summary>
    public SocketPresetMessageConfig ToConfig() => new()
    {
        Name = Name,
        Content = Content,
        UseHex = UseHex,
        TextEncoding = TextEncoding,
        Enabled = Enabled,
        ScriptType = ScriptType,
        IntervalMilliseconds = IntervalMilliseconds,
        MatchType = MatchType,
        MatchPattern = MatchPattern,
        GroupMatchRules = GroupMatchRules,
        MatchLengthEnabled = MatchLengthEnabled,
        MatchLength = MatchLengthValue,
        ChecksumMode = ChecksumMode,
        TerminatorMode = TerminatorMode,
        CustomSuffix = CustomSuffix,
        ReplyDelayMilliseconds = ReplyDelayMilliseconds,
    };

    /// <summary>从对话框结果值拷贝</summary>
    public void ApplyFrom(SocketScriptItemViewModel source)
    {
        Name = source.Name;
        Content = source.Content;
        UseHex = source.UseHex;
        TextEncoding = source.TextEncoding;
        Enabled = source.Enabled;
        ScriptType = source.ScriptType;
        IntervalMilliseconds = source.IntervalMilliseconds;
        MatchType = source.MatchType;
        MatchPattern = source.MatchPattern;
        GroupMatchRules = source.GroupMatchRules;
        MatchLengthEnabled = source.MatchLengthEnabled;
        MatchLengthText = source.MatchLengthText;
        ChecksumMode = source.ChecksumMode;
        TerminatorMode = source.TerminatorMode;
        CustomSuffix = source.CustomSuffix;
        ReplyDelayMilliseconds = source.ReplyDelayMilliseconds;
    }

    partial void OnEnabledChanged(bool value) => EnabledChanged?.Invoke(this, EventArgs.Empty);
}