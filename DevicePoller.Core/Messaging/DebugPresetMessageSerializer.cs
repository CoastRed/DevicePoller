using System.Text.Json;
using DevicePoller.Core.Configuration;

namespace DevicePoller.Core.Messaging;

/// <summary>通信调试预设脚本集 JSON 序列化器（用于脚本导入导出，复用工程源生成上下文保证 AOT 安全）</summary>
public static class DebugPresetMessageSerializer
{
    /// <summary>自动回复最大允许延时毫秒数</summary>
    public const int MaxReplyDelayMilliseconds = 5000;

    private static PollerProjectJsonContext Options => PollerProjectJsonContext.Default;

    /// <summary>把脚本列表导出为格式化 JSON 文本</summary>
    public static string Serialize(IEnumerable<SocketPresetMessageConfig> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        return JsonSerializer.Serialize(scripts.ToList(), Options.ListSocketPresetMessageConfig);
    }

    /// <summary>从 JSON 文本反序列化脚本列表；格式非法时返回 false</summary>
    public static bool TryDeserialize(string json, out List<SocketPresetMessageConfig> scripts)
    {
        scripts = [];
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            var items = JsonSerializer.Deserialize(json, Options.ListSocketPresetMessageConfig);
            if (items is null)
            {
                return false;
            }

            foreach (var item in items)
            {
                if (item is null)
                {
                    continue;
                }

                item.Name ??= string.Empty;
                item.Content ??= string.Empty;
                item.MatchPattern ??= string.Empty;
                item.GroupMatchRules ??= string.Empty;
                item.CustomSuffix ??= string.Empty;
                item.ReplyDelayMilliseconds = Math.Clamp(item.ReplyDelayMilliseconds, 0, MaxReplyDelayMilliseconds);
                if (item.ScriptType == DebugScriptType.Timed && item.IntervalMilliseconds < 100)
                {
                    item.IntervalMilliseconds = 1000;
                }

                scripts.Add(item);
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}