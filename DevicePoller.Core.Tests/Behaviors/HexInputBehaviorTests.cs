using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using Xunit;
using DevicePoller.Behaviors;

namespace DevicePoller.Core.Tests.Behaviors;

/// <summary>十六进制输入实时格式化：光标逻辑位置统计与映射测试</summary>
public sealed class HexInputBehaviorTests
{
    [Fact]
    public void 光标逻辑位置_统计光标前有效字符数()
    {
        Assert.Equal(0, HexInputBehavior.CountHexCharsBefore("01 02", 0));
        Assert.Equal(1, HexInputBehavior.CountHexCharsBefore("01 02", 1));
        Assert.Equal(2, HexInputBehavior.CountHexCharsBefore("01 02", 2));
        Assert.Equal(2, HexInputBehavior.CountHexCharsBefore("01 02", 3));
        Assert.Equal(3, HexInputBehavior.CountHexCharsBefore("01 02", 4));
        Assert.Equal(4, HexInputBehavior.CountHexCharsBefore("01 02", 99));
    }

    [Fact]
    public void 光标映射_逻辑位置转格式化文本下标()
    {
        Assert.Equal(0, HexInputBehavior.ToCaretIndex("01 02", 0));
        Assert.Equal(1, HexInputBehavior.ToCaretIndex("01 02", 1));
        Assert.Equal(3, HexInputBehavior.ToCaretIndex("01 02", 2));
        Assert.Equal(4, HexInputBehavior.ToCaretIndex("01 02", 3));
        Assert.Equal(5, HexInputBehavior.ToCaretIndex("01 02", 4));
        Assert.Equal(5, HexInputBehavior.ToCaretIndex("01 02", 99));
    }

    [Fact]
    public void 中间插入_格式化后光标落在输入字符之后()
    {
        // 在第二组中间插入 A 后格式化为 "01 0A 20 3"，光标逻辑位置 4 应落在第二组之后
        var formatted = MessageDataEncoder.FormatHexText("01 0A2 03");

        Assert.Equal("01 0A 20 3", formatted);
        Assert.Equal(6, HexInputBehavior.ToCaretIndex(formatted, 4));
    }
}