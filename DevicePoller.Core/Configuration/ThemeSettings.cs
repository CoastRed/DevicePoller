using System.Text.Json.Serialization;

namespace DevicePoller.Core.Configuration;

/// <summary>
/// 主题配置（随工程文件持久化，值为主题名，与主题服务注册表匹配）
/// 新增主题无需修改本模型
/// </summary>
public sealed class ThemeSettings
{
    /// <summary>主题名（Light/Dark/System；System 为跟随系统，未知名由主题服务回退默认）</summary>
    public string Name { get; set; } = "Light";

    /// <summary>兼容字段：旧版主题模式，仅用于读取旧工程文件迁移，新文件不写出</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Mode { get; set; }

    /// <summary>兼容字段：旧版品牌色，仅保证旧文件可解析，读取后忽略</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Accent { get; set; }
}