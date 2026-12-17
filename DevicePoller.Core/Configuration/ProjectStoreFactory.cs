namespace DevicePoller.Core.Configuration;

/// <summary>按运行平台创建默认工程存储</summary>
public static class ProjectStoreFactory
{
    /// <summary>
    /// 原生平台（Windows / Linux / macOS / Android / iOS）使用 SQLite；
    /// 浏览器端 e_sqlite3 需 wasm-tools-net10 工作负载做原生重链接且数据仅存于内存文件系统，故回退 JSON 文件
    /// </summary>
    public static IProjectStore CreateDefault()
        => OperatingSystem.IsBrowser()
            ? new JsonProjectStore(AppPaths.ProjectFilePath)
            : new SqliteProjectStore(AppPaths.DatabaseFilePath);
}