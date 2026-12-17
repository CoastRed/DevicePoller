namespace DevicePoller.Core.Configuration;

/// <summary>JSON 工程文件存储：浏览器端回退实现；浏览器运行时文件系统仅在内存中，刷新后数据不保留（与改造前行为一致）</summary>
public sealed class JsonProjectStore : IProjectStore
{
    private readonly string _path;

    /// <summary>旧版 JSON 工程文件路径</summary>
    public JsonProjectStore(string path)
    {
        _path = path;
    }

    /// <inheritdoc />
    public PollerProject Load()
        => File.Exists(_path) ? PollerProjectStore.Load(_path) : new PollerProject();

    /// <inheritdoc />
    public void Save(PollerProject project)
        => PollerProjectStore.Save(project, _path);

    /// <inheritdoc />
    public void Dispose()
    {
    }
}