using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;
using Xunit;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Core.Tests.ViewModels.Socket;

/// <summary>脚本编辑表单：匹配条件与回复片段的校验、往返与试算预览测试</summary>
public sealed class SocketScriptFormViewModelTests
{
    [Fact]
    public void 校验_自动回复未配置任何规则时报错()
    {
        var form = CreateHexAutoReplyForm();

        Assert.Equal("Script_ErrorMatchRules", form.Validate());
    }

    [Fact]
    public void 校验_文本自动回复仅需匹配内容与内容()
    {
        var form = CreateForm(DebugScriptType.AutoReply);
        Assert.Equal("Script_ErrorMatchRules", form.Validate());

        form.MatchPattern = "01";
        Assert.Null(form.Validate());
    }

    [Fact]
    public void 校验_字节条件不完整时报错()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[0].GroupIndexText = "1";
        form.ByteRules[0].ValueText = "GG";

        Assert.Equal("Script_ErrorByteRule", form.Validate());
    }

    [Fact]
    public void 校验_仅字节规则合法即通过()
    {
        var form = CreateHexAutoReplyForm();
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[0].GroupIndexText = "1";
        form.ByteRules[0].ValueText = "01";
        form.AddReferenceSegmentCommand.Execute(null);
        form.ReplySegments[0].GroupIndexText = "1";

        Assert.Null(form.Validate());
    }

    [Fact]
    public void 校验_启用长度但长度非法时报错()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.MatchLengthEnabled = true;
        form.MatchLengthText = "0";

        Assert.Equal("Script_ErrorMatchLength", form.Validate());
    }

    [Fact]
    public void 校验_十六进制自动回复缺回复片段时报错()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";

        Assert.Equal("Script_ErrorContent", form.Validate());
    }

    [Fact]
    public void 校验_回复片段不完整时报错()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.AddLiteralSegmentCommand.Execute(null);
        form.ReplySegments[0].LiteralText = "ZZ";

        Assert.Equal("Script_ErrorSegment", form.Validate());
    }

    [Fact]
    public void 校验_文本模式不校验十六进制增强字段()
    {
        var form = CreateForm(DebugScriptType.AutoReply);
        form.MatchPattern = "01";
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[0].GroupIndexText = "bad";
        form.ByteRules[0].ValueText = "GG";
        form.MatchLengthEnabled = true;
        form.MatchLengthText = "0";

        Assert.Null(form.Validate());
    }

    [Fact]
    public void 往返_字节条件与回复片段序列化为字符串配置()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[0].GroupIndexText = "1";
        form.ByteRules[0].ValueText = "01";
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[1].GroupIndexText = "3";
        form.ByteRules[1].ValueText = "03";
        form.AddReferenceSegmentCommand.Execute(null);
        form.ReplySegments[0].GroupIndexText = "1";
        form.AddReferenceSegmentCommand.Execute(null);
        form.ReplySegments[1].GroupIndexText = "2";
        form.AddLiteralSegmentCommand.Execute(null);
        form.ReplySegments[2].LiteralText = "05 06";

        var item = new SocketScriptItemViewModel();
        form.ApplyTo(item);
        Assert.Equal("1=01, 3=03", item.GroupMatchRules);
        Assert.Equal("{1} {2} 05 06", item.Content);
        Assert.True(item.UseHex);

        var reloaded = new SocketScriptFormViewModel();
        reloaded.LoadFrom(item);
        Assert.Equal(2, reloaded.ByteRules.Count);
        Assert.Equal("1", reloaded.ByteRules[0].GroupIndexText);
        Assert.Equal("01", reloaded.ByteRules[0].ValueText);
        Assert.Equal(3, reloaded.ReplySegments.Count);
        Assert.Equal(MessageReplySegmentKind.Reference, reloaded.ReplySegments[0].Kind);
        Assert.Equal("1", reloaded.ReplySegments[0].GroupIndexText);
        Assert.Equal(MessageReplySegmentKind.Literal, reloaded.ReplySegments[2].Kind);
        Assert.Equal("05 06", reloaded.ReplySegments[2].LiteralText);
    }

    [Fact]
    public void 试算_示例命中全部规则并生成回复预览()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[0].GroupIndexText = "3";
        form.ByteRules[0].ValueText = "03";
        form.MatchLengthEnabled = true;
        form.MatchLengthText = "4";
        form.AddReferenceSegmentCommand.Execute(null);
        form.ReplySegments[0].GroupIndexText = "1";
        form.AddLiteralSegmentCommand.Execute(null);
        form.ReplySegments[1].LiteralText = "05";

        form.SampleDataText = "01 02 03 04";

        Assert.True(form.HasSample);
        Assert.True(form.IsSampleMatched);
        Assert.False(form.IsSampleNotMatched);
        Assert.Equal("01 05", form.ReplyPreviewText);
    }

    [Fact]
    public void 试算_规则不命中与片段越界()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.AddByteRuleCommand.Execute(null);
        form.ByteRules[0].GroupIndexText = "3";
        form.ByteRules[0].ValueText = "03";
        form.AddReferenceSegmentCommand.Execute(null);
        form.ReplySegments[0].GroupIndexText = "1";

        form.SampleDataText = "01 02 03 04";
        Assert.True(form.IsSampleMatched);

        form.ByteRules[0].ValueText = "99";
        Assert.False(form.IsSampleMatched);
        Assert.True(form.IsSampleNotMatched);

        form.ReplySegments[0].GroupIndexText = "9";
        Assert.Equal(LangStrings.Get("Script_SegmentOutOfRange"), form.ReplyPreviewText);
    }

    [Fact]
    public void 试算_示例非法时给出提示()
    {
        var form = CreateHexAutoReplyForm();
        form.SampleDataText = "0G";

        Assert.False(form.HasSample);
        Assert.Equal(LangStrings.Get("Script_SampleInvalid"), form.MatchDetailText);
        Assert.Equal(LangStrings.Get("Script_SampleInvalid"), form.ReplyPreviewText);
    }

    [Fact]
    public void 重置_清空条件片段与示例()
    {
        var form = CreateHexAutoReplyForm();
        form.AddByteRuleCommand.Execute(null);
        form.AddLiteralSegmentCommand.Execute(null);
        form.SampleDataText = "01";

        form.ResetToNew();

        Assert.Empty(form.ByteRules);
        Assert.Empty(form.ReplySegments);
        Assert.Equal(string.Empty, form.SampleDataText);
    }

    [Fact]
    public void 试算_回复预览包含发送附加的校验码与结束符()
    {
        var form = CreateHexAutoReplyForm();
        form.MatchPattern = "01";
        form.AddLiteralSegmentCommand.Execute(null);
        form.ReplySegments[0].LiteralText = "01 02";
        form.SampleDataText = "01 02";
        form.ChecksumMode = SendChecksumMode.Sum8;
        form.TerminatorMode = SendTerminatorMode.Cr;

        Assert.Equal("01 02 03 0D", form.ReplyPreviewText);
        Assert.Equal(
            LangStrings.Format("Script_ReplyExtrasFormat", LangStrings.Get("SendChecksum_Sum8"), LangStrings.Get("SendTerminator_Cr")),
            form.ReplyExtrasText);
    }
    private static SocketScriptFormViewModel CreateForm(DebugScriptType scriptType)
    {
        var form = new SocketScriptFormViewModel { ScriptType = scriptType };
        form.Content = "01";
        return form;
    }

    private static SocketScriptFormViewModel CreateHexAutoReplyForm()
    {
        var form = CreateForm(DebugScriptType.AutoReply);
        form.SelectedMode = form.ModeOptions.First(option => option.UseHex);
        return form;
    }
}