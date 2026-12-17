using DevicePoller.Core.Configuration;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>工程存储桩：加载返回默认工程，记录最近一次保存的工程</summary>
public sealed class StubProjectStore : IProjectStore
{
    public PollerProject? LastSaved { get; private set; }

    public int SaveCount { get; private set; }

    public PollerProject Load() => new();

    public void Save(PollerProject project)
    {
        LastSaved = project;
        SaveCount++;
    }

    public void Dispose()
    {
    }
}