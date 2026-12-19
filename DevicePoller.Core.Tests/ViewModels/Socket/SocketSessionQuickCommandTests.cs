using System.Globalization;
using System.Text;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.Services;
using Xunit;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Core.Tests.ViewModels.Socket;

/// <summary>快捷指令添加与发送链路（脚本级校验/结束符附加）测试</summary>
public sealed class SocketSessionQuickCommandTests
{
    [Fact]
    public async Task 添加快捷指令_校验与结束符写入脚本()
    {
        var viewModel = CreateStartedSession();

        viewModel.QuickDraft.Name = "快捷1";
        viewModel.QuickDraft.Content = "02210";
        viewModel.QuickDraft.ChecksumMode = SendChecksumMode.Sum8;
        viewModel.QuickDraft.TerminatorMode = SendTerminatorMode.Crlf;

        viewModel.AddQuickCommandCommand.Execute(null);

        var script = Assert.Single(viewModel.QuickCommands);
        Assert.Equal("快捷1", script.Name);
        Assert.Equal(DebugScriptType.Manual, script.ScriptType);
        Assert.Equal(SendChecksumMode.Sum8, script.ChecksumMode);
        Assert.Equal(SendTerminatorMode.Crlf, script.TerminatorMode);
        Assert.Equal(string.Empty, viewModel.QuickDraft.Name);
    }

    [Fact]
    public async Task 添加快捷指令_名称未填时提示错误且不落库()
    {
        var viewModel = CreateStartedSession();
        viewModel.QuickDraft.Content = "02210";

        viewModel.AddQuickCommandCommand.Execute(null);

        Assert.Empty(viewModel.QuickCommands);
        Assert.False(string.IsNullOrEmpty(viewModel.QuickDraft.ErrorMessage));
    }

    [Fact]
    public async Task 发送快捷指令_会话十六进制时按脚本文本模式发送()
    {
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig
        {
            Name = "S",
            Settings = new SocketSessionSettings { UseHex = true },   // 会话处于十六进制模式
        });
        viewModel.StartSessionCommand.Execute(null);

        viewModel.QuickDraft.Name = "快捷1";
        viewModel.QuickDraft.Content = "02210";
        viewModel.QuickDraft.ChecksumMode = SendChecksumMode.Sum8;
        viewModel.AddQuickCommandCommand.Execute(null);

        var script = Assert.Single(viewModel.QuickCommands);
        await viewModel.SendScriptCommand.ExecuteAsync(script);

        var sent = Assert.Single(factory.Session.SentFrames);
        var body = Encoding.UTF8.GetBytes("02210");
        Assert.Equal(body, sent[..body.Length]);
        Assert.Equal((byte)(body.Sum(static b => b) & 0xFF), sent[^1]);
    }

    private static SocketSessionViewModel CreateStartedSession(StubSocketSessionFactory? factory = null)
    {
        factory ??= new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig { Name = "S" });
        viewModel.StartSessionCommand.Execute(null);
        return viewModel;
    }

    /// <summary>捕获发送帧的会话桩</summary>
    private sealed class StubSocketSession : ISocketSession
    {
        public SocketSessionKind Kind => SocketSessionKind.TcpClient;

        public bool IsRunning => true;

        #pragma warning disable CS0067
    public event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

        #pragma warning disable CS0067
    public event EventHandler<SocketStateChangedEventArgs>? StateChanged;

        public List<byte[]> SentFrames { get; } = [];

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync() => Task.CompletedTask;

        public Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default)
        {
            SentFrames.Add(data);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>返回捕获会话的工厂桩</summary>
    private sealed class StubSocketSessionFactory : ISocketSessionFactory
    {
        public StubSocketSession Session { get; } = new();

        public ISocketSession Create(SocketSessionKind kind, SocketSessionSettings settings) => Session;
    }

    [Fact]
    public async Task 导出通讯内容_按当前显示视图写入文本文件()
    {
        var path = Path.Combine(Path.GetTempPath(), $"DevicePollerExport_{Guid.NewGuid():N}.txt");
        var viewModel = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig { Name = "S" },
            dialogService: new NullDialogService { SaveFilePath = path });
        viewModel.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now, true, "127.0.0.1:8080", "01 02", useHex: true));
        viewModel.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now, false, "127.0.0.1:8080", "AA", useHex: true));
        viewModel.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now, true, string.Empty, "已连接", isSystem: true));

        await viewModel.ExportLogCommand.ExecuteAsync(null);

        Assert.True(File.Exists(path));
        var lines = File.ReadAllLines(path);
        Assert.Equal(3, lines.Length);
        Assert.Contains("01 02", lines[0]);
        Assert.Contains('\t', lines[0]);
        Assert.Contains("AA", lines[1]);
        Assert.Contains("已连接", lines[2]);
        File.Delete(path);
    }

    [Fact]
    public async Task 导出通讯内容_跟随当前搜索过滤()
    {
        var path = Path.Combine(Path.GetTempPath(), $"DevicePollerExport_{Guid.NewGuid():N}.txt");
        var viewModel = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig { Name = "S" },
            dialogService: new NullDialogService { SaveFilePath = path });
        viewModel.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now, true, "A", "01 02", useHex: true));
        viewModel.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now, true, "B", "AA BB", useHex: true));
        viewModel.SearchText = "AA";

        await viewModel.ExportLogCommand.ExecuteAsync(null);

        var lines = File.ReadAllLines(path);
        Assert.Single(lines);
        Assert.Contains("AA BB", lines[0]);
        File.Delete(path);
    }

    [Fact]
    public async Task 导出通讯内容_流式入口与路径导出内容一致()
    {
        var path = Path.Combine(Path.GetTempPath(), $"DevicePollerExport_{Guid.NewGuid():N}.txt");
        try
        {
            var pathViewModel = CreateExportViewModel(new NullDialogService { SaveFilePath = path });
            await pathViewModel.ExportLogCommand.ExecuteAsync(null);

            using var buffer = new MemoryStream();
            var streamViewModel = CreateExportViewModel(new MemoryStreamDialogService { SaveStream = buffer });
            await streamViewModel.ExportLogCommand.ExecuteAsync(null);

            Assert.Equal(await File.ReadAllTextAsync(path), Encoding.UTF8.GetString(buffer.ToArray()));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public async Task 实时落盘_系统日志与脚本日志只写入一次()
    {
        using var buffer = new MemoryStream();
        var vm = CreateStartedSession();
        await vm.StartFileLoggingAsync(buffer, "socket.log");

        AddQuickCommand(vm, "心跳");
        await vm.SendScriptCommand.ExecuteAsync(vm.QuickCommands[0]);
        await vm.SendFileStreamAsync(new MemoryStream([1, 2, 3]), "a.bin");
        await vm.StopFileLoggingAsync();

        // 脚本日志与系统日志各只写一行（此前两条链路都重复调用了两次 AppendLiveLog）
        var lines = Encoding.UTF8.GetString(buffer.ToArray()).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains("02210", lines[0]);
        Assert.EndsWith(LangStrings.Format("Serial_LogFileSent", "a.bin", 3), lines[1]);
    }

    [Fact]
    public async Task 实时落盘_按选择器返回的流启动并写入()
    {
        using var buffer = new MemoryStream();
        var vm = CreateStartedSession();

        await vm.StartFileLoggingAsync(buffer, "socket.log");
        Assert.True(vm.IsFileLogging);
        Assert.Equal("socket.log", vm.FileLogPath);

        vm.InputText = "PING";
        await vm.SendCommand.ExecuteAsync(null);
        await vm.StopFileLoggingAsync();

        Assert.Contains("PING", Encoding.UTF8.GetString(buffer.ToArray()));
    }

    [Fact]
    public async Task 删除快捷指令_未确认时保留_确认后移除()
    {
        var keepDialog = new NullDialogService();
        var keep = new SocketSessionViewModel(new StubSocketSessionFactory(), new SocketSessionConfig { Name = "S" }, dialogService: keepDialog);
        AddQuickCommand(keep, "快捷1");
        var script = Assert.Single(keep.QuickCommands);

        await keep.DeleteScriptCommand.ExecuteAsync(script);

        Assert.Single(keep.QuickCommands);
        Assert.Equal(LangStrings.Get("Socket_DeleteScript"), keepDialog.LastConfirmTitle);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, LangStrings.Get("Socket_DeleteScriptConfirm"), script.Name),
            keepDialog.LastConfirmMessage);

        var remove = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig { Name = "S" },
            dialogService: new NullDialogService(confirm: true));
        AddQuickCommand(remove, "快捷1");
        AddQuickCommand(remove, "快捷2");
        var saved = 0;
        remove.ProjectChanged += (_, _) => saved++;

        await remove.DeleteScriptCommand.ExecuteAsync(remove.QuickCommands[0]);

        Assert.Equal("快捷2", Assert.Single(remove.QuickCommands).Name);
        Assert.Equal(1, saved);
    }

    [Fact]
    public async Task 快捷指令与脚本分属两个列表_保存配置时合并导出()
    {
        await using var viewModel = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig
            {
                Name = "S",
                PresetMessages =
                [
                    new SocketPresetMessageConfig { Name = "定时心跳", Content = "PING", ScriptType = DebugScriptType.Timed, Enabled = false, IntervalMilliseconds = 1000 },
                    new SocketPresetMessageConfig { Name = "已存快捷", Content = "AT", ScriptType = DebugScriptType.Manual },
                ],
            });

        // 恢复配置时按类型各归各列表
        var quick = Assert.Single(viewModel.QuickCommands);
        Assert.Equal("已存快捷", quick.Name);
        var script = Assert.Single(viewModel.Scripts);
        Assert.Equal("定时心跳", script.Name);

        AddQuickCommand(viewModel, "新快捷");
        Assert.Equal(2, viewModel.QuickCommands.Count);
        Assert.Single(viewModel.Scripts);

        // 保存工程时两类条目一起写入配置（快捷指令在前、脚本在后）
        var exported = viewModel.ExportScripts();
        Assert.Equal(["已存快捷", "新快捷", "定时心跳"], exported.Select(static s => s.Name));

        // 删除快捷指令不影响脚本列表
        viewModel.DeleteQuickCommandCommand.Execute(quick);
        Assert.Equal("新快捷", Assert.Single(viewModel.QuickCommands).Name);
        Assert.Single(viewModel.Scripts);
    }

    [Fact]
    public void 编辑快捷指令_草稿回写到已有条目并保存工程()
    {
        var viewModel = new SocketSessionViewModel(new StubSocketSessionFactory(), new SocketSessionConfig { Name = "S" });
        AddQuickCommand(viewModel, "快捷1");
        var script = Assert.Single(viewModel.QuickCommands);
        var saved = 0;
        viewModel.ProjectChanged += (_, _) => saved++;

        // 编辑表单先把条目装入草稿，再修改名称与模式
        viewModel.QuickDraft.LoadFrom(script);
        viewModel.QuickDraft.Name = "改名";
        viewModel.QuickDraft.Content = "AA BB";
        viewModel.QuickDraft.SelectedMode = viewModel.QuickDraft.ModeOptions.First(static option => option.UseHex);
        viewModel.QuickDraft.TerminatorMode = SendTerminatorMode.Crlf;
        viewModel.UpdateQuickCommandCommand.Execute(script);

        var updated = Assert.Single(viewModel.QuickCommands);
        Assert.Same(script, updated);
        Assert.Equal("改名", updated.Name);
        Assert.Equal("AA BB", updated.Content);
        Assert.True(updated.UseHex);
        Assert.Equal(SendTerminatorMode.Crlf, updated.TerminatorMode);
        Assert.Equal(1, saved);
        // 保存后草稿清空
        Assert.Equal(string.Empty, viewModel.QuickDraft.Name);
    }

    [Fact]
    public void 编辑快捷指令_名称为空时不修改并提示错误()
    {
        var viewModel = new SocketSessionViewModel(new StubSocketSessionFactory(), new SocketSessionConfig { Name = "S" });
        AddQuickCommand(viewModel, "快捷1");
        var script = Assert.Single(viewModel.QuickCommands);

        viewModel.QuickDraft.LoadFrom(script);
        viewModel.QuickDraft.Name = " ";
        viewModel.UpdateQuickCommandCommand.Execute(script);

        Assert.Equal("快捷1", script.Name);
        Assert.Equal(LangStrings.Get("Script_ErrorName"), viewModel.QuickDraft.ErrorMessage);
    }

    [Fact]
    public async Task 删除快捷指令_未确认时保留_确认后移除并清空下拉选中项()
    {
        var keepDialog = new NullDialogService();
        var keep = new SocketSessionViewModel(new StubSocketSessionFactory(), new SocketSessionConfig { Name = "S" }, dialogService: keepDialog);
        AddQuickCommand(keep, "快捷1");
        AddQuickCommand(keep, "快捷2");
        var target = keep.QuickCommands[0];
        keep.SelectedQuickCommand = target;

        await keep.ConfirmDeleteQuickCommandCommand.ExecuteAsync(target);

        Assert.Equal(2, keep.QuickCommands.Count);
        Assert.Same(target, keep.SelectedQuickCommand);
        Assert.Equal(LangStrings.Get("Mobile_DeleteQuickCommand"), keepDialog.LastConfirmTitle);
        Assert.Equal(LangStrings.Get("Script_DeleteQuickConfirm"), keepDialog.LastConfirmMessage);

        var remove = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig { Name = "S" },
            dialogService: new NullDialogService(confirm: true));
        AddQuickCommand(remove, "快捷1");
        AddQuickCommand(remove, "快捷2");
        var removed = remove.QuickCommands[0];
        remove.SelectedQuickCommand = removed;

        await remove.ConfirmDeleteQuickCommandCommand.ExecuteAsync(removed);

        Assert.Equal("快捷2", Assert.Single(remove.QuickCommands).Name);
        Assert.Null(remove.SelectedQuickCommand);
    }

    [Fact]
    public void 快捷指令占位文案_没有快捷指令时提示新建_有则提示选择()
    {
        var viewModel = new SocketSessionViewModel(new StubSocketSessionFactory(), new SocketSessionConfig { Name = "S" });
        Assert.Equal(LangStrings.Get("Mobile_QuickCommandEmptyHint"), viewModel.QuickCommandPlaceholder);

        AddQuickCommand(viewModel, "快捷1");
        Assert.Equal(LangStrings.Get("Mobile_QuickCommandPick"), viewModel.QuickCommandPlaceholder);

        viewModel.DeleteQuickCommandCommand.Execute(viewModel.QuickCommands[0]);
        Assert.Equal(LangStrings.Get("Mobile_QuickCommandEmptyHint"), viewModel.QuickCommandPlaceholder);
    }

    private static void AddQuickCommand(SocketSessionViewModel viewModel, string name)
    {
        viewModel.QuickDraft.Name = name;
        viewModel.QuickDraft.Content = "02210";
        viewModel.AddQuickCommandCommand.Execute(null);
    }

    private static SocketSessionViewModel CreateExportViewModel(IDialogService dialogService)
    {
        var viewModel = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig { Name = "S" },
            dialogService: dialogService);
        // 固定时间戳，路径导出与流式导出才能逐字比对
        var time = new DateTimeOffset(2026, 12, 18, 10, 30, 0, TimeSpan.Zero);
        viewModel.LogEntries.Add(new SocketLogEntry(time, true, "127.0.0.1:8080", "01 02", useHex: true));
        viewModel.LogEntries.Add(new SocketLogEntry(time, false, "127.0.0.1:8080", "AA BB", useHex: true));
        viewModel.LogEntries.Add(new SocketLogEntry(time, false, string.Empty, "已连接", isSystem: true));
        return viewModel;
    }

    [Fact]
    public async Task 发送文件_按原始字节分块发送且不附加校验或结束符()
    {
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig { Name = "S" });
        viewModel.StartSessionCommand.Execute(null);
        viewModel.ChecksumMode = SendChecksumMode.Sum8;
        viewModel.TerminatorMode = SendTerminatorMode.Crlf;

        var data = new byte[2500];
        new Random(7).NextBytes(data);
        await viewModel.SendFileStreamAsync(new MemoryStream(data), "a.bin");

        var frames = factory.Session.SentFrames;
        Assert.Equal(3, frames.Count);
        Assert.Equal(data, frames.SelectMany(static frame => frame).ToArray());
        Assert.False(viewModel.IsSendingFile);
        Assert.Equal(100, viewModel.FileSendProgress);
        var log = viewModel.LogEntries[^1];
        Assert.True(log.IsSystem);
        Assert.Equal(LangStrings.Format("Serial_LogFileSent", "a.bin", 2500), log.Content);
    }

    [Fact]
    public async Task 发送文件_经选择器返回的流发送并释放流()
    {
        var factory = new StubSocketSessionFactory();
        var stream = new MemoryStream([1, 2, 3, 4, 5]);
        var dialog = new MemoryStreamDialogService { OpenReadResult = (stream, "pick.bin") };
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig { Name = "S" }, dialogService: dialog);
        viewModel.StartSessionCommand.Execute(null);

        await viewModel.SendFileCommand.ExecuteAsync(null);

        Assert.Equal(1, dialog.OpenReadCount);
        Assert.Equal([1, 2, 3, 4, 5], Assert.Single(factory.Session.SentFrames));
        Assert.False(stream.CanRead);
        Assert.Equal(LangStrings.Format("Serial_LogFileSent", "pick.bin", 5), viewModel.LogEntries[^1].Content);
    }

    [Fact]
    public async Task 发送文件_会话未启动时提示且不打开选择器()
    {
        var factory = new StubSocketSessionFactory();
        var dialog = new MemoryStreamDialogService { OpenReadResult = (new MemoryStream([1]), "x.bin") };
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig { Name = "S" }, dialogService: dialog);

        await viewModel.SendFileCommand.ExecuteAsync(null);

        Assert.Equal(0, dialog.OpenReadCount);
        Assert.Empty(factory.Session.SentFrames);
    }

    [Fact]
    public async Task 发送文件_取消后停止发送并记录取消日志()
    {
        var factory = new StubSocketSessionFactory();
        var viewModel = new SocketSessionViewModel(factory, new SocketSessionConfig { Name = "S" });
        viewModel.StartSessionCommand.Execute(null);

        var sendTask = viewModel.SendFileStreamAsync(new SlowStream(5 * 1024, TimeSpan.FromMilliseconds(60)), "big.bin");
        await Task.Delay(150);
        viewModel.CancelSendFileCommand.Execute(null);
        await sendTask;

        Assert.False(viewModel.IsSendingFile);
        Assert.InRange(factory.Session.SentFrames.Count, 1, 4);
        Assert.Equal(LangStrings.Get("Serial_LogFileSendCancelled"), viewModel.LogEntries[^1].Content);
    }

    /// <summary>每次读取延迟一段时间的只读流，用于验证发送中途取消</summary>
    private sealed class SlowStream(int length, TimeSpan delay)
        : MemoryStream(Enumerable.Range(0, length).Select(static i => (byte)i).ToArray())
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(delay, cancellationToken);
            return await base.ReadAsync(buffer, cancellationToken);
        }
    }

    /// <summary>流式保存 / 打开对话框桩：保存写入 SaveStream、打开返回 OpenReadResult（模拟 Android 选择器返回的流）</summary>
    private sealed class MemoryStreamDialogService : IDialogService
    {
        /// <summary>保存选择器返回的流</summary>
        public MemoryStream? SaveStream { get; set; }

        /// <summary>打开选择器返回的流与显示名</summary>
        public (Stream Stream, string Name)? OpenReadResult { get; set; }

        /// <summary>打开选择器被调用的次数</summary>
        public int OpenReadCount { get; private set; }

        public Task<Stream?> OpenSaveFileAsync(string name, string defaultExtension, string fileTypeLabel, IReadOnlyList<string> patterns)
            => Task.FromResult<Stream?>(SaveStream);

        public Task<(Stream Stream, string Name)?> OpenReadFileAsync(string title, IReadOnlyList<string>? patterns = null)
        {
            OpenReadCount++;
            return Task.FromResult(OpenReadResult);
        }

        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message) => Task.FromResult(false);

        public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
            => Task.FromResult<SocketSessionDialogResult?>(null);

        public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
            => Task.FromResult<SerialSessionDialogResult?>(null);

        public Task<string?> PickSaveFilePathAsync(string suggestedFileName) => Task.FromResult<string?>(null);

        public Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null) => Task.FromResult<string?>(null);
    }

    [Fact]
    public async Task 导出通讯内容_无内容时不生成文件()
    {
        var path = Path.Combine(Path.GetTempPath(), $"DevicePollerExport_{Guid.NewGuid():N}.txt");
        var viewModel = new SocketSessionViewModel(
            new StubSocketSessionFactory(),
            new SocketSessionConfig { Name = "S" },
            dialogService: new NullDialogService { SaveFilePath = path });

        await viewModel.ExportLogCommand.ExecuteAsync(null);

        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task 会话主发送与快捷指令_按各自文本编码发送且切换编码不改历史记录()
    {
        var factory = new StubSocketSessionFactory();
        var vm = new SocketSessionViewModel(
            factory,
            new SocketSessionConfig
            {
                Name = "TCP设备",
                Settings = new SocketSessionSettings
                {
                    Kind = SocketSessionKind.TcpClient,
                    UseHex = false,
                    TextEncoding = TextEncodingKind.Gbk,
                },
            });

        await vm.StartSessionCommand.ExecuteAsync(null);
        vm.InputText = "温度正常";
        await vm.SendCommand.ExecuteAsync(null);

        Assert.True(MessageDataEncoder.TryParse("温度正常", false, TextEncodingKind.Gbk, out var gbkBytes));
        Assert.Equal(gbkBytes, factory.Session.SentFrames[0]);
        var firstLog = vm.LogEntries.Last(e => !e.IsSystem);
        Assert.Equal("温度正常", firstLog.Content);
        Assert.Equal("GBK", firstLog.ModeLabel);

        // 切换会话文本编码为 UTF-8，历史日志保持原内容与 GBK 标签不变
        vm.TextEncoding = TextEncodingKind.Utf8;
        Assert.Equal("温度正常", firstLog.Content);
        Assert.Equal("GBK", firstLog.ModeLabel);

        // 在会话为 UTF-8 时执行一条独立设置为 GBK 的快捷指令，严格按脚本自身 GBK 发出
        vm.QuickDraft.Name = "查温度";
        vm.QuickDraft.Content = "温度";
        vm.QuickDraft.TextEncoding = TextEncodingKind.Gbk;
        vm.AddQuickCommandCommand.Execute(null);
        var quick = Assert.Single(vm.QuickCommands);
        Assert.Equal(TextEncodingKind.Gbk, quick.TextEncoding);

        await vm.SendScriptCommand.ExecuteAsync(quick);
        Assert.True(MessageDataEncoder.TryParse("温度", false, TextEncodingKind.Gbk, out var gbkQuick));
        Assert.Equal(gbkQuick, factory.Session.SentFrames[1]);
        Assert.Equal("GBK", vm.LogEntries.Last(e => !e.IsSystem).ModeLabel);
    }

    [Fact]
    public async Task 暂停滚动与实时落盘_文本模式完整异步写入磁盘()
    {
        var path = Path.Combine(Path.GetTempPath(), $"DevicePollerSocketLive_{Guid.NewGuid():N}.log");
        try
        {
            var vm = CreateStartedSession();
            Assert.False(vm.PauseAutoScroll);
            vm.PauseAutoScroll = true;
            Assert.True(vm.PauseAutoScroll);

            await vm.StartFileLoggingAsync(path);
            Assert.True(vm.IsFileLogging);
            Assert.Equal(path, vm.FileLogPath);

            vm.InputText = "PING";
            await vm.SendCommand.ExecuteAsync(null);
            await vm.StopFileLoggingAsync();

            Assert.False(vm.IsFileLogging);
            Assert.Equal(string.Empty, vm.FileLogPath);
            var content = await File.ReadAllTextAsync(path);
            Assert.Contains("PING", content);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
