using DevicePoller.Core.Messaging;
using Xunit;

namespace DevicePoller.Core.Tests.Messaging;

/// <summary>十六进制回复模板渲染测试</summary>
public sealed class MessageReplyTemplateTests
{
    [Fact]
    public void 渲染_占位符与字面量混合()
    {
        var received = new byte[] { 0xAA, 0xBB, 0xCC };

        Assert.True(MessageReplyTemplate.TryRender("{1} {2} 05 06", received, out var rendered));
        Assert.Equal(new byte[] { 0xAA, 0xBB, 0x05, 0x06 }, rendered);
    }

    [Fact]
    public void 渲染_连续占位与重复引用()
    {
        var received = new byte[] { 0x0F, 0xF0 };

        Assert.True(MessageReplyTemplate.TryRender("{1}{2}{1}", received, out var rendered));
        Assert.Equal(new byte[] { 0x0F, 0xF0, 0x0F }, rendered);
    }

    [Fact]
    public void 渲染_占位符越界失败()
    {
        var received = new byte[] { 0x01, 0x02, 0x03 };

        Assert.False(MessageReplyTemplate.TryRender("{5}", received, out _));
        Assert.False(MessageReplyTemplate.TryRender("{0}", received, out _));
    }

    [Fact]
    public void 渲染_语法与非法内容失败()
    {
        var received = new byte[] { 0x01 };

        Assert.False(MessageReplyTemplate.TryRender("{x}", received, out _));
        Assert.False(MessageReplyTemplate.TryRender("{1", received, out _));
        Assert.False(MessageReplyTemplate.TryRender("01 } 02", received, out _));
        Assert.False(MessageReplyTemplate.TryRender("{1} GG", received, out _));
    }

    [Fact]
    public void 渲染结果_可继续附加校验与结束符()
    {
        var received = new byte[] { 0xFF, 0xEE };

        Assert.True(MessageReplyTemplate.TryRender("{1} 02", received, out var rendered));
        Assert.True(SendSuffixBuilder.TryBuild(rendered, SendChecksumMode.Sum8, SendTerminatorMode.Cr, string.Empty, useHex: true, out var result, out _));
        Assert.Equal(new byte[] { 0xFF, 0x02, 0x01, 0x0D }, result);
    }


    [Fact]

    public void 解析模板_占位符与字面量转片段()

    {

        var segments = MessageReplyTemplate.ParseSegments("{1} {2} 05 06");



        Assert.Equal(3, segments.Count);

        Assert.Equal(new MessageReplySegment(MessageReplySegmentKind.Reference, 1, string.Empty), segments[0]);

        Assert.Equal(new MessageReplySegment(MessageReplySegmentKind.Reference, 2, string.Empty), segments[1]);

        Assert.Equal(new MessageReplySegment(MessageReplySegmentKind.Literal, 0, "05 06"), segments[2]);

    }



    [Fact]

    public void 解析模板_纯内容与空模板()

    {

        var plain = MessageReplyTemplate.ParseSegments("01 02 AB");

        var single = Assert.Single(plain);

        Assert.Equal(MessageReplySegmentKind.Literal, single.Kind);

        Assert.Equal("01 02 AB", single.Literal);



        Assert.Empty(MessageReplyTemplate.ParseSegments(string.Empty));

        Assert.Empty(MessageReplyTemplate.ParseSegments(null));

    }



    [Fact]

    public void 片段与模板_往返一致()

    {

        const string template = "{1} {2} 05 06";



        var roundTrip = MessageReplyTemplate.FormatSegments(MessageReplyTemplate.ParseSegments(template));



        Assert.Equal(template, roundTrip);

    }



    [Fact]

    public void 格式化片段_空字面量被跳过()

    {

        var formatted = MessageReplyTemplate.FormatSegments(

        [

            new MessageReplySegment(MessageReplySegmentKind.Reference, 3, string.Empty),

            new MessageReplySegment(MessageReplySegmentKind.Literal, 0, "  "),

            new MessageReplySegment(MessageReplySegmentKind.Literal, 0, "AA"),

        ]);



        Assert.Equal("{3} AA", formatted);

    }
}
