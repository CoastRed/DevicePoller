using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Data.Sqlite;

namespace DevicePoller.Core.Configuration;

/// <summary>
/// SQLite 工程存储：顶层实体（连接、监控分组、写入脚本、模拟器、调试会话）各占一行并保留排序列，
/// 名称与分组作为独立列便于检索；嵌套细节以 JSON 负荷保存，复用源生成序列化（Native AOT 安全），
/// 模型新增字段时无需同步改表结构。数据库为空且存在旧版 JSON 工程文件时自动导入，原文件保留作备份
/// </summary>
public sealed class SqliteProjectStore : IProjectStore
{
    #region 字段与构造

    /// <summary>数据库结构版本（PRAGMA user_version），表结构变更时递增</summary>
    private const int SchemaVersion = 1;

    private const string SchemaVersionKey = "schema_version";
    private const string LanguageKey = "language";
    private const string LogKey = "log";
    private const string ThemeKey = "theme";
    private const string UpdateKey = "update";
    private const string HistoryKey = "history";

    private readonly object _sync = new();
    private readonly string _legacyProjectFilePath;
    private readonly SqliteConnection _connection;
    private bool _initialized;

    /// <summary>旧版 JSON 工程文件默认与数据库同目录</summary>
    public SqliteProjectStore(string databasePath)
        : this(databasePath, Path.Combine(Path.GetDirectoryName(databasePath) ?? string.Empty, AppPaths.ProjectFileName))
    {
    }

    /// <summary>显式指定数据库路径与旧版 JSON 工程文件路径（数据库为空时从该文件导入）</summary>
    public SqliteProjectStore(string databasePath, string legacyProjectFilePath)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _legacyProjectFilePath = legacyProjectFilePath;
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());
    }

    #endregion

    #region 数据读写

    /// <inheritdoc />
    public PollerProject Load()
    {
        lock (_sync)
        {
            EnsureInitialized();
            var info = ReadInfo();
            if (!info.ContainsKey(SchemaVersionKey) && File.Exists(_legacyProjectFilePath))
            {
                var legacy = PollerProjectStore.Load(_legacyProjectFilePath);
                SaveCore(legacy);
                return legacy;
            }

            var project = ReadProject(info);
            PollerProjectStore.Normalize(project);
            return project;
        }
    }

    /// <inheritdoc />
    public void Save(PollerProject project)
    {
        lock (_sync)
        {
            EnsureInitialized();
            PollerProjectStore.Normalize(project);
            SaveCore(project);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
        {
            _connection.Dispose();
        }
    }

    #endregion

    #region 私有辅助

    private void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        _connection.Open();
        // WAL + NORMAL：提交时不做 fsync 也不会损坏库文件，断电最多丢失最后几次保存；工程保存由界面变更高频触发，需避免逐次 fsync
        ExecuteScalar("PRAGMA journal_mode = WAL");
        ExecuteScalar("PRAGMA synchronous = NORMAL");
        Execute("""
            CREATE TABLE IF NOT EXISTS project_info (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS connections (
                id         INTEGER PRIMARY KEY,
                sort_order INTEGER NOT NULL,
                name       TEXT NOT NULL,
                group_name TEXT NOT NULL,
                payload    TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS monitor_groups (
                id              INTEGER PRIMARY KEY,
                sort_order      INTEGER NOT NULL,
                connection_name TEXT NOT NULL,
                payload         TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS monitor_write_scripts (
                id         INTEGER PRIMARY KEY,
                sort_order INTEGER NOT NULL,
                name       TEXT NOT NULL,
                payload    TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS simulator_servers (
                id         INTEGER PRIMARY KEY,
                sort_order INTEGER NOT NULL,
                name       TEXT NOT NULL,
                payload    TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS simulator_write_scripts (
                id         INTEGER PRIMARY KEY,
                sort_order INTEGER NOT NULL,
                name       TEXT NOT NULL,
                payload    TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS socket_sessions (
                id         INTEGER PRIMARY KEY,
                sort_order INTEGER NOT NULL,
                name       TEXT NOT NULL,
                group_name TEXT NOT NULL,
                payload    TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS serial_sessions (
                id         INTEGER PRIMARY KEY,
                sort_order INTEGER NOT NULL,
                name       TEXT NOT NULL,
                group_name TEXT NOT NULL,
                payload    TEXT NOT NULL
            );
            """);
        var userVersion = Convert.ToInt32(ExecuteScalar("PRAGMA user_version"), CultureInfo.InvariantCulture);
        if (userVersion < SchemaVersion)
        {
            Execute($"PRAGMA user_version = {SchemaVersion}");
        }

        _initialized = true;
    }

    private object? ExecuteScalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private Dictionary<string, string> ReadInfo()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT key, value FROM project_info";
        using var reader = command.ExecuteReader();
        var info = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            info[reader.GetString(0)] = reader.GetString(1);
        }

        return info;
    }

    private PollerProject ReadProject(Dictionary<string, string> info)
    {
        if (!info.TryGetValue(SchemaVersionKey, out var schemaVersionText)
            || !int.TryParse(schemaVersionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var schemaVersion))
        {
            return new PollerProject();
        }

        return new PollerProject
        {
            SchemaVersion = schemaVersion,
            Language = info.GetValueOrDefault(LanguageKey) ?? string.Empty,
            Log = Deserialize(info, LogKey, PollerProjectJsonContext.Default.LogSettings) ?? new LogSettings(),
            Theme = Deserialize(info, ThemeKey, PollerProjectJsonContext.Default.ThemeSettings) ?? new ThemeSettings(),
            Update = Deserialize(info, UpdateKey, PollerProjectJsonContext.Default.UpdateSettings) ?? new UpdateSettings(),
            History = Deserialize(info, HistoryKey, PollerProjectJsonContext.Default.HistorySettings) ?? new HistorySettings(),
            Connections = ReadRows("connections", PollerProjectJsonContext.Default.ConnectionConfig),
            MonitorGroups = ReadRows("monitor_groups", PollerProjectJsonContext.Default.MonitorGroupConfig),
            MonitorWriteScripts = ReadRows("monitor_write_scripts", PollerProjectJsonContext.Default.MonitorWriteScriptConfig),
            Simulator = new SimulatorConfig
            {
                Servers = ReadRows("simulator_servers", PollerProjectJsonContext.Default.SimulatedServerConfig),
                WriteScripts = ReadRows("simulator_write_scripts", PollerProjectJsonContext.Default.SimulatorWriteScriptConfig),
            },
            SocketSessions = ReadRows("socket_sessions", PollerProjectJsonContext.Default.SocketSessionConfig),
            SerialSessions = ReadRows("serial_sessions", PollerProjectJsonContext.Default.SerialSessionConfig),
        };
    }

    private T? Deserialize<T>(Dictionary<string, string> info, string key, JsonTypeInfo<T> typeInfo)
        where T : class
        => info.TryGetValue(key, out var json) ? JsonSerializer.Deserialize(json, typeInfo) : null;

    private List<T> ReadRows<T>(string table, JsonTypeInfo<T> typeInfo)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT payload FROM {table} ORDER BY sort_order";
        using var reader = command.ExecuteReader();
        var items = new List<T>();
        while (reader.Read())
        {
            if (JsonSerializer.Deserialize(reader.GetString(0), typeInfo) is { } item)
            {
                items.Add(item);
            }
        }

        return items;
    }

    private void SaveCore(PollerProject project)
    {
        using var transaction = _connection.BeginTransaction();
        ReplaceRows(transaction, "project_info", ["key", "value"],
        [
            [SchemaVersionKey, project.SchemaVersion.ToString(CultureInfo.InvariantCulture)],
            [LanguageKey, project.Language],
            [LogKey, Serialize(project.Log, PollerProjectJsonContext.Default.LogSettings)],
            [ThemeKey, Serialize(project.Theme, PollerProjectJsonContext.Default.ThemeSettings)],
            [UpdateKey, Serialize(project.Update, PollerProjectJsonContext.Default.UpdateSettings)],
            [HistoryKey, Serialize(project.History, PollerProjectJsonContext.Default.HistorySettings)],
        ]);
        ReplaceRows(transaction, "connections", ["sort_order", "name", "group_name", "payload"],
            project.Connections.Select((item, index) => new object?[]
            {
                index, item.Name, item.Group, Serialize(item, PollerProjectJsonContext.Default.ConnectionConfig),
            }));
        ReplaceRows(transaction, "monitor_groups", ["sort_order", "connection_name", "payload"],
            project.MonitorGroups.Select((item, index) => new object?[]
            {
                index, item.ConnectionName, Serialize(item, PollerProjectJsonContext.Default.MonitorGroupConfig),
            }));
        ReplaceRows(transaction, "monitor_write_scripts", ["sort_order", "name", "payload"],
            project.MonitorWriteScripts.Select((item, index) => new object?[]
            {
                index, item.Name, Serialize(item, PollerProjectJsonContext.Default.MonitorWriteScriptConfig),
            }));
        ReplaceRows(transaction, "simulator_servers", ["sort_order", "name", "payload"],
            project.Simulator.Servers.Select((item, index) => new object?[]
            {
                index, item.Name, Serialize(item, PollerProjectJsonContext.Default.SimulatedServerConfig),
            }));
        ReplaceRows(transaction, "simulator_write_scripts", ["sort_order", "name", "payload"],
            project.Simulator.WriteScripts.Select((item, index) => new object?[]
            {
                index, item.Name, Serialize(item, PollerProjectJsonContext.Default.SimulatorWriteScriptConfig),
            }));
        ReplaceRows(transaction, "socket_sessions", ["sort_order", "name", "group_name", "payload"],
            project.SocketSessions.Select((item, index) => new object?[]
            {
                index, item.Name, item.Group, Serialize(item, PollerProjectJsonContext.Default.SocketSessionConfig),
            }));
        ReplaceRows(transaction, "serial_sessions", ["sort_order", "name", "group_name", "payload"],
            project.SerialSessions.Select((item, index) => new object?[]
            {
                index, item.Name, item.Group, Serialize(item, PollerProjectJsonContext.Default.SerialSessionConfig),
            }));
        transaction.Commit();
    }

    /// <summary>表名与列名均为代码内常量（非用户输入）；先清空再按传入顺序重写全部行</summary>
    private void ReplaceRows(SqliteTransaction transaction, string table, string[] columns, IEnumerable<object?[]> rows)
    {
        using var delete = _connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = $"DELETE FROM {table}";
        delete.ExecuteNonQuery();

        using var insert = _connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", columns.Select(static column => "$" + column))})";
        foreach (var row in rows)
        {
            insert.Parameters.Clear();
            for (var i = 0; i < columns.Length; i++)
            {
                insert.Parameters.AddWithValue("$" + columns[i], row[i] ?? DBNull.Value);
            }

            insert.ExecuteNonQuery();
        }
    }

    private static string Serialize<T>(T value, JsonTypeInfo<T> typeInfo)
        => JsonSerializer.Serialize(value, typeInfo);

    #endregion
}