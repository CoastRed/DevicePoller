namespace DevicePoller.Core.Configuration;

/// <summary>工程配置持久化抽象：原生平台为 SQLite，浏览器端（WASM 无法加载 e_sqlite3 原生库）回退 JSON 文件</summary>
public interface IProjectStore : IDisposable
{
    /// <summary>加载工程；存储为空时返回默认工程（SQLite 实现会在数据库为空时导入旧版 JSON 工程文件）</summary>
    PollerProject Load();

    /// <summary>保存完整工程（SQLite 实现为单事务原子覆盖）</summary>
    void Save(PollerProject project);
}