using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using Xunit;

namespace DevicePoller.Core.Tests.Messaging;

public sealed class DebugPresetMessageSerializerTests
{
    [Fact]
    public void Serialize与TryDeserialize_脚本列表完整往返并裁剪边界()
    {
        var scripts = new List<SocketPresetMessageConfig>
        {
            new()
            {
                Name = "查询状态",
                Content = "01 03 00 00 00 02",
                UseHex = true,
                ScriptType = DebugScriptType.Timed,
                Enabled = true,
                IntervalMilliseconds = 500,
                ChecksumMode = SendChecksumMode.Crc16Modbus,
            },
            new()
            {
                Name = "自动应答",
                Content = "OK",
                UseHex = false,
                ScriptType = DebugScriptType.AutoReply,
                Enabled = true,
                MatchType = DebugMatchType.Contains,
                MatchPattern = "PING",
                TextEncoding = TextEncodingKind.Gbk,
                ReplyDelayMilliseconds = 120,
            },
        };

        var json = DebugPresetMessageSerializer.Serialize(scripts);
        Assert.True(DebugPresetMessageSerializer.TryDeserialize(json, out var restored));
        Assert.Equal(2, restored.Count);
        Assert.Equal("查询状态", restored[0].Name);
        Assert.Equal(SendChecksumMode.Crc16Modbus, restored[0].ChecksumMode);
        Assert.Equal(TextEncodingKind.Gbk, restored[1].TextEncoding);
        Assert.Equal(120, restored[1].ReplyDelayMilliseconds);
    }

    [Fact]
    public void TryDeserialize_非法JSON返回false_超界数值自动归一化()
    {
        Assert.False(DebugPresetMessageSerializer.TryDeserialize("{not valid", out _));
        Assert.False(DebugPresetMessageSerializer.TryDeserialize("   ", out _));

        const string boundaryJson = """
            [
              {
                "Name": "异常周期",
                "Content": "AT",
                "ScriptType": "Timed",
                "IntervalMilliseconds": 10,
                "ReplyDelayMilliseconds": 99999
              }
            ]
            """;
        Assert.True(DebugPresetMessageSerializer.TryDeserialize(boundaryJson, out var items));
        var item = Assert.Single(items);
        Assert.Equal(1000, item.IntervalMilliseconds);
        Assert.Equal(DebugPresetMessageSerializer.MaxReplyDelayMilliseconds, item.ReplyDelayMilliseconds);
    }
}