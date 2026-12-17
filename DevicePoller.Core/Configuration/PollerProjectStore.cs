using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevicePoller.Core.Configuration;

/// <summary>
/// 工程 JSON 源生成上下文（Native AOT / Trimming 安全，枚举序列化为字符串便于手工编辑）；
/// 整个工程与各顶层实体的 JSON 负荷（SQLite 存储按行保存）共用此上下文
/// </summary>
[JsonSourceGenerationOptions(
    // 属性名保持默认 PascalCase、枚举写出为名称，与历史工程文件格式完全一致
    WriteIndented = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(PollerProject))]
[JsonSerializable(typeof(List<SocketPresetMessageConfig>))]
[JsonSerializable(typeof(LogSettings))]
[JsonSerializable(typeof(ThemeSettings))]
[JsonSerializable(typeof(UpdateSettings))]
[JsonSerializable(typeof(ConnectionConfig))]
[JsonSerializable(typeof(MonitorGroupConfig))]
[JsonSerializable(typeof(MonitorWriteScriptConfig))]
[JsonSerializable(typeof(SimulatedServerConfig))]
[JsonSerializable(typeof(SimulatorWriteScriptConfig))]
[JsonSerializable(typeof(SocketSessionConfig))]
[JsonSerializable(typeof(SerialSessionConfig))]
internal sealed partial class PollerProjectJsonContext : JsonSerializerContext
{
}

/// <summary>
/// 工程 JSON 读写：现用于旧版工程文件导入 SQLite、浏览器端回退存储与脚本导入导出；
/// 枚举序列化为字符串，与历史工程文件格式保持一致
/// </summary>
public static class PollerProjectStore
{
    private static PollerProjectJsonContext Options => PollerProjectJsonContext.Default;

    public static PollerProject Load(string path)
    {
        var json = File.ReadAllText(path);
        var project = JsonSerializer.Deserialize(json, Options.PollerProject)
               ?? throw new InvalidOperationException("工程文件内容为空或格式错误");
        Normalize(project);
        return project;
    }

    public static void Save(PollerProject project, string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Normalize(project);
        File.WriteAllText(path, JsonSerializer.Serialize(project, Options.PollerProject));
    }

    /// <summary>清理 v4 兼容触发规则，并把旧延迟和动作转换为触发式同步流程；SQLite 存储读写时同样调用</summary>
    internal static void Normalize(PollerProject project)
    {
        // 主题迁移：旧版 Mode 字段推断主题名；Accent 为已废弃的品牌色维度，直接忽略
        if (project.Theme.Mode is "Dark" or "System")
        {
            project.Theme.Name = project.Theme.Mode;
        }

        if (string.IsNullOrWhiteSpace(project.Theme.Name))
        {
            project.Theme.Name = "Light";
        }

        project.Theme.Mode = null;
        project.Theme.Accent = null;

        // 工程文件中 Update 显式为 null 时回退默认配置
        project.Update ??= new UpdateSettings();

        // 模拟器点位模型 v3 门禁：旧区段工程直接丢弃虚拟 PLC 数据（连接/监控/日志保留）
        if (project.SchemaVersion < 3)
        {
            project.Simulator = new SimulatorConfig();
        }

        foreach (var point in project.Simulator.Servers.SelectMany(server => server.Points))
        {
            var script = point.Script;
            if (script?.Triggers is not { Count: > 0 })
            {
                continue;
            }

            foreach (var legacyTrigger in script.Triggers)
            {
                var steps = new List<SimulatedPointStepConfig>();
                if (legacyTrigger.DelayMilliseconds > 0)
                {
                    steps.Add(new SimulatedPointStepConfig
                    {
                        StepType = SimulatorPointStepType.Delay,
                        DelayMilliseconds = legacyTrigger.DelayMilliseconds,
                    });
                }

                steps.AddRange(legacyTrigger.Actions.Select(action => new SimulatedPointStepConfig
                {
                    StepType = SimulatorPointStepType.Write,
                    TargetUnitId = action.TargetUnitId,
                    TargetFunctionCode = action.TargetFunctionCode,
                    TargetDataType = action.TargetDataType,
                    TargetAddress = action.TargetAddress,
                    ValueExpression = action.ValueExpression,
                }));
                script.TriggerScripts.Add(new SimulatedPointTriggerScriptConfig
                {
                    Operator = legacyTrigger.Operator,
                    ValueText = legacyTrigger.ValueText,
                    Steps = steps,
                });
            }

            script.Triggers = null;
        }

        if (project.SchemaVersion < 5)
        {
            project.SchemaVersion = 5;
        }
    }
}