using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevicePoller.Core.Configuration;

/// <summary>工程文件读写（JSON；枚举序列化为字符串便于手工编辑）</summary>
public static class PollerProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static PollerProject Load(string path)
    {
        var json = File.ReadAllText(path);
        var project = JsonSerializer.Deserialize<PollerProject>(json, Options)
               ?? throw new InvalidOperationException("工程文件内容为空或格式错误");

        // 模拟器存储模型 v2 门禁：旧版本工程直接丢弃虚拟 PLC 数据（连接/监控/日志保留）
        if (project.SchemaVersion < 2)
        {
            project.Simulator = new SimulatorConfig();
        }

        return project;
    }

    public static void Save(PollerProject project, string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(project, Options));
    }
}
