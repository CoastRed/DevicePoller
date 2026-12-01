using DevicePoller.Core.Configuration;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

/// <summary>主题设置默认值与旧工程文件迁移验证</summary>
public sealed class ThemeSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"DevicePollerTheme_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public void 主题设置_默认值为Light()
    {
        var project = new PollerProject();

        Assert.Equal("Light", project.Theme.Name);
        Assert.Null(project.Theme.Mode);
        Assert.Null(project.Theme.Accent);
    }

    [Fact]
    public void 加载旧工程_Mode为Dark时迁移为Dark主题()
    {
        File.WriteAllText(_path, """{"SchemaVersion":5,"Theme":{"Mode":"Dark","Accent":"Blue"}}""");

        var project = PollerProjectStore.Load(_path);

        Assert.Equal("Dark", project.Theme.Name);
        Assert.Null(project.Theme.Mode);
        Assert.Null(project.Theme.Accent);
    }

    [Fact]
    public void 加载旧工程_Mode为System时保留跟随系统()
    {
        File.WriteAllText(_path, """{"SchemaVersion":5,"Theme":{"Mode":"System","Accent":"Green"}}""");

        var project = PollerProjectStore.Load(_path);

        Assert.Equal("System", project.Theme.Name);
    }

    [Fact]
    public void 加载旧工程_Mode为Light时回退Light主题()
    {
        File.WriteAllText(_path, """{"SchemaVersion":5,"Theme":{"Mode":"Light"}}""");

        var project = PollerProjectStore.Load(_path);

        Assert.Equal("Light", project.Theme.Name);
    }

    [Fact]
    public void 加载新工程_缺失主题字段时回退Light()
    {
        File.WriteAllText(_path, """{"SchemaVersion":5}""");

        var project = PollerProjectStore.Load(_path);

        Assert.Equal("Light", project.Theme.Name);
    }

    [Fact]
    public void 保存工程_只写出Name且往返一致()
    {
        var project = new PollerProject();
        project.Theme.Name = "Dark";

        PollerProjectStore.Save(project, _path);
        var json = File.ReadAllText(_path);
        var loaded = PollerProjectStore.Load(_path);

        Assert.Contains("\"Name\": \"Dark\"", json);
        Assert.DoesNotContain("\"Mode\"", json);
        Assert.DoesNotContain("\"Accent\"", json);
        Assert.Equal("Dark", loaded.Theme.Name);
    }
}
