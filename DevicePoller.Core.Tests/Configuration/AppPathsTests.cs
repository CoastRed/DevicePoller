using DevicePoller.Core.Configuration;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

public sealed class AppPathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "DevicePollerTests", Guid.NewGuid().ToString("N"));

    private string UserDataDirectory => Path.Combine(_root, "userdata");

    private string LegacyDirectory => Path.Combine(_root, "app");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void 仅旧工程文件_迁移到用户数据目录()
    {
        Directory.CreateDirectory(LegacyDirectory);
        File.WriteAllText(Path.Combine(LegacyDirectory, AppPaths.ProjectFileName), "{}");

        AppPaths.MigrateLegacyUserData(UserDataDirectory, LegacyDirectory);

        Assert.Null(AppPaths.LastMigrationError);
        Assert.True(File.Exists(Path.Combine(UserDataDirectory, AppPaths.ProjectFileName)));
        Assert.False(File.Exists(Path.Combine(LegacyDirectory, AppPaths.ProjectFileName)));
    }

    [Fact]
    public void 旧工程与旧日志_一并迁移()
    {
        Directory.CreateDirectory(Path.Combine(LegacyDirectory, AppPaths.LogDirectoryName));
        File.WriteAllText(Path.Combine(LegacyDirectory, AppPaths.LogDirectoryName, "DevicePoller-20261215.log"), "log");
        File.WriteAllText(Path.Combine(LegacyDirectory, AppPaths.ProjectFileName), "{}");

        AppPaths.MigrateLegacyUserData(UserDataDirectory, LegacyDirectory);

        Assert.Null(AppPaths.LastMigrationError);
        Assert.True(File.Exists(Path.Combine(UserDataDirectory, AppPaths.LogDirectoryName, "DevicePoller-20261215.log")));
        Assert.False(Directory.Exists(Path.Combine(LegacyDirectory, AppPaths.LogDirectoryName)));
    }

    [Fact]
    public void 新位置已有工程_保留两边文件不覆盖()
    {
        Directory.CreateDirectory(LegacyDirectory);
        Directory.CreateDirectory(UserDataDirectory);
        File.WriteAllText(Path.Combine(UserDataDirectory, AppPaths.ProjectFileName), "new");
        File.WriteAllText(Path.Combine(LegacyDirectory, AppPaths.ProjectFileName), "old");

        AppPaths.MigrateLegacyUserData(UserDataDirectory, LegacyDirectory);

        Assert.Equal("new", File.ReadAllText(Path.Combine(UserDataDirectory, AppPaths.ProjectFileName)));
        Assert.Equal("old", File.ReadAllText(Path.Combine(LegacyDirectory, AppPaths.ProjectFileName)));
    }

    [Fact]
    public void 无旧数据_仅创建用户数据目录且不报错()
    {
        AppPaths.MigrateLegacyUserData(UserDataDirectory, MissingLegacyDirectory());

        Assert.Null(AppPaths.LastMigrationError);
        Assert.True(Directory.Exists(UserDataDirectory));
        Assert.False(File.Exists(Path.Combine(UserDataDirectory, AppPaths.ProjectFileName)));
    }

    private static string MissingLegacyDirectory()
        => Path.Combine(Path.GetTempPath(), "DevicePollerTests", Guid.NewGuid().ToString("N"));
}