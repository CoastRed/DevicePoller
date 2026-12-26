using System.Text;
using DevicePoller.Core.Configuration;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

/// <summary>工程导出文件的读写与校验：任意 JSON 不能被当成空工程导入</summary>
public sealed class ProjectTransferStoreTests
{
    private static (bool Ok, PollerProject? Project, string ErrorKey) Read(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var ok = PollerProjectStore.TryRead(stream, out var project, out var errorKey);
        return (ok, project, errorKey);
    }

    [Fact]
    public void 写出后可原样读回()
    {
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A", IsReadOnly = true, MergeReads = false, MergeGap = 3 }],
            Theme = { Name = "Dark" },
        };
        using var stream = new MemoryStream();

        PollerProjectStore.Write(project, stream);
        stream.Position = 0;

        Assert.True(PollerProjectStore.TryRead(stream, out var loaded, out _));
        var connection = Assert.Single(loaded!.Connections);
        Assert.Equal(("PLC-A", true, false, 3), (connection.Name, connection.IsReadOnly, connection.MergeReads, connection.MergeGap));
        Assert.Equal("Dark", loaded.Theme.Name);
    }

    [Fact]
    public void 本就可为空的字段不影响读回()
    {
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "无轮询" }],
            Simulator =
            {
                Servers =
                [
                    new SimulatedServerConfig
                    {
                        Name = "虚拟",
                        Points = [new SimulatedPointConfig { Script = new SimulatedPointScriptConfig() }, new SimulatedPointConfig { Address = 1 }],
                    },
                ],
            },
        };
        using var stream = new MemoryStream();
        PollerProjectStore.Write(project, stream);
        stream.Position = 0;

        Assert.True(PollerProjectStore.TryRead(stream, out var loaded, out _));
        Assert.Null(Assert.Single(loaded!.Connections).Polling);
    }

    [Fact]
    public void 旧工程缺少合并字段时默认开启合并()
    {
        var (ok, project, _) = Read("""{"SchemaVersion":5,"Connections":[{"Name":"PLC-A"}]}""");

        Assert.True(ok);
        Assert.True(Assert.Single(project!.Connections).MergeReads);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("不是 JSON")]
    [InlineData("""{"Connections":[]}""")]
    [InlineData("""{"SchemaVersion":5}""")]
    [InlineData("""{"SchemaVersion":5,"Connections":null}""")]
    [InlineData("""{"SchemaVersion":5,"Connections":[],"MonitorGroups":null}""")]
    [InlineData("""{"SchemaVersion":5,"Connections":[null]}""")]
    [InlineData("""{"SchemaVersion":5,"Connections":[{"Name":"PLC-A","Settings":null}]}""")]
    [InlineData("""{"SchemaVersion":5,"Connections":[],"Simulator":{"Servers":[{"Points":null}]}}""")]
    [InlineData("""{"SchemaVersion":5,"Connections":[{"Settings":{"Transport":"Unknown"}}]}""")]
    public void 非工程文件或损坏内容被拒绝(string json)
    {
        var (ok, project, errorKey) = Read(json);

        Assert.False(ok);
        Assert.Null(project);
        Assert.Equal("Import_ErrInvalid", errorKey);
    }

    [Fact]
    public void 结构版本过新时拒绝()
    {
        var (ok, _, errorKey) = Read("""{"SchemaVersion":99,"Connections":[]}""");

        Assert.False(ok);
        Assert.Equal("Import_ErrNewerVersion", errorKey);
    }

    [Fact]
    public void 备份写入指定目录且可读回()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var path = PollerProjectStore.WriteBackup(new PollerProject { Connections = [new ConnectionConfig { Name = "旧" }] }, directory);

            Assert.Equal(directory, Path.GetDirectoryName(path));
            Assert.Equal("旧", Assert.Single(PollerProjectStore.Load(path).Connections).Name);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
