using System.Text;
using DevicePoller.Core.Configuration;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

public sealed class PointTransformStoreTests
{
    [Fact]
    public void 老工程点位_缺省倍率1偏移0()
    {
        var project = Read("""{"SchemaVersion":5,"Connections":[],"MonitorGroups":[{"ConnectionName":"PLC-A","Points":[{"Name":"温度"}]}]}""");

        var point = Assert.Single(Assert.Single(project.MonitorGroups).Points);
        Assert.Equal(1m, point.Scale);
        Assert.Equal(0m, point.Offset);
        Assert.True(point.ToTransform().IsIdentity);
        Assert.Equal(5, project.SchemaVersion);
    }

    [Fact]
    public void 换算配置_往返保留且版本升为7()
    {
        var project = new PollerProject
        {
            MonitorGroups =
            [
                new MonitorGroupConfig
                {
                    ConnectionName = "PLC-A",
                    Points = [new MonitorPointConfig { Scale = 0.1m, Offset = -40m, Unit = "℃", Decimals = 1, EnumMap = "0=停止" }],
                },
            ],
        };

        var json = Write(project);
        var loaded = Assert.Single(Assert.Single(Read(json).MonitorGroups).Points);

        Assert.Contains("\"SchemaVersion\": 7", json);
        Assert.DoesNotContain("BitIndex", json);
        Assert.Equal((0.1m, -40m, "℃", 1, "0=停止"), (loaded.Scale, loaded.Offset, loaded.Unit, loaded.Decimals, loaded.EnumMap));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void 录制或上下限_版本升为8且往返保留(bool recorded, bool limited)
    {
        var project = new PollerProject
        {
            MonitorGroups =
            [
                new MonitorGroupConfig
                {
                    ConnectionName = "PLC-A",
                    Points = [new MonitorPointConfig { IsRecorded = recorded, HighLimit = limited ? 80.5m : null }],
                },
            ],
        };

        var json = Write(project);
        var loaded = Assert.Single(Assert.Single(Read(json).MonitorGroups).Points);

        Assert.Contains("\"SchemaVersion\": 8", json);
        Assert.Equal((recorded, limited ? 80.5m : null), (loaded.IsRecorded, loaded.HighLimit));
    }

    private static string Write(PollerProject project)
    {
        using var stream = new MemoryStream();
        PollerProjectStore.Write(project, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static PollerProject Read(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.True(PollerProjectStore.TryRead(stream, out var project, out var errorKey), errorKey);
        return project;
    }
}
