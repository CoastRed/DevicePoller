using DevicePoller.ViewModels.Socket;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using DevicePoller.ViewModels.Serial;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Serial;

public sealed class SerialSessionViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "dp_serial_vm_" + Guid.NewGuid().ToString("N"));

    private sealed class RecordingToastService : IToastService
    {
        public List<string> Errors { get; } = [];
        public List<string> Successes { get; } = [];

        public void ShowSuccess(string message) => Successes.Add(message);
        public void ShowWarning(string message) { }
        public void ShowError(string message) => Errors.Add(message);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private static SerialSessionConfig CreateConfig(Action<SerialSessionConfig>? configure = null)
    {
        var config = new SerialSessionConfig
        {
            Name = "测试串口",
            Settings = new SerialSessionSettings
            {
                PortName = "COM3",
                BaudRate = 115200,
                FrameMode = SerialFrameMode.Raw,
                FrameTimeoutMilliseconds = 0,
            },
        };
        configure?.Invoke(config);
        return config;
    }

    [Fact]
    public async Task 打开与发送HEX附加CRC16_以及奇数位HEX拦截与历史去重置顶()
    {
        var factory = new StubSerialSessionFactory();
        var toast = new RecordingToastService();
        var config = CreateConfig(c => c.Settings = c.Settings with
        {
            UseHex = true,
            ChecksumMode = SendChecksumMode.Crc16Modbus,
        });
        await using var vm = new SerialSessionViewModel(factory, config, toast, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);

        await vm.OpenSessionAsync();
        Assert.Equal(SerialSessionState.Open, vm.State);
        Assert.True(vm.IsOpen);
        Assert.True(vm.CtsHolding);

        // 奇数位 HEX 拦截
        vm.InputText = "01 0";
        await vm.SendCommand.ExecuteAsync(null);
        Assert.Empty(factory.CreatedSessions[0].SentPayloads);
        Assert.NotEmpty(toast.Errors);

        // 合法 HEX 附加 CRC16-Modbus（01 03 00 00 00 02 -> C4 0B）
        vm.InputText = "01 03 00 00 00 02";
        await vm.SendCommand.ExecuteAsync(null);
        var sent = Assert.Single(factory.CreatedSessions[0].SentPayloads);
        Assert.Equal([0x01, 0x03, 0x00, 0x00, 0x00, 0x02, 0xC4, 0x0B], sent);
        Assert.Equal(8, vm.TxBytes);
        Assert.Equal(1, vm.TxFrames);
        Assert.Equal(["01 03 00 00 00 02"], vm.SendHistory);

        // 发送新值后重发旧值去重置顶
        vm.InputText = "01 06";
        await vm.SendCommand.ExecuteAsync(null);
        vm.InputText = "01 03 00 00 00 02";
        await vm.SendCommand.ExecuteAsync(null);
        Assert.Equal(["01 03 00 00 00 02", "01 06"], vm.SendHistory);
    }

    [Fact]
    public async Task GBK文本收发_切换文本编码不重解码历史记录()
    {
        var factory = new StubSerialSessionFactory();
        var config = CreateConfig(c => c.Settings = c.Settings with { UseHex = false, TextEncoding = TextEncodingKind.Gbk });
        await using var vm = new SerialSessionViewModel(factory, config, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);

        await vm.OpenSessionAsync();
        vm.InputText = "温度正常";
        await vm.SendCommand.ExecuteAsync(null);

        Assert.True(MessageDataEncoder.TryParse("温度正常", false, TextEncodingKind.Gbk, out var expectedGbk));
        Assert.Equal(expectedGbk, factory.CreatedSessions[0].SentPayloads[0]);

        // 模拟设备回复 GBK 字节
        factory.CreatedSessions[0].SimulateReceive(expectedGbk);
        var txEntry = vm.LogEntries.Last(e => e.IsOutgoing);
        var rxEntry = vm.LogEntries.Last(e => e.IsIncoming);
        Assert.Equal("温度正常", txEntry.Content);
        Assert.Equal("温度正常", rxEntry.Content);
        Assert.Equal("GBK", rxEntry.ModeTag);

        // 切换文本编码为 UTF-8 后，历史收发记录不被重新解码，仍保留原始 GBK 解码结果
        vm.TextEncoding = TextEncodingKind.Utf8;
        Assert.Equal("温度正常", txEntry.Content);
        Assert.Equal("温度正常", rxEntry.Content);
        Assert.Equal("GBK", rxEntry.ModeTag);

        // 后续新收发按 UTF-8 生效
        vm.InputText = "湿度";
        await vm.SendCommand.ExecuteAsync(null);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("湿度"), factory.CreatedSessions[0].SentPayloads[1]);
        Assert.Equal("UTF-8", vm.LogEntries.Last(e => e.IsOutgoing).ModeTag);

        // 切换为十六进制模式后，历史记录内容与模式均不变，仅后续新收发按十六进制生效
        vm.UseHex = true;
        Assert.Equal("温度正常", txEntry.Content);
        Assert.Equal("温度正常", rxEntry.Content);
        Assert.False(rxEntry.UseHex);
        Assert.Equal("GBK", rxEntry.ModeTag);

        factory.CreatedSessions[0].SimulateReceive([0xAA, 0x55]);
        var hexRx = vm.LogEntries.Last(e => e.IsIncoming);
        Assert.True(hexRx.UseHex);
        Assert.Equal("AA 55", hexRx.Content);
    }

    [Fact]
    public async Task 硬件引脚控制_DTR和RTS实时生效且Break计数递增()
    {
        var factory = new StubSerialSessionFactory();
        await using var vm = new SerialSessionViewModel(factory, CreateConfig(), dispatchToUi: static a => a(), uiFlushIntervalMs: 0);
        await vm.OpenSessionAsync();
        var stub = factory.CreatedSessions[0];

        vm.DtrEnable = true;
        vm.RtsEnable = true;
        await vm.SendBreakCommand.ExecuteAsync(null);
        stub.SimulatePinChanged(new SerialPinState(false, true, true, true));

        Assert.True(stub.CurrentDtr);
        Assert.True(stub.CurrentRts);
        Assert.Equal(1, stub.BreakCount);
        Assert.False(vm.CtsHolding);
        Assert.True(vm.DsrHolding);
        Assert.True(vm.CdHolding);
    }

    [Fact]
    public async Task UI日志上限FIFO裁剪但实时落盘保留全部帧()
    {
        Directory.CreateDirectory(_tempDir);
        var logFile = Path.Combine(_tempDir, "all_frames.bin");
        var factory = new StubSerialSessionFactory();
        await using var vm = new SerialSessionViewModel(
            factory,
            CreateConfig(),
            dispatchToUi: static a => a(),
            maxLogCount: 10,
            uiFlushIntervalMs: 0);

        await vm.OpenSessionAsync();
        await vm.StartFileLoggingAsync(logFile);

        var stub = factory.CreatedSessions[0];
        for (byte i = 1; i <= 25; i++)
        {
            stub.SimulateReceive([i]);
        }

        Assert.Equal(10, vm.LogEntries.Count);
        Assert.Equal(25, vm.RxFrames);
        Assert.Equal(25, vm.RxBytes);

        await vm.StopFileLoggingAsync();
        var dumped = await File.ReadAllBytesAsync(logFile);
        Assert.Equal(25, dumped.Length);
        Assert.Equal(1, dumped[0]);
        Assert.Equal(25, dumped[^1]);
    }

    [Fact]
    public async Task HEX分组匹配自动回复命中并附加CRC16()
    {
        var factory = new StubSerialSessionFactory();
        var config = CreateConfig(c =>
        {
            c.Settings = c.Settings with { UseHex = true };
            c.PresetMessages.Add(new SocketPresetMessageConfig
            {
                Name = "模拟从站应答",
                Content = "{1} 03 02 00 FA",
                UseHex = true,
                ScriptType = DebugScriptType.AutoReply,
                Enabled = true,
                GroupMatchRules = "1=01, 2=03",
                MatchLengthEnabled = true,
                MatchLength = 8,
                ChecksumMode = SendChecksumMode.Crc16Modbus,
                ReplyDelayMilliseconds = 0,
            });
        });

        await using var vm = new SerialSessionViewModel(factory, config, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);
        await vm.OpenSessionAsync();
        var stub = factory.CreatedSessions[0];

        // 触发匹配请求
        stub.SimulateReceive([0x01, 0x03, 0x00, 0x00, 0x00, 0x01, 0x84, 0x0A]);
        await Task.Delay(50);

        var reply = Assert.Single(stub.SentPayloads);
        Assert.Equal([0x01, 0x03, 0x02, 0x00, 0xFA], reply[..5]);
        Assert.Equal(7, reply.Length);
    }

    [Fact]
    public async Task 端口占用打开失败进入Faulted并弹出友好提示()
    {
        var factory = new StubSerialSessionFactory();
        factory.EnqueueBuilder(s => new StubSerialSession(s)
        {
            OpenException = new UnauthorizedAccessException("Access to port COM3 is denied."),
        });
        var toast = new RecordingToastService();
        await using var vm = new SerialSessionViewModel(factory, CreateConfig(), toast, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);

        await vm.OpenSessionAsync();

        Assert.Equal(SerialSessionState.Faulted, vm.State);
        Assert.False(vm.IsOpen);
        Assert.NotEmpty(toast.Errors);
    }

    [Fact]
    public async Task 意外拔线且开启自动重连后自动恢复Open状态()
    {
        var factory = new StubSerialSessionFactory();
        var first = new StubSerialSession(CreateConfig().Settings);
        var failedRetry = new StubSerialSession(CreateConfig().Settings) { OpenException = new IOException("设备未就绪") };
        var recovered = new StubSerialSession(CreateConfig().Settings);
        factory.EnqueueBuilder(_ => first);
        factory.EnqueueBuilder(_ => failedRetry);
        factory.EnqueueBuilder(_ => recovered);

        var config = CreateConfig(c => c.Settings = c.Settings with
        {
            AutoReconnect = true,
            ReconnectIntervalMilliseconds = 500,
        });
        await using var vm = new SerialSessionViewModel(factory, config, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);
        await vm.OpenSessionAsync();
        Assert.Equal(SerialSessionState.Open, vm.State);

        first.SimulateUnexpectedDisconnect("USB 拔出");
        Assert.Equal(SerialSessionState.Reconnecting, vm.State);

        // 等待两次重连间隔（第 1 次失败，第 2 次成功）
        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (vm.State != SerialSessionState.Open && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.Equal(SerialSessionState.Open, vm.State);
        Assert.True(recovered.IsOpen);
    }

    [Fact]
    public async Task 文件分块发送支持中途取消与脚本JSON导入()
    {
        Directory.CreateDirectory(_tempDir);
        var binPath = Path.Combine(_tempDir, "payload.bin");
        await File.WriteAllBytesAsync(binPath, new byte[4096]);

        var factory = new StubSerialSessionFactory();
        var startedFirstChunk = new TaskCompletionSource();
        var releaseFirstChunk = new TaskCompletionSource();
        factory.EnqueueBuilder(s => new StubSerialSession(s)
        {
            OnSendAsync = async (_, ct) =>
            {
                startedFirstChunk.TrySetResult();
                await releaseFirstChunk.Task.WaitAsync(ct);
            },
        });

        await using var vm = new SerialSessionViewModel(factory, CreateConfig(), dispatchToUi: static a => a(), uiFlushIntervalMs: 0);
        await vm.OpenSessionAsync();

        var sendTask = vm.SendFileFromPathAsync(binPath);
        await startedFirstChunk.Task;
        vm.CancelFileSendCommand.Execute(null);
        await sendTask;

        Assert.False(vm.IsSendingFile);
        Assert.Empty(factory.CreatedSessions[0].SentPayloads);

        // 导入脚本 JSON
        var jsonPath = Path.Combine(_tempDir, "scripts.json");
        var json = DebugPresetMessageSerializer.Serialize([
            new SocketPresetMessageConfig { Name = "读版本", Content = "AT+VER", ScriptType = DebugScriptType.Manual },
        ]);
        await File.WriteAllTextAsync(jsonPath, json);

        // 手动类型导入后归入快捷指令列表，不进入脚本列表
        var imported = await vm.ImportScriptsFromPathAsync(jsonPath);
        Assert.Equal(1, imported);
        var quick = Assert.Single(vm.QuickCommands);
        Assert.Equal("读版本", quick.Name);
        Assert.Empty(vm.Scripts);
    }

    [Fact]
    public async Task 高频十万字节吞吐_统计精确且UI裁剪在上限内同时实时落盘零丢字节()
    {
        Directory.CreateDirectory(_tempDir);
        var binDump = Path.Combine(_tempDir, "stress_100k.bin");
        var factory = new StubSerialSessionFactory();
        await using var vm = new SerialSessionViewModel(
            factory,
            CreateConfig(),
            dispatchToUi: static a => a(),
            maxLogCount: SerialSessionViewModel.DefaultMaxLogCount,
            uiFlushIntervalMs: 0);

        await vm.OpenSessionAsync();
        await vm.StartFileLoggingAsync(binDump);

        var stub = factory.CreatedSessions[0];
        var chunk = new byte[20];
        for (var i = 0; i < chunk.Length; i++)
        {
            chunk[i] = (byte)(i + 1);
        }

        // 连续推送 5,200 帧 × 20 字节 = 104,000 字节（超过 5,000 条 UI 上限）
        const int frameCount = 5200;
        for (var i = 0; i < frameCount; i++)
        {
            stub.SimulateReceive(chunk);
        }

        Assert.Equal(frameCount, vm.RxFrames);
        Assert.Equal(frameCount * chunk.Length, vm.RxBytes);
        Assert.Equal(SerialSessionViewModel.DefaultMaxLogCount, vm.LogEntries.Count);

        await vm.StopFileLoggingAsync();
        var dumped = await File.ReadAllBytesAsync(binDump);
        Assert.Equal(frameCount * chunk.Length, dumped.Length);
    }

    [Fact]
    public async Task 脚本抽屉与日志复制命令_与网络调试页交互对齐()
    {
        var factory = new StubSerialSessionFactory();
        var toast = new RecordingToastService();
        var clipboardText = string.Empty;
        var clipboard = new InlineClipboard(value => clipboardText = value);
        await using var vm = new SerialSessionViewModel(
            factory,
            CreateConfig(),
            toast,
            clipboard,
            dispatchToUi: static a => a(),
            uiFlushIntervalMs: 0);

        await vm.OpenSessionAsync();

        // 页签切换命令
        vm.SetDrawerTabCommand.Execute("Manage");
        Assert.Equal(SocketScriptDrawerTab.Manage, vm.ActiveDrawerTab);
        vm.SetDrawerTabCommand.Execute("Quick");
        Assert.Equal(SocketScriptDrawerTab.Quick, vm.ActiveDrawerTab);

        // 快捷指令新增 → 发送 → 气泡确认删除
        vm.QuickDraft.Name = "心跳";
        vm.QuickDraft.Content = "PING";
        vm.AddQuickCommandCommand.Execute(null);
        var script = Assert.Single(vm.QuickCommands);
        Assert.Empty(vm.Scripts);

        await vm.SendScriptCommand.ExecuteAsync(script);
        Assert.Single(factory.CreatedSessions[0].SentPayloads);

        // 编辑命令切换至脚本管理并加载表单
        vm.OpenEditScriptFormCommand.Execute(script);
        Assert.Equal(SocketScriptDrawerTab.Manage, vm.ActiveDrawerTab);
        Assert.Equal("心跳", vm.ScriptForm.Name);

        // 复制日志命令写入剪贴板并弹轻提示
        var txLog = vm.LogEntries.Last(e => e.IsOutgoing);
        vm.CopyLogEntryCommand.Execute(txLog);
        Assert.Equal("PING", clipboardText);
        Assert.NotEmpty(toast.Successes);

        // 气泡确认删除命令移除快捷指令
        vm.DeleteQuickCommandCommand.Execute(script);
        Assert.Empty(vm.QuickCommands);
    }

    [Fact]
    public async Task 快捷指令与脚本分属两个列表_保存配置时合并导出()
    {
        var factory = new StubSerialSessionFactory();
        var config = CreateConfig(c =>
        {
            c.PresetMessages.Add(new SocketPresetMessageConfig { Name = "定时轮询", Content = "01 03", ScriptType = DebugScriptType.Timed, Enabled = false, IntervalMilliseconds = 1000 });
            c.PresetMessages.Add(new SocketPresetMessageConfig { Name = "已存快捷", Content = "AT", ScriptType = DebugScriptType.Manual });
        });
        await using var vm = new SerialSessionViewModel(factory, config, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);

        // 恢复配置时按类型各归各列表
        var quick = Assert.Single(vm.QuickCommands);
        Assert.Equal("已存快捷", quick.Name);
        var script = Assert.Single(vm.Scripts);
        Assert.Equal("定时轮询", script.Name);

        vm.QuickDraft.Name = "新快捷";
        vm.QuickDraft.Content = "AT+VER";
        vm.AddQuickCommandCommand.Execute(null);
        Assert.Equal(2, vm.QuickCommands.Count);
        Assert.Single(vm.Scripts);

        // 保存工程时两类条目一起写入配置（快捷指令在前、脚本在后）
        var saved = vm.ToConfig().PresetMessages;
        Assert.Equal(["已存快捷", "新快捷", "定时轮询"], saved.Select(static s => s.Name));

        // 删除快捷指令不影响脚本列表
        vm.DeleteQuickCommandCommand.Execute(quick);
        Assert.Equal("新快捷", Assert.Single(vm.QuickCommands).Name);
        Assert.Single(vm.Scripts);
    }

    private sealed class InlineClipboard(Action<string> onSet) : IClipboardService
    {
        public void SetText(string text) => onSet(text);
    }

    [Fact]
    public async Task ExportScripts_无快捷指令和脚本时仅提示不弹窗不导出()
    {
        Directory.CreateDirectory(_tempDir);
        var exportPath = Path.Combine(_tempDir, "should_not_exist.json");
        var factory = new StubSerialSessionFactory();
        var toast = new RecordingToastService();
        var dialog = new NullDialogService { SaveFilePath = exportPath };
        await using var vm = new SerialSessionViewModel(
            factory,
            CreateConfig(),
            toast,
            dialogService: dialog,
            dispatchToUi: static a => a(),
            uiFlushIntervalMs: 0);

        await vm.ExportScriptsCommand.ExecuteAsync(null);

        Assert.False(File.Exists(exportPath));
        Assert.Single(toast.Errors);
    }

    [Fact]
    public async Task 快捷指令与自动回复使用脚本独立文本编码_不受会话编码切换影响()
    {
        var factory = new StubSerialSessionFactory();
        // 会话默认使用 UTF-8
        var config = CreateConfig(c =>
        {
            c.Settings = c.Settings with { UseHex = false, TextEncoding = TextEncodingKind.Utf8 };
            c.PresetMessages.Add(new SocketPresetMessageConfig
            {
                Name = "GBK自动应答",
                Content = "已确认",
                UseHex = false,
                TextEncoding = TextEncodingKind.Gbk,
                ScriptType = DebugScriptType.AutoReply,
                Enabled = true,
                MatchType = DebugMatchType.Contains,
                MatchPattern = "报警",
            });
        });

        await using var vm = new SerialSessionViewModel(factory, config, dispatchToUi: static a => a(), uiFlushIntervalMs: 0);
        await vm.OpenSessionAsync();

        // 新增一条 GBK 快捷指令（此时会话仍为 UTF-8）
        vm.QuickDraft.Name = "查温度";
        vm.QuickDraft.Content = "温度";
        vm.QuickDraft.TextEncoding = TextEncodingKind.Gbk;
        vm.AddQuickCommandCommand.Execute(null);
        var quick = Assert.Single(vm.QuickCommands);
        Assert.Equal(TextEncodingKind.Gbk, quick.TextEncoding);
        Assert.Equal("GBK", quick.EncodingDisplay);

        await vm.SendScriptCommand.ExecuteAsync(quick);
        Assert.True(MessageDataEncoder.TryParse("温度", false, TextEncodingKind.Gbk, out var gbkQuery));
        Assert.Equal(gbkQuery, factory.CreatedSessions[0].SentPayloads[0]);
        Assert.Equal("GBK", vm.LogEntries.Last(e => e.IsOutgoing).ModeTag);

        // 模拟设备发来 GBK 编码的“状态:报警”，即便会话当前是 UTF-8，脚本仍按自身 GBK 命中并回复 GBK 的“已确认”
        Assert.True(MessageDataEncoder.TryParse("状态:报警", false, TextEncodingKind.Gbk, out var gbkAlarm));
        Assert.True(MessageDataEncoder.TryParse("已确认", false, TextEncodingKind.Gbk, out var gbkAck));
        factory.CreatedSessions[0].SimulateReceive(gbkAlarm);
        await Task.Delay(50);

        Assert.Equal(2, factory.CreatedSessions[0].SentPayloads.Count);
        Assert.Equal(gbkAck, factory.CreatedSessions[0].SentPayloads[1]);
        Assert.Equal("GBK", vm.LogEntries.Last(e => e.IsOutgoing).ModeTag);
    }
}
