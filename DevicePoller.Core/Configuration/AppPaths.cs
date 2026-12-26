namespace DevicePoller.Core.Configuration;

/// <summary>用户数据目录（工程数据库、旧版工程文件与日志）及旧版绿色目录数据迁移</summary>
public static class AppPaths
{
    /// <summary>应用数据子目录名（位于各平台用户数据目录下）</summary>
    public const string ApplicationDirectoryName = "DevicePoller";

    /// <summary>SQLite 工程数据库名（原生平台工程配置持久化）</summary>
    public const string DatabaseFileName = "DevicePoller.db";

    /// <summary>旧版 JSON 工程文件名（仅用于迁移导入与浏览器端回退存储）</summary>
    public const string ProjectFileName = "DevicePoller.project.json";

    /// <summary>日志子目录名</summary>
    public const string LogDirectoryName = "logs";

    /// <summary>用户数据目录：Windows 为 %AppData%\DevicePoller，Linux / macOS 为 ~/.config/DevicePoller，Android / iOS 为应用沙箱内的应用数据目录</summary>
    public static string UserDataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        ApplicationDirectoryName);

    /// <summary>工程数据库完整路径</summary>
    public static string DatabaseFilePath { get; } = Path.Combine(UserDataDirectory, DatabaseFileName);

    /// <summary>旧版 JSON 工程文件完整路径</summary>
    public static string ProjectFilePath { get; } = Path.Combine(UserDataDirectory, ProjectFileName);

    /// <summary>日志目录完整路径</summary>
    public static string LogsDirectory { get; } = Path.Combine(UserDataDirectory, LogDirectoryName);

    /// <summary>历史数据库完整路径（与工程库分开）</summary>
    public static string HistoryDatabaseFilePath { get; } = Path.Combine(UserDataDirectory, "history.db");

    /// <summary>导入工程前的自动备份目录</summary>
    public static string BackupsDirectory { get; } = Path.Combine(UserDataDirectory, "backups");

    /// <summary>最近一次迁移失败的原因；null 表示迁移成功或无需迁移</summary>
    public static string? LastMigrationError { get; private set; }

    /// <summary>把旧版放在工作目录或程序目录旁的工程文件与日志迁移到用户数据目录（迁移后的 JSON 工程文件再由 SQLite 存储首次加载时导入）</summary>
    public static void MigrateLegacyUserData(params string[] legacyDirectories)
        => MigrateLegacyUserData(UserDataDirectory, legacyDirectories);

    /// <summary>
    /// 可指定目标目录的迁移实现：仅当新位置不存在对应内容时迁移，避免覆盖已有数据；
    /// 迁移失败不阻止启动，原因记录在 <see cref="LastMigrationError"/>
    /// </summary>
    public static void MigrateLegacyUserData(string userDataDirectory, params string[] legacyDirectories)
    {
        LastMigrationError = null;
        try
        {
            Directory.CreateDirectory(userDataDirectory);
            var projectTarget = Path.Combine(userDataDirectory, ProjectFileName);
            var logsTarget = Path.Combine(userDataDirectory, LogDirectoryName);

            foreach (var legacyDirectory in legacyDirectories.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var legacyProject = Path.Combine(legacyDirectory, ProjectFileName);
                if (!File.Exists(projectTarget) && File.Exists(legacyProject))
                {
                    File.Move(legacyProject, projectTarget);
                }

                var legacyLogs = Path.Combine(legacyDirectory, LogDirectoryName);
                if (!Directory.Exists(logsTarget) && Directory.Exists(legacyLogs))
                {
                    Directory.Move(legacyLogs, logsTarget);
                }
            }
        }
        catch (Exception exception)
        {
            // 旧文件保持原样，后续保存会在用户数据目录重新创建
            LastMigrationError = exception.Message;
        }
    }
}