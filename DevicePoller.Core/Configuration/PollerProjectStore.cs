using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using DevicePoller.Core.Modbus;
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
[JsonSerializable(typeof(HistorySettings))]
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
    /// <summary>本程序能完整理解的最高工程结构版本：6 = 连接使用 RTU over TCP；7 = 监控点位使用换算、位号或枚举；8 = 监控点位开启录制或设置上下限</summary>
    public const int CurrentSchemaVersion = 8;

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

    /// <summary>把工程写入导出流</summary>
    public static void Write(PollerProject project, Stream stream)
    {
        Normalize(project);
        JsonSerializer.Serialize(stream, project, Options.PollerProject);
    }

    /// <summary>
    /// 读取并校验待导入的工程；失败时给出本地化资源键。
    /// 必须校验版本与连接列表字段存在，否则任意 JSON 对象都会反序列化为空工程并覆盖现有数据
    /// </summary>
    public static bool TryRead(Stream stream, [NotNullWhen(true)] out PollerProject? project, out string errorKey)
    {
        project = null;
        errorKey = "Import_ErrInvalid";
        try
        {
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(nameof(PollerProject.SchemaVersion), out var version)
                || !version.TryGetInt32(out var schemaVersion)
                || !root.TryGetProperty(nameof(PollerProject.Connections), out var connections)
                || connections.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            if (schemaVersion > CurrentSchemaVersion)
            {
                errorKey = "Import_ErrNewerVersion";
                return false;
            }

            // 模型里不可空的字段被写成 null，导入后会让下次启动崩溃
            if (HasUnexpectedNull(root))
            {
                return false;
            }

            var loaded = document.Deserialize(Options.PollerProject);
            if (loaded is null)
            {
                return false;
            }

            Normalize(loaded);
            project = loaded;
            errorKey = string.Empty;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            // 字段类型与模型不符
            return false;
        }
    }

    // 模型中允许为 null 的属性名
    private static readonly string[] NullableProperties =
    [
        nameof(PollerProject.Update),
        nameof(PollerProject.History),
        nameof(ConnectionConfig.Polling),
        nameof(SimulatedPointConfig.Script),
        nameof(SimulatedPointScriptConfig.RandomChange),
        nameof(SimulatedPointScriptConfig.Triggers),
        nameof(MonitorPointConfig.Decimals),
        nameof(MonitorPointConfig.BitIndex),
        nameof(MonitorPointConfig.LowLimit),
        nameof(MonitorPointConfig.HighLimit),
        nameof(ThemeSettings.Mode),
        nameof(ThemeSettings.Accent),
    ];

    private static bool HasUnexpectedNull(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Any(static property => property.Value.ValueKind == JsonValueKind.Null
            ? !NullableProperties.Contains(property.Name)
            : HasUnexpectedNull(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(static item => item.ValueKind == JsonValueKind.Null || HasUnexpectedNull(item)),
        _ => false,
    };

    /// <summary>把当前工程备份到指定目录，返回备份文件路径</summary>
    public static string WriteBackup(PollerProject project, string directory)
    {
        var path = Path.Combine(directory, $"DevicePoller-{DateTime.Now:yyyyMMdd-HHmmssfff}.json");
        Save(project, path);
        return path;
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

        project.History ??= new HistorySettings();
        project.History.RetentionDays = Math.Max(1, project.History.RetentionDays);
        project.History.MaxSizeMb = Math.Max(1, project.History.MaxSizeMb);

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

        // 按内容写最低所需版本：没用到新内容的工程仍可被上一版本导入
        if (project.SchemaVersion <= CurrentSchemaVersion)
        {
            var points = project.MonitorGroups.SelectMany(static group => group.Points).ToList();
            project.SchemaVersion =
                points.Any(static point => point.IsRecorded || point.LowLimit is not null || point.HighLimit is not null) ? 8
                : points.Any(static point => !point.ToTransform().IsIdentity) ? 7
                : project.Connections.Any(static c => c.Settings.Transport == ModbusTransport.RtuOverTcp) ? 6
                : 5;
        }
    }
}