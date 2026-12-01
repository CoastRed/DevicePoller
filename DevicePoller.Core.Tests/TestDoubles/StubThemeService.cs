using DevicePoller.Services;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>主题服务桩：记录最近一次应用的主题名与应用次数</summary>
public sealed class StubThemeService : IThemeService
{
    public IReadOnlyList<string> AvailableThemes { get; } = ["Light", "Dark"];

    public string? LastName { get; private set; }

    public int ApplyCount { get; private set; }

    public void Apply(string? name)
    {
        LastName = name;
        ApplyCount++;
    }
}