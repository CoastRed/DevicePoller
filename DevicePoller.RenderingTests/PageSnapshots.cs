using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DevicePoller.Controls;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Core.Logging;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Socket;
using DevicePoller.Core.Socket.TouchSocket;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Dialogs;
using DevicePoller.Views.Plc;
using DevicePoller.Views.Serial;
using DevicePoller.Views.Settings;
using DevicePoller.Views.Shell;
using DevicePoller.Views.Socket;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace DevicePoller.RenderingTests;

/// <summary>
/// 页面离屏渲染快照：用与桌面端一致的主题、样式和字体把各页面渲染成 PNG 写入 artifacts/render
/// 本身不做像素断言，只保证"能渲染出图"，供人工检查或后续补充像素级回归
/// 快照表达不了的指针交互（如拖动侧栏分隔条）用无头输入模拟，在截帧前驱动并断言
/// </summary>
public sealed class PageSnapshots
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(RenderTestApp));
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    private static readonly string OutputDir = Path.Combine(RepoRoot, "artifacts", "render");

    #region 快照用例

    [Fact]
    public Task 外壳_连接页() => RenderAsync("shell-connection", () => new MainView { DataContext = CreateMain() }, 1600, 1000);

    [Fact]
    public Task 外壳_监控页()
    {
        var main = CreateMain();
        return RenderAsync("shell-monitor", () =>
        {
            main.SelectedNavItem = main.NavItems[1];
            return new MainView { DataContext = main };
        }, 1600, 1000);
    }

    [Fact]
    public Task 外壳_模拟器页()
    {
        var main = CreateMain();
        return RenderAsync("shell-simulator", () =>
        {
            main.SelectedNavItem = main.NavItems[2];
            return new MainView { DataContext = main };
        }, 1600, 1000);
    }

    [Fact]
    public Task 外壳_网络调试页()
    {
        var main = CreateMain();
        AddSocketSessions(main.SocketDebug);
        return RenderAsync("shell-socket", () =>
        {
            main.SelectedNavItem = main.NavItems[3];
            return new MainView { DataContext = main };
        }, 1600, 1000, OpenScriptDrawer);
    }

    [Fact]
    public Task 外壳_网络调试页_日志列表()
    {
        var main = CreateMain();
        AddSocketSessions(main.SocketDebug);
        return RenderAsync("shell-socket-log", () =>
        {
            main.SelectedNavItem = main.NavItems[3];
            return new MainView { DataContext = main };
        }, 1600, 1000);
    }

    [Fact]
    public Task 外壳_串口调试页_抽屉展开()
    {
        var main = CreateMain();
        AddSerialSessions(main.SerialDebug);
        return RenderAsync("shell-serial-drawer", () =>
        {
            main.SelectedNavItem = main.NavItems[4];
            return new MainView { DataContext = main };
        }, 1600, 1000, OpenScriptDrawer);
    }

    [Fact]
    public Task 外壳_设置页()
    {
        var main = CreateMain();
        return RenderAsync("shell-settings", () =>
        {
            main.SelectedNavItem = main.NavItems[5];
            return new MainView { DataContext = main };
        }, 1600, 1000);
    }

    [Fact]
    public Task 只读连接_连接页()
        => RenderAsync("readonly-connection", () => new MainView { DataContext = CreateMain(readOnly: true) }, 1600, 1000);

    [Fact]
    public Task 只读连接_监控页()
    {
        var main = CreateMain(readOnly: true);
        return RenderAsync("readonly-monitor", () =>
        {
            main.SelectedNavItem = main.NavItems[1];
            return new MainView { DataContext = main };
        }, 1600, 1000);
    }

    [Fact]
    public Task 换算点位_监控页行内浮层()
        => RenderTransformAsync("monitor-transform-row", "设置", skip: 1);

    [Fact]
    public Task 换算点位_监控页新增浮层()
        => RenderTransformAsync("monitor-transform-add", "换算 / 位");

    [Fact]
    public Task 监控页_历史浮层()
        => RenderTransformAsync("monitor-history", "历史", record: true);

    // 带换算、位与枚举点位的监控页，在最小窗口尺寸下点开指定浮层按钮
    private static Task RenderTransformAsync(string name, string buttonText, int skip = 0, bool record = false)
    {
        var main = CreateMain();
        var group = main.Monitor.Groups[0];
        group.TryAddPoint(1, "油温", ModbusFunctionCode.ReadHoldingRegisters, 10, RegisterDataType.Int16, null,
            new PointValueTransform { Scale = 0.1m, Unit = "℃" });
        group.TryAddPoint(1, "泵状态", ModbusFunctionCode.ReadHoldingRegisters, 11, RegisterDataType.UInt16, null,
            new PointValueTransform { BitIndex = 3, EnumMap = "0=停止, 1=运行" });
        foreach (var row in group.Points)
        {
            row.Update("23.5 ℃");
        }

        group.Points[1].IsRecorded = record;
        return RenderAsync(name, () =>
        {
            main.SelectedNavItem = main.NavItems[1];
            return new MainView { DataContext = main };
        }, 1280, 660, window =>
        {
            // 首行是线圈点位（只有枚举映射），寄存器行从第二个按钮起
            var button = window.GetVisualDescendants().OfType<Button>().Where(item => item.Content as string == buttonText && item.IsEffectivelyVisible).Skip(skip).First();
            var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
        });
    }

    public static TheoryData<string, int, double, double> NarrowPages()
    {
        var data = new TheoryData<string, int, double, double>();
        foreach (var (name, index) in new[] { ("connection", 0), ("monitor", 1), ("simulator", 2), ("socket", 3), ("serial", 4), ("settings", 5) })
        {
            data.Add(name, index, 1280, 660);
            data.Add(name, index, 1366, 728);
        }

        return data;
    }

    // 窗口最小尺寸与 1366×768 屏幕可用高度下的各页面，供人工检查裁切与重叠
    [Theory]
    [MemberData(nameof(NarrowPages))]
    public Task 小屏窗口_各页面(string name, int navIndex, double width, double height)
    {
        var main = CreateMain();
        AddSocketSessions(main.SocketDebug);
        AddSerialSessions(main.SerialDebug);
        return RenderAsync($"small-{name}-{width}", () =>
        {
            main.SelectedNavItem = main.NavItems[navIndex];
            return new MainView { DataContext = main };
        }, width, height);
    }

    [Fact]
    public Task 连接对话框表单()
        => RenderAsync("dialog-connection", () => new ConnectionFormView { DataContext = new ConnectionDialogViewModel("连接 1", []) }, 528, 720);

    [Fact]
    public Task 确认框_非破坏性操作()
    {
        return RenderAsync("dialog-action-confirm", () =>
        {
            var view = new ConfirmView();
            view.SetMessage("导入点位表", "可导入 12 个，重复 2 个，错误 1 行。\n第 4 行：连接名不存在 (PLC-X)", "导入");
            return view;
        }, 440, 300);
    }

    [Fact]
    public Task 超限点位_监控页行高亮()
    {
        var main = CreateMain();
        main.Monitor.Groups[0].Points.First(point => point.Name == "温度").IsOverLimit = true;
        return RenderAsync("monitor-over-limit", () =>
        {
            main.SelectedNavItem = main.NavItems[1];
            return new MainView { DataContext = main };
        }, 1280, 660);
    }

    [Theory]
    [InlineData("monitor-trend", "Light")]
    [InlineData("monitor-trend-dark", "Dark")]
    public async Task 趋势曲线弹框(string name, string theme)
    {
        var main = CreateMain();
        var themes = new ThemeService();
        await RenderAsync(name, () =>
        {
            themes.Apply(theme);
            main.SelectedNavItem = main.NavItems[1];
            var monitor = main.Monitor;
            monitor.IsTrendOpen = true;
            foreach (var item in monitor.TrendPoints.Take(2))
            {
                item.IsSelected = true;
                for (var i = 0; i < 120; i++)
                {
                    // 中间留一段读取失败，检查断点不连线
                    if (i is > 50 and < 70)
                    {
                        item.Row.MarkReadFailed();
                    }
                    else
                    {
                        item.Row.Update(new PointValue(item.Row.IsCoilWritable && i % 40 < 20, [(ushort)(50 + 30 * Math.Sin(i / 12.0))]));
                    }

                    Thread.Sleep(2);
                }
            }

            monitor.IsTrendPaused = true;
            monitor.IsTrendPaused = false;
            return new MainView { DataContext = main };
        }, 1280, 660);
        await Session.Dispatch(() => themes.Apply("Light"), CancellationToken.None);
    }

    [Fact]
    public Task 趋势曲线_指针移动出游标读数_滚轮缩放后保持视图()
    {
        var main = CreateMain();
        return RenderAsync("monitor-trend-zoom", () =>
        {
            main.SelectedNavItem = main.NavItems[1];
            var monitor = main.Monitor;
            monitor.IsTrendOpen = true;
            var item = monitor.TrendPoints.First(point => point.Row.Name == "温度");
            item.IsSelected = true;
            for (var i = 0; i < 100; i++)
            {
                item.Row.Update(new PointValue(false, [(ushort)i]));
                Thread.Sleep(2);
            }

            monitor.RefreshTrend();
            return new MainView { DataContext = main };
        }, 1280, 660, beforeCapture: window =>
        {
            var monitor = main.Monitor;
            var chart = window.GetVisualDescendants().OfType<TrendChart>().Single();
            var center = chart.TranslatePoint(new Point(chart.Bounds.Width / 2, chart.Bounds.Height / 2), window)!.Value;

            window.MouseMove(center);
            Dispatcher.UIThread.RunJobs();
            Assert.False(string.IsNullOrWhiteSpace(monitor.TrendCursorText));
            var value = double.Parse(monitor.TrendPoints.First(point => point.IsSelected).ValueText, System.Globalization.CultureInfo.InvariantCulture);
            // 指针在横向中点，读数应落在递增序列中段
            Assert.InRange(value, 25, 75);

            var before = chart.Plot.Axes.GetLimits();
            window.MouseWheel(center, new Vector(0, 3));
            Dispatcher.UIThread.RunJobs();
            var zoomed = chart.Plot.Axes.GetLimits();
            Assert.True(monitor.IsTrendPaused);
            Assert.True(zoomed.Right - zoomed.Left < before.Right - before.Left, $"缩放前 {before} 缩放后 {zoomed}");

            monitor.RefreshTrend();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(zoomed.Left, chart.Plot.Axes.GetLimits().Left, 8);
            Assert.Equal(zoomed.Right, chart.Plot.Axes.GetLimits().Right, 8);
        });
    }

    [Fact]
    public Task 手机_超限点位列表()
    {
        var main = CreateMain();
        var group = main.Monitor.Groups[0];
        group.Points.First(point => point.Name == "温度").IsOverLimit = true;
        return RenderAsync("phone-over-limit", () => new MonitorGroupMobileView { DataContext = group }, 400, 500);
    }

    [Fact]
    public Task 手机_新增点位表单()
    {
        var main = CreateMain();
        return RenderAsync("phone-point-form", () => new ScrollViewer { Content = new MonitorPointFormView { DataContext = main.Monitor } }, 400, 1000);
    }

    [Fact]
    public Task 手机_换算点位详情()
    {
        var main = CreateMain();
        var group = main.Monitor.Groups[0];
        group.TryAddPoint(1, "油温", ModbusFunctionCode.ReadHoldingRegisters, 10, RegisterDataType.Int16, null,
            new PointValueTransform { Scale = 0.1m, Unit = "℃" });
        var row = group.Points.Single(point => point.Name == "油温");
        row.Update(new PointValue(false, [235]));
        return RenderAsync("phone-point-detail", () => new MonitorPointMobileView { DataContext = row }, 400, 800);
    }

    // 回归守卫：RTU 模式字段最多，对话框仍须放得进最小主窗口高度，底栏按钮可见
    [Fact]
    public async Task 连接对话框_RTU模式不超过小屏高度()
    {
        await Session.Dispatch(() =>
        {
            var viewModel = new ConnectionDialogViewModel("连接 1", []) { TransportDisplay = ModbusTransportDisplay.Rtu };
            var window = new ConnectionDialogWindow { DataContext = viewModel };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();

            using var frame = window.CaptureRenderedFrame();
            Directory.CreateDirectory(OutputDir);
            frame!.Save(Path.Combine(OutputDir, "dialog-connection-rtu.png"), PngBitmapEncoderOptions.Default);
            var cancel = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "CancelButton");
            var bottom = cancel.TranslatePoint(new Point(0, cancel.Bounds.Height), window)!.Value.Y;
            Assert.True(window.Bounds.Height <= 660, $"对话框高度 {window.Bounds.Height}");
            Assert.True(bottom <= window.Bounds.Height, $"取消按钮下缘 {bottom} 超出窗口 {window.Bounds.Height}");
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public Task 小屏窗口_通讯记录页签()
    {
        var hub = new CommunicationTraceHub();
        var main = CreateMain(traceHub: hub);
        var connection = main.Client.Connections[0];
        connection.IsTracing = true;
        hub.Publish(new CommunicationRecord(DateTimeOffset.Now.AddSeconds(-2), "PLC-A", 1, 3, 0, 100, 12, null, null,
            [0x01, 0x03, 0x00, 0x00, 0x00, 0x64, 0x44, 0x21], [.. Enumerable.Range(0, 60).Select(i => (byte)i)]));
        hub.Publish(new CommunicationRecord(DateTimeOffset.Now.AddSeconds(-1), "PLC-A", 1, 6, 5, 1, 8, null, null));
        hub.Publish(new CommunicationRecord(DateTimeOffset.Now, "PLC-A", 2, 3, 40000, 4, 1004, "The data address received in the query is not an allowable address", 2));
        connection.FlushTrace();
        return RenderAsync("small-connection-trace", () => new MainView { DataContext = main }, 1280, 660,
            window => window.GetVisualDescendants().OfType<TabControl>().First(tabs => tabs.Classes.Contains("workMode")).SelectedIndex = 3);
    }

    [Fact]
    public async Task 小屏窗口_扫描页签()
    {
        var main = CreateMain();
        var connection = main.Client.Connections[0];
        connection.ScanLastSlaveId = "3";
        await connection.ScanSlavesCommand.ExecuteAsync(null);
        await RenderAsync("small-connection-scan", () => new MainView { DataContext = main }, 1280, 660,
            window => window.GetVisualDescendants().OfType<TabControl>().First(tabs => tabs.Classes.Contains("workMode")).SelectedIndex = 2);
    }

    [Fact]
    public Task 平板宽度_连接页()
    {
        var main = CreateMain();
        return RenderAsync("tablet-connection", () => new MainView { DataContext = main }, 1024, 768);
    }

    [Fact]
    public Task 桌面窄窗口_连接页堆叠不重叠()
    {
        var main = CreateMain();
        return RenderAsync("narrow-connection", () => new MainView { DataContext = main }, 1000, 768, beforeCapture: AssertCardsStacked);
    }

    [Fact]
    public Task 外壳_拖动侧栏分隔条改变宽度()
    {
        var main = CreateMain();
        main.TogglePaneCommand.Execute(null);
        return RenderAsync("shell-resize", () => new MainView { DataContext = main }, 1600, 1000, beforeCapture: window => DragGrip(window, main));
    }

    [Fact]
    public Task 窄窗口_模拟器页工具栏不溢出()
    {
        var main = CreateMain();
        main.TogglePaneCommand.Execute(null);
        return RenderAsync("narrow-simulator", () =>
        {
            main.SelectedNavItem = main.NavItems[2];
            return new MainView { DataContext = main };
        }, 1400, 806, beforeCapture: AssertToolbarFits);
    }

    #endregion

    #region 数据构造

    private static PollerProject CreateProject(bool readOnly = false) => new()
    {
        Connections =
        [
            new ConnectionConfig
            {
                Name = "PLC-A",
                IsReadOnly = readOnly,
                Group = "车间一",
                Settings = new ModbusConnectionSettings { Transport = ModbusTransport.Tcp, Host = "127.0.0.1", Port = 502 },
            },
            new ConnectionConfig
            {
                Name = "PLC-B",
                Group = "车间二",
                Settings = new ModbusConnectionSettings { Transport = ModbusTransport.Tcp, Host = "192.168.1.10", Port = 502 },
            },
        ],
        MonitorGroups =
        [
            new MonitorGroupConfig
            {
                ConnectionName = "PLC-A",
                Points =
                [
                    new MonitorPointConfig { Name = "温度", Address = 0 },
                    new MonitorPointConfig { Name = "压力", Address = 1 },
                    new MonitorPointConfig { Name = "运行状态", FunctionCode = ModbusFunctionCode.ReadCoils, Address = 0 },
                ],
            },
        ],
        Simulator = new SimulatorConfig
        {
            Servers =
            [
                new SimulatedServerConfig { Name = "虚拟 PLC 1", Port = 1502 },
                new SimulatedServerConfig { Name = "虚拟 PLC 2", Port = 1503 },
            ],
        },
    };

    // 只为让录制相关控件可见；不写入时不会建库
    private static HistoryRecorder CreateRecorder()
        => new(new SqliteHistoryStore(Path.Combine(Path.GetTempPath(), "devicepoller-render-history.db")), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

    private static MainViewModel CreateMain(bool readOnly = false, CommunicationTraceHub? traceHub = null)
    {
        var project = CreateProject(readOnly);
        var factory = new StubProtocolClientFactory();
        var dialog = new NullDialogService();
        var client = new PlcClientViewModel(factory, dialog, project, traceHub);
        var simulator = new PlcSimulatorViewModel(dialog, project, new StubSerialPortEnumerator());
        var monitor = new PlcMonitorViewModel(factory, client, project, dialog, CreateRecorder());
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), project, new StubThemeService(), new StubUpdateService());
        var main = new MainViewModel(client, simulator, monitor, config, project, new StubProjectStore(), dialogService: dialog);
        main.Client.SelectedConnection = client.Connections[0];
        return main;
    }

    private static void AddSocketSessions(SocketDebugViewModel viewModel)
    {
        var session = new SocketSessionViewModel(
            new TouchSocketSessionFactory(),
            new SocketSessionConfig
            {
                Name = "TCP 客户端",
                Group = "联调",
                Settings = new SocketSessionSettings { Kind = SocketSessionKind.TcpClient, Host = "127.0.0.1", Port = 8080 },
            });
        session.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now.AddSeconds(-4), false, "127.0.0.1:8080", "01 03 00 00 00 0A", useHex: true));
        session.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now.AddSeconds(-3), true, "127.0.0.1:8080", "RESULT;;0015134122_26122108062810【刘熄(59)】;;82191580014935176117,84889380431840463493,84889380404692239429"));
        // 自动回复条目按真实路径带脚本名，表头展示为"自动回复 · 脚本名"
        session.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now.AddSeconds(-1), false, "127.0.0.1:8080", "收到Hello", isFromScript: true, directionOverride: DevicePoller.Localization.LangStrings.Get("Socket_DirAutoReply"), sourceName: "收到Hello即回复"));
        session.LogEntries.Add(new SocketLogEntry(DateTimeOffset.Now.AddSeconds(-1), false, "127.0.0.1:8080", "连接已建立", isSystem: true));
        viewModel.Sessions.Add(session);
        viewModel.Sessions.Add(new SocketSessionViewModel(
            new TouchSocketSessionFactory(),
            new SocketSessionConfig
            {
                Name = "UDP 监听",
                Group = "联调",
                Settings = new SocketSessionSettings { Kind = SocketSessionKind.Udp, LocalPort = 9001 },
            }));
        viewModel.SelectedSession = session;
    }

    private static void AddSerialSessions(SerialDebugViewModel viewModel)
    {
        var session = new SerialSessionViewModel(
            new SystemSerialSessionFactory(),
            new SerialSessionConfig
            {
                Name = "串口 1",
                Group = "产线",
                Settings = new SerialSessionSettings { PortName = "COM3", BaudRate = 115200 },
            });
        session.LogEntries.Add(new SerialLogEntry(DateTimeOffset.Now.AddSeconds(-2), SerialLogDirection.Tx, System.Text.Encoding.UTF8.GetBytes("01 03 00 00 00 0A"), useHex: true, textEncoding: TextEncodingKind.Utf8));
        session.LogEntries.Add(new SerialLogEntry(DateTimeOffset.Now.AddSeconds(-1), SerialLogDirection.Rx, System.Text.Encoding.UTF8.GetBytes("RESULT;;0015134122_26122108062810【刘熄(59)】;;82191580014935176117,84889380431840463493,84889380404692239429"), useHex: false, textEncoding: TextEncodingKind.Utf8));
        // 直接加集合不会重建过滤视图，真实路径由节刷队列完成；借一次搜索变化触发重建
        session.SearchText = "RESULT";
        session.SearchText = string.Empty;
        viewModel.Sessions.Add(session);
        viewModel.SelectedSession = session;
    }

    #endregion

    #region 渲染

    // 在无头 UI 线程上创建窗口、跑完布局与渲染后截帧保存
    // 脚本抽屉由视图内的开关控制，不绑 ViewModel，只能从可视树找到开关打开
    private static void OpenScriptDrawer(Window window)
    {
        var toggle = window.GetVisualDescendants().OfType<ToggleButton>().First(item => item.Name == "ScriptSidebarToggle");
        toggle.IsChecked = true;
    }

    // 回归守卫：堆叠模式下写入卡必须整体位于读取卡下方，修复前读取卡靠 MinHeight 溢出到写入卡区域
    private static void AssertCardsStacked(Window window)
    {
        var cards = window.GetVisualDescendants().OfType<Border>().ToList();
        var read = cards.First(card => card.Classes.Contains("readColumn"));
        var write = cards.First(card => card.Classes.Contains("writeColumn"));
        Assert.True(write.Bounds.Y >= read.Bounds.Y + read.Bounds.Height, $"读取卡 {read.Bounds} 与写入卡 {write.Bounds} 重叠");
    }

    // 在分隔条上按下、右拖 60 后松开：宽度随之增加；松开后继续移动不再改变宽度，拖过上限由 ViewModel 裁剪
    private static void DragGrip(Window window, MainViewModel main)
    {
        var grip = window.GetVisualDescendants().OfType<Border>().First(item => item.Name == "ResizeGrip");
        // 分隔条随宽度移动，每次起拖前重新取当前中心
        Point Center() => grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
        var start = Center();
        // 先悬停再按下，与真实输入一致；拖动过程中由分隔条持有指针捕获
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Vector(60, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(start + new Vector(60, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(MainViewModel.DefaultPaneWidth + 60, main.PaneWidth);
        Assert.Equal(MainViewModel.DefaultPaneWidth + 60, main.ExpandedPaneWidth);

        // 松开后继续移动不再改变宽度
        window.MouseMove(start + new Vector(120, 0));
        Assert.Equal(MainViewModel.DefaultPaneWidth + 60, main.PaneWidth);

        // 再次拖过上限时由 ViewModel 裁剪
        var second = Center();
        window.MouseMove(second);
        window.MouseDown(second, MouseButton.Left);
        window.MouseMove(second + new Vector(400, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(second + new Vector(400, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(MainViewModel.MaxPaneWidth, main.PaneWidth);
    }


    // 回归守卫：单行工具栏放不下时必须换行，侧栏开关不得被卡片裁切
    private static void AssertToolbarFits(Window window)
    {
        var toggle = window.GetVisualDescendants().OfType<ToggleButton>().First(item => item.Name == "SidebarToggle");
        var toolbar = toggle.GetVisualAncestors().OfType<Grid>().First(grid => grid.Classes.Contains("simToolbar"));
        Assert.True(toggle.Bounds.Right <= toolbar.Bounds.Width + 0.5, $"侧栏开关右缘 {toggle.Bounds.Right} 超出工具栏宽度 {toolbar.Bounds.Width}");
    }

    private static async Task RenderAsync(string name, Func<Control> factory, double width, double height, Action<Window>? afterShow = null, Action<Window>? beforeCapture = null)
    {
        Directory.CreateDirectory(OutputDir);
        var file = Path.Combine(OutputDir, name + ".png");
        if (File.Exists(file))
        {
            File.Delete(file);
        }

        await Session.Dispatch(() =>
        {
            var window = new Window { Width = width, Height = height, Content = factory() };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            if (afterShow is not null)
            {
                afterShow(window);
                for (var i = 0; i < 12; i++)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Dispatcher.UIThread.RunJobs();
                }
            }

            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();

            beforeCapture?.Invoke(window);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(file, PngBitmapEncoderOptions.Default);
            window.Close();
        }, CancellationToken.None);

        Assert.True(File.Exists(file), file);
    }

    #endregion
}