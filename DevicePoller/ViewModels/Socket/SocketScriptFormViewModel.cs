using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Socket;

/// <summary>脚本模式选项（文本/十六进制）</summary>
public sealed record SocketScriptModeOption(bool UseHex, string Label);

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

/// <summary>脚本抽屉表单（新建与编辑共用；校验通过后由宿主保存）</summary>
public sealed partial class SocketScriptFormViewModel : ViewModelBase
{
    #region 字段与构造

    /// <summary>脚本类型选项（手动脚本仅由快捷指令创建）</summary>
    /// <summary>脚本级文本编码选项（仅文本模式显示）</summary>
    public static IReadOnlyList<TextEncodingKind> TextEncodingOptions { get; } =
        [TextEncodingKind.Utf8, TextEncodingKind.Gbk, TextEncodingKind.Ascii];

    public static IReadOnlyList<DebugScriptType> ScriptTypeOptions { get; } =
        [DebugScriptType.Timed, DebugScriptType.AutoReply];

    /// <summary>匹配规则类型选项</summary>
    public static IReadOnlyList<DebugMatchType> MatchTypeOptions { get; } =
        [DebugMatchType.Prefix, DebugMatchType.Full, DebugMatchType.Contains];

    /// <summary>回复片段类型选项</summary>
    public static IReadOnlyList<MessageReplySegmentKind> SegmentKindOptions { get; } =
        [MessageReplySegmentKind.Reference, MessageReplySegmentKind.Literal];

    /// <summary>保存请求（宿主校验并落库）</summary>
    public event EventHandler? SaveRequested;

    /// <summary>取消请求（宿主关闭抽屉）</summary>
    public event EventHandler? CancelRequested;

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
        ReplyDelayText = string.Empty;
        MatchPattern = string.Empty;
        MatchLengthText = string.Empty;
        SampleDataText = string.Empty;
        ErrorMessage = string.Empty;
        ByteRules.CollectionChanged += (_, _) => RefreshPreview();
        ReplySegments.CollectionChanged += (_, _) => RefreshPreview();
    }

    #endregion

    #region 可观察属性

    /// <summary>模式选项（文本/十六进制，按当前语言生成）</summary>
    public IReadOnlyList<SocketScriptModeOption> ModeOptions { get; }

    /// <summary>选中的模式</summary>
    [ObservableProperty]
    public partial SocketScriptModeOption? SelectedMode { get; set; }

    /// <summary>文本模式下的字符编码</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    /// <summary>校验错误信息</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; }

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>脚本类型（新建默认定时）</summary>
    [ObservableProperty]
    public partial DebugScriptType ScriptType { get; set; } = DebugScriptType.Timed;

    /// <summary>是否启用（定时与自动回复脚本连接后自动生效）</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; }

    /// <summary>脚本内容（按模式解析；十六进制自动回复由片段列表生成）</summary>
    [ObservableProperty]
    public partial string Content { get; set; }

    /// <summary>定时发送间隔毫秒（文本输入，仅定时脚本可见）</summary>
    [ObservableProperty]
    public partial string IntervalText { get; set; }

    /// <summary>自动回复延时毫秒（文本输入，0~5000，留空为 0）</summary>
    [ObservableProperty]
    public partial string ReplyDelayText { get; set; }

    /// <summary>自动回复匹配规则类型（仅自动回复脚本可见）</summary>
    [ObservableProperty]
    public partial DebugMatchType MatchType { get; set; }

    /// <summary>自动回复匹配内容（仅自动回复脚本可见，空为未配置）</summary>
    [ObservableProperty]
    public partial string MatchPattern { get; set; }

    /// <summary>是否启用自动回复长度匹配（仅十六进制自动回复脚本可见）</summary>
    [ObservableProperty]
    public partial bool MatchLengthEnabled { get; set; }

    /// <summary>自动回复长度匹配输入（正整数字节数）</summary>
    [ObservableProperty]
    public partial string MatchLengthText { get; set; }

    /// <summary>发送附加校验模式（脚本级）</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（脚本级）</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（脚本级，按模式解析且不参与校验）</summary>
    [ObservableProperty]
    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>试算示例数据输入（仅界面预览，不随脚本保存）</summary>
    [ObservableProperty]
    public partial string SampleDataText { get; set; } = string.Empty;

    /// <summary>指定字节匹配条件列表</summary>
    public ObservableCollection<MatchByteRuleViewModel> ByteRules { get; } = [];

    /// <summary>回复内容片段列表（自上而下拼接）</summary>
    public ObservableCollection<ReplySegmentViewModel> ReplySegments { get; } = [];

    #endregion

    #region 计算属性与试算预览

    /// <summary>当前编码模式（由选中模式决定）</summary>
    public bool UseHex => SelectedMode?.UseHex ?? false;

    /// <summary>是否为定时脚本（控制间隔输入显隐）</summary>
    /// <summary>当前是否为文本模式（仅文本模式显示文本编码选择）</summary>
    public bool IsTextMode => !UseHex;

    public bool IsTimed => ScriptType == DebugScriptType.Timed;

    /// <summary>是否为自动回复脚本（控制规则输入显隐）</summary>
    public bool IsAutoReply => ScriptType == DebugScriptType.AutoReply;

    /// <summary>是否显示十六进制增强匹配输入（自动回复且十六进制模式）</summary>
    public bool ShowHexMatchExtras => IsAutoReply && UseHex;

    /// <summary>是否显示普通内容输入（十六进制自动回复改用片段列表）</summary>
    public bool ShowPlainContent => !ShowHexMatchExtras;

    /// <summary>是否显示启用开关（手动脚本隐藏）</summary>
    public bool ShowEnabled => IsTimed || IsAutoReply;

    /// <summary>示例数据是否为有效十六进制（非空且可解析）</summary>
    public bool HasSample
        => !string.IsNullOrWhiteSpace(SampleDataText) && MessageDataEncoder.TryParseHex(SampleDataText, out _);

    /// <summary>示例数据是否命中全部匹配规则</summary>
    public bool IsSampleMatched
        => HasSample && MessageDataEncoder.TryParseHex(SampleDataText, out var sample) && EvaluateSample(sample).Matched;

    /// <summary>示例数据未命中（用于失败状态显示）</summary>
    public bool IsSampleNotMatched => HasSample && !IsSampleMatched;

    /// <summary>匹配明细文本（逐条规则命中结果或输入提示）</summary>
    public string MatchDetailText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SampleDataText))
            {
                return LangStrings.Get("Script_SampleHint");
            }

            return MessageDataEncoder.TryParseHex(SampleDataText, out var sample)
                ? EvaluateSample(sample).Detail
                : LangStrings.Get("Script_SampleInvalid");
        }
    }

    /// <summary>回复预览文本（按示例数据实时渲染，含附加的校验码与结束符）</summary>
    public string ReplyPreviewText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SampleDataText))
            {
                return LangStrings.Get("Script_SampleHint");
            }

            if (!MessageDataEncoder.TryParseHex(SampleDataText, out var sample))
            {
                return LangStrings.Get("Script_SampleInvalid");
            }

            if (ReplySegments.Count == 0)
            {
                return LangStrings.Get("Script_ReplyPreviewHint");
            }

            var builder = new StringBuilder();
            foreach (var segment in ReplySegments)
            {
                if (segment.IsReference)
                {
                    if (!int.TryParse(segment.GroupIndexText.Trim(), out var index) || index < 1)
                    {
                        return LangStrings.Get("Script_SegmentIncomplete");
                    }

                    if (index > sample.Length)
                    {
                        return LangStrings.Get("Script_SegmentOutOfRange");
                    }

                    builder.Append(' ').Append(Convert.ToHexString(sample, index - 1, 1));
                    continue;
                }

                var literal = segment.LiteralText.Trim();
                if (literal.Length == 0 || !MessageDataEncoder.TryParseHex(literal, out var literalBytes))
                {
                    return LangStrings.Get("Script_SegmentIncomplete");
                }

                builder.Append(' ').Append(MessageDataEncoder.ToHexText(literalBytes));
            }

            if (!MessageDataEncoder.TryParseHex(builder.ToString(), out var data)
                || !SendSuffixBuilder.TryBuild(data, ChecksumMode, TerminatorMode, CustomSuffix, useHex: true, out var final, out _))
            {
                return LangStrings.Get("Script_SegmentIncomplete");
            }

            return MessageDataEncoder.ToHexText(final);
        }
    }

    /// <summary>回复附加说明（明示预览已包含的校验码与结束符）</summary>
    public string ReplyExtrasText
    {
        get
        {
            var checksum = LangStrings.Get(ChecksumMode switch
            {
                SendChecksumMode.Crc16Modbus => "SendChecksum_Crc16Modbus",
                SendChecksumMode.Crc16Ccitt => "SendChecksum_Crc16Ccitt",
                SendChecksumMode.Crc16X25 => "SendChecksum_Crc16X25",
                SendChecksumMode.Sum8 => "SendChecksum_Sum8",
                SendChecksumMode.XorBcc => "SendChecksum_XorBcc",
                SendChecksumMode.Lrc => "SendChecksum_Lrc",
                _ => "SendChecksum_None",
            });
            var terminator = LangStrings.Get(TerminatorMode switch
            {
                SendTerminatorMode.Cr => "SendTerminator_Cr",
                SendTerminatorMode.Lf => "SendTerminator_Lf",
                SendTerminatorMode.Crlf => "SendTerminator_Crlf",
                _ => "SendTerminator_None",
            });
            return LangStrings.Format("Script_ReplyExtrasFormat", checksum, terminator);
        }
    }

    /// <summary>类型变化后刷新联动输入显隐</summary>
    partial void OnScriptTypeChanged(DebugScriptType value)
    {
        OnPropertyChanged(nameof(IsTimed));
        OnPropertyChanged(nameof(IsAutoReply));
        OnPropertyChanged(nameof(ShowEnabled));
        OnPropertyChanged(nameof(ShowHexMatchExtras));
        OnPropertyChanged(nameof(ShowPlainContent));
    }

    /// <summary>编码模式变化后刷新十六进制增强匹配显隐与试算</summary>
    partial void OnSelectedModeChanged(SocketScriptModeOption? value)
    {
        OnPropertyChanged(nameof(UseHex));
        OnPropertyChanged(nameof(IsTextMode));
        OnPropertyChanged(nameof(ShowHexMatchExtras));
        OnPropertyChanged(nameof(ShowPlainContent));
        RefreshPreview();
    }

    /// <summary>示例数据变化后刷新试算</summary>
    partial void OnSampleDataTextChanged(string value) => RefreshPreview();

    /// <summary>匹配内容变化后刷新试算</summary>
    partial void OnMatchPatternChanged(string value) => RefreshPreview();

    /// <summary>匹配类型变化后刷新试算</summary>
    partial void OnMatchTypeChanged(DebugMatchType value) => RefreshPreview();

    /// <summary>长度开关变化后刷新试算</summary>
    partial void OnMatchLengthEnabledChanged(bool value) => RefreshPreview();

    /// <summary>长度输入变化后刷新试算</summary>
    partial void OnMatchLengthTextChanged(string value) => RefreshPreview();

    /// <summary>校验模式变化后刷新回复预览</summary>
    partial void OnChecksumModeChanged(SendChecksumMode value) => RefreshPreview();

    /// <summary>结束符变化后刷新回复预览</summary>
    partial void OnTerminatorModeChanged(SendTerminatorMode value) => RefreshPreview();

    #endregion

    #region 命令

    /// <summary>添加一条字节匹配条件</summary>
    [RelayCommand]
    private void AddByteRule() => ByteRules.Add(CreateByteRule(string.Empty, string.Empty));

    /// <summary>删除指定字节匹配条件</summary>
    [RelayCommand]
    private void RemoveByteRule(MatchByteRuleViewModel? rule)
    {
        if (rule is not null)
        {
            ByteRules.Remove(rule);
        }
    }

    /// <summary>添加引用收到的组的片段</summary>
    [RelayCommand]
    private void AddReferenceSegment()
        => ReplySegments.Add(CreateSegment(MessageReplySegmentKind.Reference, string.Empty, string.Empty));

    /// <summary>添加固定内容片段</summary>
    [RelayCommand]
    private void AddLiteralSegment()
        => ReplySegments.Add(CreateSegment(MessageReplySegmentKind.Literal, string.Empty, string.Empty));

    /// <summary>删除回复片段</summary>
    [RelayCommand]
    private void RemoveSegment(ReplySegmentViewModel? segment)
    {
        if (segment is not null)
        {
            ReplySegments.Remove(segment);
        }
    }

    /// <summary>上移回复片段</summary>
    [RelayCommand]
    private void MoveSegmentUp(ReplySegmentViewModel? segment)
    {
        if (segment is null)
        {
            return;
        }

        var index = ReplySegments.IndexOf(segment);
        if (index > 0)
        {
            ReplySegments.Move(index, index - 1);
        }
    }

    /// <summary>下移回复片段</summary>
    [RelayCommand]
    private void MoveSegmentDown(ReplySegmentViewModel? segment)
    {
        if (segment is null)
        {
            return;
        }

        var index = ReplySegments.IndexOf(segment);
        if (index >= 0 && index < ReplySegments.Count - 1)
        {
            ReplySegments.Move(index, index + 1);
        }
    }

    /// <summary>保存命令（触发保存请求）</summary>
    [RelayCommand]
    private void Save() => SaveRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>取消命令（触发取消请求）</summary>
    [RelayCommand]
    private void Cancel() => CancelRequested?.Invoke(this, EventArgs.Empty);

    #endregion

    #region 私有方法

    /// <summary>创建字节条件行并挂接变化刷新</summary>
    private MatchByteRuleViewModel CreateByteRule(string indexText, string valueText)
    {
        var rule = new MatchByteRuleViewModel { GroupIndexText = indexText, ValueText = valueText };
        rule.PropertyChanged += (_, _) => RefreshPreview();
        return rule;
    }

    /// <summary>创建回复片段行并挂接变化刷新</summary>
    private ReplySegmentViewModel CreateSegment(MessageReplySegmentKind kind, string indexText, string literal)
    {
        var segment = new ReplySegmentViewModel
        {
            Kind = kind,
            GroupIndexText = indexText,
            LiteralText = literal,
        };
        segment.PropertyChanged += (_, _) => RefreshPreview();
        return segment;
    }

    /// <summary>刷新试算与回复预览相关的计算属性</summary>
    private void RefreshPreview()
    {
        OnPropertyChanged(nameof(HasSample));
        OnPropertyChanged(nameof(IsSampleMatched));
        OnPropertyChanged(nameof(IsSampleNotMatched));
        OnPropertyChanged(nameof(MatchDetailText));
        OnPropertyChanged(nameof(ReplyPreviewText));
        OnPropertyChanged(nameof(ReplyExtrasText));
        UpdateSegmentExamples();
    }

    /// <summary>按示例数据刷新每个引用片段的示例提示</summary>
    private void UpdateSegmentExamples()
    {
        var sample = MessageDataEncoder.TryParseHex(SampleDataText, out var data) ? data : null;
        foreach (var segment in ReplySegments)
        {
            var example = segment.IsReference
                && int.TryParse(segment.GroupIndexText.Trim(), out var index)
                && index >= 1
                && sample is { Length: > 0 }
                && index <= sample.Length
                    ? LangStrings.Format("Script_SegmentExampleFormat", Convert.ToHexString(sample, index - 1, 1))
                    : string.Empty;
            if (segment.ExampleText != example)
            {
                segment.ExampleText = example;
            }
        }
    }

    /// <summary>按示例数据逐条评估匹配规则，返回总体命中与明细文本</summary>
    private (bool Matched, string Detail) EvaluateSample(byte[] sample)
    {
        var lines = new List<string>();
        var matched = true;

        if (!string.IsNullOrWhiteSpace(MatchPattern))
        {
            var pass = MessageScriptMatcher.Matches(sample, useHex: true, MatchType, MatchPattern);
            matched &= pass;
            lines.Add(LangStrings.Get("Script_ContentMatchLine") + " " + Mark(pass));
        }

        foreach (var rule in ByteRules)
        {
            if (!TryGetByteRule(rule, out var index, out var value))
            {
                matched = false;
                lines.Add(LangStrings.Format("Script_ConditionIncomplete", rule.GroupIndexText.Trim()));
                continue;
            }

            var pass = index <= sample.Length && sample[index - 1] == value;
            matched &= pass;
            lines.Add(LangStrings.Format("Script_GroupFormat", index) + " = "
                + value.ToString("X2", CultureInfo.InvariantCulture) + " " + Mark(pass));
        }

        if (MatchLengthEnabled)
        {
            if (int.TryParse(MatchLengthText.Trim(), out var length) && length > 0)
            {
                var pass = sample.Length == length;
                matched &= pass;
                lines.Add(LangStrings.Format("Script_LengthMatchLine", length) + " " + Mark(pass));
            }
            else
            {
                matched = false;
                lines.Add(LangStrings.Get("Script_ErrorMatchLength"));
            }
        }

        return lines.Count == 0
            ? (false, LangStrings.Get("Script_ErrorMatchRules"))
            : (matched, string.Join(Environment.NewLine, lines));
    }

    /// <summary>解析字节条件行（序号为正整数且值为单字节）</summary>
    private static bool TryGetByteRule(MatchByteRuleViewModel rule, out int index, out byte value)
    {
        index = 0;
        value = 0;
        if (!int.TryParse(rule.GroupIndexText.Trim(), out index) || index < 1)
        {
            return false;
        }

        if (!MessageDataEncoder.TryParseHex(rule.ValueText.Trim(), out var bytes) || bytes.Length != 1)
        {
            return false;
        }

        value = bytes[0];
        return true;
    }

    /// <summary>回复片段是否配置完整</summary>
    private static bool IsSegmentValid(ReplySegmentViewModel segment) => segment.IsReference
        ? int.TryParse(segment.GroupIndexText.Trim(), out var index) && index >= 1
        : !string.IsNullOrWhiteSpace(segment.LiteralText) && MessageDataEncoder.TryParseHex(segment.LiteralText, out _);

    /// <summary>把字节条件列表序列化为分组规则字符串（如 "1=01, 3=03"）</summary>
    private string FormatByteRules()
        => string.Join(", ", ByteRules
            .Select(rule => TryGetByteRule(rule, out var index, out var value)
                ? index.ToString(CultureInfo.InvariantCulture) + "=" + value.ToString("X2", CultureInfo.InvariantCulture)
                : string.Empty)
            .Where(part => part.Length > 0));

    /// <summary>行内结果标记（√ 命中 / × 未命中）</summary>
    private static string Mark(bool pass) => pass ? "√" : "×";

    #endregion

    #region 生命周期（校验与数据迁移）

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

        if (IsAutoReply)
        {
            var matchLength = int.TryParse(MatchLengthText.Trim(), out var length) && length > 0 ? length : 0;
            var hasPattern = !string.IsNullOrWhiteSpace(MatchPattern);
            var hasByteRules = ByteRules.Count > 0;

            if (UseHex)
            {
                if (!ByteRules.All(rule => TryGetByteRule(rule, out _, out _)))
                {
                    return "Script_ErrorByteRule";
                }

                if (MatchLengthEnabled && matchLength <= 0)
                {
                    return "Script_ErrorMatchLength";
                }

                // 至少配置一种匹配规则，避免命中会话收到的全部数据
                if (!hasPattern && !hasByteRules && !MatchLengthEnabled)
                {
                    return "Script_ErrorMatchRules";
                }
            }
            else if (!hasPattern)
            {
                return "Script_ErrorMatchRules";
            }
        }

        if (UseHex && IsAutoReply)
        {
            if (ReplySegments.Count == 0)
            {
                return "Script_ErrorContent";
            }

            if (!ReplySegments.All(IsSegmentValid))
            {
                return "Script_ErrorSegment";
            }
        }
        else if (string.IsNullOrWhiteSpace(Content))
        {
            return "Script_ErrorContent";
        }

        return null;
    }

    /// <summary>确认后的定时间隔（校验通过后有效）</summary>
    public int IntervalMillisecondsValue { get; private set; }

    /// <summary>重置为新建状态</summary>
    public void ResetToNew()
    {
        Name = string.Empty;
        ScriptType = DebugScriptType.Timed;
        TextEncoding = TextEncodingKind.Utf8;
        SelectedMode = ModeOptions[0];
        Enabled = false;
        Content = string.Empty;
        IntervalText = string.Empty;
        ReplyDelayText = string.Empty;
        MatchType = DebugMatchType.Prefix;
        MatchPattern = string.Empty;
        MatchLengthEnabled = false;
        MatchLengthText = string.Empty;
        TextEncoding = TextEncodingKind.Utf8;
        ChecksumMode = SendChecksumMode.None;
        TerminatorMode = SendTerminatorMode.None;
        CustomSuffix = string.Empty;
        SampleDataText = string.Empty;
        ByteRules.Clear();
        ReplySegments.Clear();
        ErrorMessage = string.Empty;
        RefreshPreview();
    }

    /// <summary>从现有脚本条目载入（字符串配置解析为条件与片段列表）</summary>
    public void LoadFrom(SocketScriptItemViewModel source)
    {
        Name = source.Name;
        ScriptType = source.ScriptType;
        SelectedMode = ModeOptions.First(m => m.UseHex == source.UseHex);
        Enabled = source.Enabled;
        TextEncoding = source.TextEncoding;
        Content = source.Content;
        IntervalText = source.IntervalMilliseconds.ToString(CultureInfo.InvariantCulture);
        ReplyDelayText = source.ReplyDelayMilliseconds > 0 ? source.ReplyDelayMilliseconds.ToString(CultureInfo.InvariantCulture) : string.Empty;
        MatchType = source.MatchType;
        MatchPattern = source.MatchPattern;
        MatchLengthEnabled = source.MatchLengthEnabled;
        MatchLengthText = source.MatchLengthText;
        ChecksumMode = source.ChecksumMode;
        TerminatorMode = source.TerminatorMode;
        CustomSuffix = source.CustomSuffix;
        SampleDataText = string.Empty;
        ErrorMessage = string.Empty;

        ByteRules.Clear();
        if (MessageScriptMatcher.TryParseGroupRules(source.GroupMatchRules, out var rules))
        {
            foreach (var rule in rules)
            {
                ByteRules.Add(CreateByteRule(
                    rule.Index.ToString(CultureInfo.InvariantCulture),
                    rule.Value.ToString("X2", CultureInfo.InvariantCulture)));
            }
        }

        ReplySegments.Clear();
        if (source.ScriptType == DebugScriptType.AutoReply && source.UseHex)
        {
            foreach (var segment in MessageReplyTemplate.ParseSegments(source.Content))
            {
                ReplySegments.Add(CreateSegment(
                    segment.Kind,
                    segment.GroupIndex > 0 ? segment.GroupIndex.ToString(CultureInfo.InvariantCulture) : string.Empty,
                    segment.Literal));
            }
        }

        RefreshPreview();
    }

    /// <summary>把表单结果填充到脚本条目（条件与片段序列化为字符串配置）</summary>
    public void ApplyTo(SocketScriptItemViewModel target)
    {
        target.Name = Name.Trim();
        target.ScriptType = ScriptType;
        target.UseHex = UseHex;
        target.TextEncoding = TextEncoding;
        target.Enabled = Enabled;
        target.Content = UseHex && IsAutoReply
            ? MessageReplyTemplate.FormatSegments(ReplySegments.Select(ToCoreSegment))
            : Content;
        target.IntervalMilliseconds = IntervalMillisecondsValue;
        target.MatchType = MatchType;
        target.MatchPattern = MatchPattern.Trim();
        target.GroupMatchRules = FormatByteRules();
        target.MatchLengthEnabled = MatchLengthEnabled;
        target.MatchLengthText = MatchLengthText.Trim();
        target.ChecksumMode = ChecksumMode;
        target.TerminatorMode = TerminatorMode;
        target.CustomSuffix = CustomSuffix;
        target.ReplyDelayMilliseconds = int.TryParse(ReplyDelayText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var delayMs) ? Math.Clamp(delayMs, 0, DebugPresetMessageSerializer.MaxReplyDelayMilliseconds) : 0;
    }

    /// <summary>编辑片段转 Core 片段（序号非法时按 0 输出，由保存校验拦截）</summary>
    private static MessageReplySegment ToCoreSegment(ReplySegmentViewModel segment) => new(
        segment.Kind,
        int.TryParse(segment.GroupIndexText.Trim(), out var index) ? index : 0,
        segment.LiteralText);

    #endregion
}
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
