using DevicePoller.Core.Configuration;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;
using Serilog.Core;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Settings;

/// <summary>设置页导入导出：覆盖前备份、保留本机偏好、导入后不再回写旧工程</summary>
public sealed class ProjectTransferTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private readonly StubProjectStore _store = new();

    private (MainViewModel Main, NullDialogService Dialog) Create(bool confirm = true, PollerProject? project = null)
    {
        project ??= new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "本机连接" }],
            Theme = { Name = "Dark" },
            Log = { MinimumLevel = "Warning" },
            Update = { AutoCheckEnabled = false },
        };
        var dialog = new NullDialogService(confirm);
        var factory = new StubProtocolClientFactory();
        var client = new PlcClientViewModel(factory, dialog, project);
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), project, new StubThemeService(), new StubUpdateService(), dialog)
        {
            BackupDirectory = Path.Combine(_directory, "backups"),
        };
        var main = new MainViewModel(
            client,
            new PlcSimulatorViewModel(dialog, project, new StubSerialPortEnumerator()),
            new PlcMonitorViewModel(factory, client, project, dialog),
            config,
            project,
            _store,
            dialogService: dialog);
        return (main, dialog);
    }

    private string WriteImportFile(string? content = null)
    {
        var path = Path.Combine(_directory, "import.json");
        if (content is null)
        {
            using var stream = File.Create(path);
            PollerProjectStore.Write(new PollerProject
            {
                Connections = [new ConnectionConfig { Name = "外来连接" }],
                Theme = { Name = "Light" },
                Language = "en",
            }, stream);
        }
        else
        {
            File.WriteAllText(path, content);
        }

        return path;
    }

    [Fact]
    public async Task 导入_备份后覆盖并保留本机偏好_之后不再回写()
    {
        var (main, dialog) = Create();
        dialog.OpenFilePath = WriteImportFile();
        var exited = false;
        main.Config.ExitApplication = () =>
        {
            exited = true;
            return Task.CompletedTask;
        };

        await main.Config.ImportProjectCommand.ExecuteAsync(null);

        var saved = _store.LastSaved!;
        Assert.Equal("外来连接", Assert.Single(saved.Connections).Name);
        Assert.Equal(("Dark", "Warning", false, string.Empty), (saved.Theme.Name, saved.Log.MinimumLevel, saved.Update.AutoCheckEnabled, saved.Language));
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(_directory, "backups")));
        Assert.Equal("本机连接", Assert.Single(PollerProjectStore.Load(backup).Connections).Name);
        Assert.True(exited);

        var saves = _store.SaveCount;
        main.Config.LogLevel = "Debug";
        main.SaveProjectCommand.Execute(null);
        Assert.Equal(saves, _store.SaveCount);
        Assert.False(main.Config.ImportProjectCommand.CanExecute(null));
        Assert.False(main.Config.ExportProjectCommand.CanExecute(null));
    }

    [Fact]
    public async Task 导入无效文件_原工程不变()
    {
        var (main, dialog) = Create();
        dialog.OpenFilePath = WriteImportFile("{}");

        await main.Config.ImportProjectCommand.ExecuteAsync(null);

        Assert.Equal(0, _store.SaveCount);
        Assert.Equal(LangStrings.Get("Import_ErrInvalid"), main.Config.ProjectTransferStatus);
    }

    [Fact]
    public async Task 导入时取消确认_不备份不保存()
    {
        var (main, dialog) = Create(confirm: false);
        dialog.OpenFilePath = WriteImportFile();

        await main.Config.ImportProjectCommand.ExecuteAsync(null);

        Assert.Equal(0, _store.SaveCount);
        Assert.False(Directory.Exists(Path.Combine(_directory, "backups")));
    }

    [Fact]
    public async Task 导出_包含当前连接与主题()
    {
        var (main, dialog) = Create();
        dialog.SaveFilePath = Path.Combine(_directory, "export.json");

        await main.Config.ExportProjectCommand.ExecuteAsync(null);

        var exported = PollerProjectStore.Load(dialog.SaveFilePath);
        Assert.Equal("本机连接", Assert.Single(exported.Connections).Name);
        Assert.Equal("Dark", exported.Theme.Name);
    }

    [Fact]
    public void 工程版本高于本程序_本次运行不保存()
    {
        var (main, _) = Create(project: new PollerProject { SchemaVersion = PollerProjectStore.CurrentSchemaVersion + 1 });

        main.SaveProjectCommand.Execute(null);

        Assert.Equal(0, _store.SaveCount);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
