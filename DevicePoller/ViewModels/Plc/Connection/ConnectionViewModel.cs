using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using Avalonia.Threading;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using DevicePoller.Core.Logging;
using DevicePoller.Models;
using DevicePoller.Services;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>单个连接会话：参数编辑、连接控制、读取/写入面板、点位轮询监视（调度在 UI 层实现）</summary>
public sealed partial class ConnectionViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly IProtocolClientFactory _factory;
    private IProtocolClient? _client;
    private CancellationTokenSource? _pollingCancellation;
    private Task? _pollingLoop;

    // 尚在后台收尾的轮询与连接；重新连接前需等它结束，否则串口可能仍被占用
    private Task _pendingShutdown = Task.CompletedTask;

    // 点位表增删/排序与后台轮询快照的互斥锁
    private readonly object _pollPointsGate = new();

    private const int DefaultPollingIntervalMs = 500;

    // 周期输入框允许暂时为空或非法，保存时沿用最近一次有效值，避免连点位一起丢失
    private int _lastValidIntervalMs = DefaultPollingIntervalMs;

    /// <summary>轮询点位或周期发生需要持久化的变化时触发</summary>
    public event EventHandler? ConfigChanged;

    public ConnectionViewModel(IProtocolClientFactory factory, string connectionName, ModbusConnectionSettings settings, string group)
    {
        _factory = factory;
        Name = connectionName;
        Group = group;
        Transport = settings.Transport;
        Host = settings.Host;
        Port = settings.Port.ToString();
        PortName = settings.PortName;
        BaudRate = settings.BaudRate.ToString();
        Parity = settings.Parity;
        StopBits = settings.StopBits;
        TimeoutMilliseconds = settings.TimeoutMilliseconds.ToString();
        RegisterWordOrder = settings.RegisterWordOrder;
    }

    #endregion

    #region 连接参数（可观察属性）

    /// <summary>列表选中态（控制高亮）</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>所属分组名（空表示未分组）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupDisplay))]
    public partial string Group { get; set; } = string.Empty;
    /// <summary>分组显示名（空白分组显示为未分组）</summary>
    public string GroupDisplay
        => string.IsNullOrWhiteSpace(Group) ? Localizer.Current.Get(StringsKeys.Group_Ungrouped) : Group.Trim();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesNetwork))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    [NotifyPropertyChangedFor(nameof(TransportDisplay))]
    public partial ModbusTransport Transport { get; set; }

    /// <summary>传输类型显示名</summary>
    public string TransportDisplay => ModbusTransportDisplay.From(Transport);

    /// <summary>地址 / 端口参数区显隐（Tcp 与 Rtu over Tcp）</summary>
    public bool UsesNetwork => Transport != ModbusTransport.Rtu;

    /// <summary>RTU 参数区显隐</summary>
    public bool IsRtu => Transport == ModbusTransport.Rtu;

    [ObservableProperty]
    public partial string Host { get; set; }

    [ObservableProperty]
    public partial string Port { get; set; }

    [ObservableProperty]
    public partial string PortName { get; set; }

    [ObservableProperty]
    public partial string BaudRate { get; set; }

    [ObservableProperty]
    public partial SerialParity Parity { get; set; }

    [ObservableProperty]
    public partial SerialStopBits StopBits { get; set; }

    [ObservableProperty]
    public partial string TimeoutMilliseconds { get; set; }

    /// <summary>多寄存器数据排列方式</summary>
    [ObservableProperty]
    public partial RegisterWordOrder RegisterWordOrder { get; set; }

    /// <summary>轮询时是否合并相邻点位</summary>
    [ObservableProperty]
    public partial bool MergeReads { get; set; } = true;

    /// <summary>合并时允许跨过的地址数</summary>
    [ObservableProperty]
    public partial int MergeGap { get; set; }

    internal PollReadOptions PollOptions => new(MergeReads, MergeGap);

    /// <summary>只读模式：禁止对该连接写入</summary>
    [ObservableProperty]
    public partial bool IsReadOnly { get; set; }

    partial void OnIsReadOnlyChanged(bool value)
        => WriteCommand.NotifyCanExecuteChanged();

    #endregion

    #region 连接状态（可观察属性）

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBrush))]
    public partial bool IsConnected { get; set; }

    /// <summary>状态颜色（绿=已连接，灰=未连接）</summary>
    public IBrush StatusBrush
        => IsConnected ? Brushes.Green : Brushes.Gray;

    [ObservableProperty]
    public partial string StatusText { get; set; } = LangStrings.Get("Status_NotConnected");

    #endregion

    #region 读取面板

    /// <summary>读取结果行</summary>
    public ObservableCollection<RegisterRow> ReadResults { get; } = [];

    /// <summary>ComboBox 选项：读取功能码</summary>
    public static ModbusFunctionCode[] ReadOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    /// <summary>ComboBox 选项：寄存器解码数据类型</summary>
    public static RegisterDataType[] ReadDataTypeOptions { get; } =
    [
        RegisterDataType.Bool,
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Float32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float64,
    ];

    [ObservableProperty]
    public partial ModbusFunctionCode ReadFunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;
    partial void OnReadFunctionCodeChanged(ModbusFunctionCode value)
    {
        // 位区固定 Bool；寄存器区从 Bool 切回时恢复 Int16
        if (value is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs)
        {
            ReadDataType = RegisterDataType.Bool;
        }
        else if (ReadDataType == RegisterDataType.Bool)
        {
            ReadDataType = RegisterDataType.Int16;
        }
    }


    [ObservableProperty]
    public partial RegisterDataType ReadDataType { get; set; } = RegisterDataType.Int16;

    [ObservableProperty]
    public partial string ReadSlaveId { get; set; } = "1";

    [ObservableProperty]
    public partial string ReadStartAddress { get; set; } = "0";

    [ObservableProperty]
    public partial string ReadCount { get; set; } = "10";

    [ObservableProperty]
    public partial string ReadStatusText { get; set; } = LangStrings.Get("Status_Ready");

    /// <summary>读取命令：四区读取，寄存器区按选中数据类型走类型化读取</summary>
    [RelayCommand]
    private async Task ReadAsync()
    {
        if (!RegisterPanelParse.TryParseCommon(ReadSlaveId, ReadStartAddress, ReadCount, out var slaveIdValue, out var start, out var count))
        {
            SetReadStatus("Status_ParseInvalid");
            return;
        }

        // 位区仅支持 Bool，寄存器区不支持 Bool
        var readIsBitArea = ReadFunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (readIsBitArea != (ReadDataType == RegisterDataType.Bool))
        {
            SetReadStatus("Mon_TypeMismatch");
            return;
        }

        SetReadStatus("Status_ReadRunning");
        try
        {
            var client = _client ?? throw new InvalidOperationException(LangStrings.Get("Error_NotConnected"));
            var rows = ReadFunctionCode switch
            {
                ModbusFunctionCode.ReadCoils => RegisterPanelParse.ToRows(start, await client.ReadCoilsAsync(slaveIdValue, start, count)),
                ModbusFunctionCode.ReadDiscreteInputs => RegisterPanelParse.ToRows(start, await client.ReadDiscreteInputsAsync(slaveIdValue, start, count)),
                // 寄存器区按选中数据类型走类型化读取，count 表示类型的个数
                _ => await ReadRegisterRowsAsync(client, slaveIdValue, start, count, ReadDataType, ReadFunctionCode),
            };

            ReadResults.Clear();
            foreach (var row in rows)
            {
                ReadResults.Add(row);
            }

            SetReadStatus("Status_ReadSuccess", rows.Length);
            Serilog.Log.ForContext<ConnectionViewModel>().Information("手动读取 连接={Connection} 功能码={FunctionCode} 从站={SlaveId} 地址={Start} 数量={Count} 行数={Rows}",
                Name, ReadFunctionCode, slaveIdValue, start, count, rows.Length);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Warning(ex, "手动读取失败 连接={Connection} 功能码={FunctionCode} 从站={SlaveId} 地址={Start} 数量={Count}",
                Name, ReadFunctionCode, slaveIdValue, start, count);
            SetReadStatus("Status_ReadFailed", ex.Message);
        }
    }

    // 按数据类型调用类型化读取并格式化为行；输入寄存器区自动路由到只读区
    private static async Task<RegisterRow[]> ReadRegisterRowsAsync(IProtocolClient client, byte slaveId, ushort start, ushort count, RegisterDataType dataType, ModbusFunctionCode functionCode)
    {
        var area = functionCode == ModbusFunctionCode.ReadInputRegisters ? RegisterArea.Input : RegisterArea.Holding;
        return dataType switch
        {
            RegisterDataType.Int16 => RegisterRowFormat.FromInt16s(start, await client.ReadInt16sAsync(slaveId, start, count, area)),
            RegisterDataType.UInt16 => RegisterRowFormat.FromUInt16s(start, await client.ReadUInt16sAsync(slaveId, start, count, area)),
            RegisterDataType.Int32 => RegisterRowFormat.FromInt32s(start, await client.ReadInt32sAsync(slaveId, start, count, area)),
            RegisterDataType.UInt32 => RegisterRowFormat.FromUInt32s(start, await client.ReadUInt32sAsync(slaveId, start, count, area)),
            RegisterDataType.Int64 => RegisterRowFormat.FromInt64s(start, await client.ReadInt64sAsync(slaveId, start, count, area)),
            RegisterDataType.UInt64 => RegisterRowFormat.FromUInt64s(start, await client.ReadUInt64sAsync(slaveId, start, count, area)),
            RegisterDataType.Float32 => RegisterRowFormat.FromFloat32s(start, await client.ReadFloatsAsync(slaveId, start, count, area)),
            _ => RegisterRowFormat.FromFloat64s(start, await client.ReadDoublesAsync(slaveId, start, count, area)),
        };
    }

    #endregion

    #region 写入面板

    /// <summary>ComboBox 选项：写入功能码</summary>
    public static ModbusFunctionCode[] WriteOptions { get; } =
    [
        ModbusFunctionCode.WriteCoils,
        ModbusFunctionCode.WriteHoldingRegisters,
    ];

    /// <summary>ComboBox 选项：写入数据类型（与读取面板保持同一套选项）</summary>
    public static RegisterDataType[] WriteDataTypeOptions { get; } = ReadDataTypeOptions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WriteTargetAddress))]
    [NotifyPropertyChangedFor(nameof(WriteValuesPlaceholder))]
    public partial ModbusFunctionCode WriteFunctionCode { get; set; } = ModbusFunctionCode.WriteHoldingRegisters;
    partial void OnWriteFunctionCodeChanged(ModbusFunctionCode value)
    {
        // 位区固定 Bool；寄存器区从 Bool 切回时恢复 Int16
        if (value == ModbusFunctionCode.WriteCoils)
        {
            WriteDataType = RegisterDataType.Bool;
        }
        else if (WriteDataType == RegisterDataType.Bool)
        {
            WriteDataType = RegisterDataType.Int16;
        }
    }

    [ObservableProperty]
    public partial RegisterDataType WriteDataType { get; set; } = RegisterDataType.Int16;

    [ObservableProperty]
    public partial string WriteSlaveId { get; set; } = "1";

    [ObservableProperty]
    public partial string WriteStartAddress { get; set; } = "0";

    /// <summary>写值（逗号分隔；单值即单写）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WriteCountText))]
    public partial string WriteValues { get; set; } = "1";

    partial void OnWriteValuesChanged(string value)
        => OnPropertyChanged(nameof(WriteCountText));

    /// <summary>待写入数量（按逗号分隔值统计）</summary>
    public string WriteCountText
    {
        get
        {
            var count = WriteValues
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Length;
            return Localizer.Current.Get(StringsKeys.RW_WriteCount, MessageArguments.FromValues(count));
        }
    }

    /// <summary>写入目标地址；线圈用 0xxxx，保持寄存器用 4xxxx 展示</summary>
    public string WriteTargetAddress
    {
        get
        {
            if (!int.TryParse(WriteStartAddress, out var address))
            {
                return WriteStartAddress;
            }

            return WriteFunctionCode == ModbusFunctionCode.WriteCoils
                ? (address + 1).ToString()
                : (address + 40001).ToString();
        }
    }

    public string WriteValuesPlaceholder
        => WriteFunctionCode == ModbusFunctionCode.WriteCoils ? "1,0,1" : "1, 2, 3";


    [ObservableProperty]
    public partial string WriteStatusText { get; set; } = LangStrings.Get("Status_Ready");

    /// <summary>写入命令：线圈按原始 16 位值解析；寄存器按选中数据类型走类型化写入（单值/多值自动分发）</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WriteAsync()
    {
        // 命令可被直接调用，可用性判定之外再拦一次
        if (IsReadOnly)
        {
            SetWriteStatus("Status_ReadOnly");
            return;
        }

        if (!RegisterPanelParse.TryParseCommon(WriteSlaveId, WriteStartAddress, "1", out var slaveIdValue, out var start, out _))
        {
            SetWriteStatus("Status_ParseInvalid");
            return;
        }

        // 线圈固定 Bool；寄存器区不支持 Bool
        var writeIsCoil = WriteFunctionCode == ModbusFunctionCode.WriteCoils;
        if (writeIsCoil != (WriteDataType == RegisterDataType.Bool))
        {
            SetWriteStatus("Mon_TypeMismatch");
            return;
        }

        // 参数在连接建立前完成校验，避免无效输入被连接异常覆盖
        bool[] bits = [];
        Array values = Array.Empty<ushort>();
        int valueCount;
        int operationCount;
        if (writeIsCoil)
        {
            if (!TryParseCoilValues(WriteValues, out bits))
            {
                SetWriteStatus("Status_WriteCoilValuesInvalid");
                return;
            }

            valueCount = bits.Length;
            operationCount = valueCount;
            if (operationCount is < 1 or > 1968)
            {
                SetWriteStatus("Status_WriteCountInvalid");
                return;
            }

            if ((long)start + operationCount - 1 > ushort.MaxValue)
            {
                SetWriteStatus("Status_WriteAddressOutOfRange");
                return;
            }
        }
        else
        {
            if (!RegisterPanelParse.TryParseValues(WriteValues, WriteDataType, out values))
            {
                SetWriteStatus("Status_WriteValuesInvalid");
                return;
            }

            valueCount = values.Length;
            operationCount = valueCount * RegisterDataTypeInfo.RegisterCount(WriteDataType);
            if (operationCount is < 1 or > 123)
            {
                SetWriteStatus("Status_WriteCountInvalid");
                return;
            }

            if ((long)start + operationCount - 1 > ushort.MaxValue)
            {
                SetWriteStatus("Status_WriteAddressOutOfRange");
                return;
            }
        }

        SetWriteStatus("Status_WriteRunning");
        try
        {
            var client = _client ?? throw new InvalidOperationException(LangStrings.Get("Error_NotConnected"));
            if (writeIsCoil)
            {
                if (bits.Length == 1)
                {
                    await client.WriteSingleCoilAsync(slaveIdValue, start, bits[0]);
                }
                else
                {
                    await client.WriteMultipleCoilsAsync(slaveIdValue, start, bits);
                }
            }
            else
            {
                await client.WriteRegistersAsync(slaveIdValue, start, values, WriteDataType);
            }

            SetWriteStatus("Status_WriteSuccess", valueCount);
            Serilog.Log.ForContext<ConnectionViewModel>().Information("手动写入 连接={Connection} 功能码={FunctionCode} 从站={SlaveId} 地址={Start} 数量={Count}",
                Name, WriteFunctionCode, slaveIdValue, start, valueCount);
        }
        catch (WriteOutcomeUnknownException ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Warning(ex, "手动写入结果未知 连接={Connection} 功能码={FunctionCode} 从站={SlaveId} 地址={Start}",
                Name, WriteFunctionCode, slaveIdValue, start);
            SetWriteStatus("Status_WriteUnknown", ex.InnerException!.Message);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Warning(ex, "手动写入失败 连接={Connection} 功能码={FunctionCode} 从站={SlaveId} 地址={Start}",
                Name, WriteFunctionCode, slaveIdValue, start);
            SetWriteStatus("Status_WriteFailed", ex.Message);
        }
    }


    private bool CanWrite() => !IsReadOnly;

    private static bool TryParseCoilValues(string text, out bool[] bits)
    {
        bits = [];
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        bits = new bool[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i] == "0")
            {
                bits[i] = false;
            }
            else if (parts[i] == "1")
            {
                bits[i] = true;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region 连接命令

    [RelayCommand]
    public async Task ConnectAsync()
    {
        if (IsConnected || !TryBuildSettings(out var settings))
        {
            SetStatus("Status_InvalidParams");
            return;
        }

        SetStatus("Status_Connecting");
        try
        {
            await ReleaseClientAsync();
            _client = _factory.Create(settings, Name);
            await _client.ConnectAsync();
            IsConnected = true;
            SetStatus("Status_Connected", settings.Transport);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Error(ex, "连接失败 连接={Connection} 传输={Transport}", Name, settings.Transport);
            if (ex is UnauthorizedAccessException)
            {
                SetStatus("Status_PortBusy", settings.PortName);
            }
            else
            {
                SetStatus("Status_ConnectFailed", ex.Message);
            }
        }
    }

    [RelayCommand]
    public async Task DisconnectAsync()
    {
        if (!IsConnected)
        {
            return;
        }

        CancelScan();
        _ = StopPollingAsync();
        SetPollStatus("Poll_NotStarted");
        try
        {
            await ReleaseClientAsync();
            IsConnected = false;
            SetStatus("Status_NotConnected");
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Error(ex, "断开失败 连接={Connection}", Name);
            SetStatus("Status_ConnectFailed", ex.Message);
        }
    }

    #endregion
    #region 点位轮询（可观察属性与选项）

    /// <summary>轮询点位列表（表格展示，动态增删）</summary>
    public ObservableCollection<PollPointRow> PollPoints { get; } = [];

    /// <summary>表格选中的点位（移除目标）</summary>
    [ObservableProperty]
    public partial PollPointRow? SelectedPollPoint { get; set; }

    /// <summary>轮询周期（毫秒）</summary>
    [ObservableProperty]
    public partial string PollingIntervalMs { get; set; } = "500";

    /// <summary>周期行内错误文案（通过为 null）</summary>
    public string? PollingIntervalError
        => TryParseInterval(PollingIntervalMs, out _) ? null : LangStrings.Get("Val_IntervalRange");

    partial void OnPollingIntervalMsChanged(string value)
    {
        OnPropertyChanged(nameof(PollingIntervalError));
        if (TryParseInterval(value, out var interval) && interval != _lastValidIntervalMs)
        {
            _lastValidIntervalMs = interval;
            RaiseConfigChanged();
        }
    }

    /// <summary>新点位：读取功能码</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointDataTypeOptions))]
    public partial ModbusFunctionCode NewPointFunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>新点位：从站号</summary>
    [ObservableProperty]
    public partial string NewPointSlaveId { get; set; } = "1";

    /// <summary>新点位：地址</summary>
    [ObservableProperty]
    public partial string NewPointAddress { get; set; } = "0";

    /// <summary>新点位：批量添加数量（地址按类型寄存器数步进）</summary>
    [ObservableProperty]
    public partial string NewPointCount { get; set; } = "1";
    /// <summary>新点位：解码数据类型</summary>
    [ObservableProperty]
    public partial RegisterDataType NewPointDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>新点位数据类型选项：与点位监控一致；兼容性在添加时校验</summary>
    public RegisterDataType[] NewPointDataTypeOptions
        => PointDataTypeOptions;

    /// <summary>数据类型下拉选中索引（索引驱动选中，规避动态换源时按值匹配失效）</summary>
    public int NewPointDataTypeIndex
    {
        get => Array.IndexOf(NewPointDataTypeOptions, NewPointDataType);
        set
        {
            // 用户在下拉中选择：写回数据类型（-1 为过渡态忽略）
            if (value >= 0 && value < NewPointDataTypeOptions.Length)
            {
                NewPointDataType = NewPointDataTypeOptions[value];
            }
        }
    }
    partial void OnNewPointFunctionCodeChanged(ModbusFunctionCode value)
    {
        // 切换功能码时同步数据类型：位区固定 Bool，寄存器区从 Bool 切回时恢复 Int16
        if (value is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs)
        {
            NewPointDataType = RegisterDataType.Bool;
        }
        else if (NewPointDataType == RegisterDataType.Bool)
        {
            NewPointDataType = RegisterDataType.Int16;
        }

        // 选项列表已切换，始终通知索引刷新（覆盖值未变化的场景）
        OnPropertyChanged(nameof(NewPointDataTypeIndex));
    }

    /// <summary>ComboBox 选项：可轮询的读功能码（决定轮询区）</summary>
    public static ModbusFunctionCode[] PollingOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    /// <summary>ComboBox 选项：点位解码数据类型</summary>
    public static RegisterDataType[] PointDataTypeOptions { get; } =
    [
        RegisterDataType.Bool,
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Float32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float64,
    ];

    [ObservableProperty]
    public partial bool IsPolling { get; set; }

    [ObservableProperty]
    public partial string PollStatusText { get; set; } = LangStrings.Get("Poll_NotStarted");

    #endregion

    #region 点位轮询命令

    /// <summary>
    /// 批量添加轮询点位：从起始地址按数据类型寄存器数步进生成连续点位；
    /// 判重规则：四个区地址空间相互独立；仅同功能码同地址同数据类型视为重复
    /// 添加后表格按功能码、地址排序
    /// </summary>
    [RelayCommand]
    private void AddPollPoint()
    {
        if (!byte.TryParse(NewPointSlaveId, out var slaveId) || !ushort.TryParse(NewPointAddress, out var startAddress) || !ushort.TryParse(NewPointCount, out var count) || count == 0)
        {
            SetPollStatus("Status_ParseInvalid");
            return;
        }

        // 与点位监控一致：位区仅支持 Bool，寄存器区不支持 Bool
        var isBitArea = NewPointFunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (isBitArea != (NewPointDataType == RegisterDataType.Bool))
        {
            SetPollStatus("Mon_TypeMismatch");
            return;
        }

        var step = RegisterDataTypeInfo.RegisterCount(NewPointDataType);
        var newRows = new List<PollPointRow>();
        var added = 0;
        var skipped = 0;
        for (var i = 0; i < count; i++)
        {
            var offset = (uint)(i * step);
            if (startAddress + offset > ushort.MaxValue)
            {
                // 剩余点位地址越界，不再生成
                break;
            }

            var address = (ushort)(startAddress + offset);
            // 同地址不同功能码禁止；同地址同功能码同数据类型禁止；同地址同功能码不同数据类型允许并存
            var duplicate = PollPoints.Concat(newRows).Any(p =>
                p.SlaveId == slaveId && p.Address == address && p.FunctionCode == NewPointFunctionCode && p.DataType == NewPointDataType);
            if (duplicate)
            {
                skipped++;
                continue;
            }

            newRows.Add(new PollPointRow(slaveId, NewPointFunctionCode, address, NewPointDataType));
            added++;
        }

        if (newRows.Count > 0)
        {
            lock (_pollPointsGate)
            {
                foreach (var row in newRows)
                {
                    PollPoints.Add(row);
                }

                SortPollPointsCore();
            }

            SelectedPollPoint = newRows[0];
            RaiseConfigChanged();
        }

        SetPollStatus("Poll_PointsAdded", added, skipped);
    }

    // 按功能码、地址排序点位表（重排保留行对象引用，选中态不丢失）
    private void SortPollPointsCore()
    {
        var sorted = PollPoints.OrderBy(p => p.FunctionCode).ThenBy(p => p.Address).ThenBy(p => p.SlaveId).ToList();
        PollPoints.Clear();
        foreach (var row in sorted)
        {
            PollPoints.Add(row);
        }
    }

    /// <summary>移除选中的轮询点位，并自动选中其位置的下一条（移除末尾时选中最后一条）</summary>
    [RelayCommand]
    private void RemovePollPoint()
    {
        if (SelectedPollPoint is null)
        {
            return;
        }

        var index = PollPoints.IndexOf(SelectedPollPoint);
        PollPoints.Remove(SelectedPollPoint);
        SelectedPollPoint = PollPoints.Count > 0 ? PollPoints[Math.Min(index, PollPoints.Count - 1)] : null;
        RaiseConfigChanged();
    }

    /// <summary>移除全部轮询点位；正在轮询时同步停止</summary>
    [RelayCommand]
    private void RemoveAllPollPoints()
    {
        if (PollPoints.Count == 0)
        {
            return;
        }

        _ = StopPollingAsync();
        lock (_pollPointsGate)
        {
            PollPoints.Clear();
        }

        SelectedPollPoint = null;
        SetPollStatus("Poll_Stopped");
        RaiseConfigChanged();
    }

    /// <summary>启动轮询：校验连接与点位，启动 UI 层轮询循环</summary>
    [RelayCommand]
    private void StartPolling()
    {
        if (IsPolling)
        {
            return;
        }

        if (_client is null || !_client.IsConnected)
        {
            SetPollStatus("Poll_NeedConnection");
            return;
        }

        if (PollPoints.Count == 0)
        {
            SetPollStatus("Poll_NoPoints");
            return;
        }

        if (!int.TryParse(PollingIntervalMs, out var interval))
        {
            SetPollStatus("Poll_InvalidParams");
            return;
        }

        var client = _client;
        _pollingCancellation = new CancellationTokenSource();
        var token = _pollingCancellation.Token;
        var executor = new PollExecutor(RegisterWordOrder, PollOptions);
        _pollingLoop = Task.Run(() => RunPollingLoopAsync(client, executor, interval, token));
        IsPolling = true;
        SetPollStatus("Poll_Started");
    }

    /// <summary>停止轮询（等待当前轮进行完或超时）</summary>
    [RelayCommand]
    private void StopPolling()
    {
        _ = StopPollingAsync();
        SetPollStatus("Poll_Stopped");
    }

    // 取消轮询并在后台等待循环结束，界面线程立即返回
    private Task StopPollingAsync()
    {
        var cancellation = _pollingCancellation;
        var loop = _pollingLoop;
        _pollingCancellation = null;
        _pollingLoop = null;
        IsPolling = false;
        if (cancellation is null)
        {
            return _pendingShutdown;
        }

        cancellation.Cancel();
        return _pendingShutdown = ChainShutdownAsync(_pendingShutdown, PollingShutdown.ReleaseAsync(loop, cancellation, null));
    }

    private async Task LogShutdownFailureAsync(Task shutdown)
    {
        try
        {
            await shutdown;
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Warning(ex, "释放连接失败 连接={Connection}", Name);
        }
    }

    #endregion

    #region 轮询循环（UI 层调度）

    // 每周期按合并规划读取，结果调度回 UI 线程更新
    private Task RunPollingLoopAsync(IProtocolClient client, PollExecutor executor, int intervalMs, CancellationToken cancellationToken)
        => PollingLoop.RunAsync(
            Math.Max(50, intervalMs),
            token => executor.ReadAsync(client, SnapshotPollPoints(), SpecOf, token),
            (results, elapsed) =>
            {
                var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
                foreach (var result in results)
                {
                    if (result.Error is { } error)
                    {
                        result.Point.MarkError(error.Message);
                    }
                    else
                    {
                        result.Point.Update(RegisterRowFormat.From(SpecOf(result.Point), result.Value!), timestamp);
                    }
                }

                SetPollStatus("Poll_LastRun", timestamp, elapsed);
            },
            action => Dispatcher.UIThread.Post(action),
            cancellationToken,
            new PollingCycleReporter(Name).Report);

    // 后台线程遍历前取快照，与 UI 线程的点位增删/排序互斥
    private PollPointRow[] SnapshotPollPoints()
    {
        lock (_pollPointsGate)
        {
            return PollPoints.ToArray();
        }
    }

    private static PollPointSpec SpecOf(PollPointRow point)
        => new(point.SlaveId, point.FunctionCode, point.Address, point.DataType);

    #endregion

    #region 扫描

    /// <summary>一次最多由扫描结果生成的点位数</summary>
    public const int MaxScanPoints = 2000;

    private const int MinScanTimeoutMs = 20;

    private CancellationTokenSource? _scanCancellation;
    private (string Key, object[] Args) _scanStatusSource = ("Status_Ready", []);

    /// <summary>把扫描出的点位加入监控页（由客户端页注入）</summary>
    public Func<IReadOnlyList<MonitorPointConfig>, (int Added, int Skipped)>? AddMonitorPoints { get; set; }

    /// <summary>扫描结果</summary>
    public ObservableCollection<ScanResultRow> ScanResults { get; } = [];

    [ObservableProperty]
    public partial ModbusFunctionCode ScanFunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>扫描单次请求超时（毫秒），独立于连接超时</summary>
    [ObservableProperty]
    public partial string ScanTimeoutMs { get; set; } = "200";

    [ObservableProperty]
    public partial string ScanFirstSlaveId { get; set; } = "1";

    [ObservableProperty]
    public partial string ScanLastSlaveId { get; set; } = "247";

    [ObservableProperty]
    public partial string ScanSlaveId { get; set; } = "1";

    [ObservableProperty]
    public partial string ScanStartAddress { get; set; } = "0";

    [ObservableProperty]
    public partial string ScanEndAddress { get; set; } = "999";

    /// <summary>扫描进度 0～100</summary>
    [ObservableProperty]
    public partial double ScanProgress { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanSlavesCommand))]
    [NotifyCanExecuteChangedFor(nameof(ScanAddressesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelScanCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddScanToPollingCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddScanToMonitorCommand))]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string ScanStatusText { get; set; } = LangStrings.Get("Status_Ready");

    private bool CanStartScan() => !IsScanning;

    private bool CanCancelScan() => IsScanning;

    private bool CanUseScanResults() => !IsScanning && ScanResults.Count > 0;

    [RelayCommand(CanExecute = nameof(CanStartScan))]
    private async Task ScanSlavesAsync()
    {
        if (!byte.TryParse(ScanFirstSlaveId, out var first) || !byte.TryParse(ScanLastSlaveId, out var last) || first > last)
        {
            SetScanStatus("Status_ParseInvalid");
            return;
        }

        var functionCode = ScanFunctionCode;
        await RunScanAsync(async (scanner, token) =>
        {
            var total = last - first + 1;
            var done = 0;
            SetScanStatus("Scan_Running");
            await foreach (var step in scanner.ScanSlavesAsync(first, last, functionCode, token))
            {
                if (step.IsOnline)
                {
                    ScanResults.Add(new ScanResultRow(step.SlaveId, functionCode, null, null, step.ExceptionCode));
                }

                ScanProgress = ++done * 100d / total;
            }

            SetScanStatus("Scan_SlavesDone", ScanResults.Count);
        });
    }

    [RelayCommand(CanExecute = nameof(CanStartScan))]
    private async Task ScanAddressesAsync()
    {
        if (!byte.TryParse(ScanSlaveId, out var slaveId)
            || !ushort.TryParse(ScanStartAddress, out var start)
            || !ushort.TryParse(ScanEndAddress, out var end)
            || start > end)
        {
            SetScanStatus("Status_ParseInvalid");
            return;
        }

        var functionCode = ScanFunctionCode;
        await RunScanAsync(async (scanner, token) =>
        {
            var total = end - start + 1;
            var done = 0;
            var readable = 0;
            SetScanStatus("Scan_Running");
            await foreach (var step in scanner.ScanAddressesAsync(slaveId, functionCode, start, end, token))
            {
                if (step.IsReadable)
                {
                    AppendReadableRange(slaveId, functionCode, step);
                    readable += step.Count;
                }

                done += step.Count;
                ScanProgress = done * 100d / total;
            }

            SetScanStatus("Scan_AddressesDone", readable);
        });
    }

    [RelayCommand(CanExecute = nameof(CanCancelScan))]
    private void CancelScan() => _scanCancellation?.Cancel();

    /// <summary>把扫描结果加入本连接的轮询点位</summary>
    [RelayCommand(CanExecute = nameof(CanUseScanResults))]
    private void AddScanToPolling()
    {
        if (BuildScanPoints() is not { } points)
        {
            return;
        }

        var added = 0;
        lock (_pollPointsGate)
        {
            var keys = PollPoints.Select(p => (p.SlaveId, p.FunctionCode, p.Address, p.DataType)).ToHashSet();
            foreach (var point in points)
            {
                if (keys.Add((point.SlaveId, point.FunctionCode, point.Address, point.DataType)))
                {
                    PollPoints.Add(new PollPointRow(point.SlaveId, point.FunctionCode, point.Address, point.DataType));
                    added++;
                }
            }

            SortPollPointsCore();
        }

        if (added > 0)
        {
            RaiseConfigChanged();
        }

        SetScanStatus("Scan_AddedPolling", added, points.Count - added);
    }

    /// <summary>把扫描结果加入监控页本连接的分组</summary>
    [RelayCommand(CanExecute = nameof(CanUseScanResults))]
    private void AddScanToMonitor()
    {
        if (AddMonitorPoints is null || BuildScanPoints() is not { } points)
        {
            return;
        }

        var (added, skipped) = AddMonitorPoints(points);
        SetScanStatus("Scan_AddedMonitor", added, skipped);
    }

    // 地址区间逐地址生成；从站扫描只为正常应答的从站生成探测地址 0 的点位（异常应答说明该地址不可读）
    private List<MonitorPointConfig>? BuildScanPoints()
    {
        var total = ScanResults.Sum(row => row.Count ?? (row.ExceptionCode is null ? 1 : 0));
        if (total > MaxScanPoints)
        {
            SetScanStatus("Scan_TooManyPoints", total, MaxScanPoints);
            return null;
        }

        var points = new List<MonitorPointConfig>(total);
        foreach (var row in ScanResults.Where(r => r.Start is not null || r.ExceptionCode is null))
        {
            var dataType = row.FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
                ? RegisterDataType.Bool
                : RegisterDataType.Int16;
            for (int address = row.Start ?? 0; address <= (row.End ?? 0); address++)
            {
                points.Add(new MonitorPointConfig
                {
                    SlaveId = row.SlaveId,
                    FunctionCode = row.FunctionCode,
                    Address = (ushort)address,
                    DataType = dataType,
                });
            }
        }

        return points;
    }

    private void AppendReadableRange(byte slaveId, ModbusFunctionCode functionCode, AddressScanStep step)
    {
        var end = (ushort)(step.Start + step.Count - 1);
        if (ScanResults.Count > 0 && ScanResults[^1] is { End: { } previousEnd } previous && previousEnd + 1 == step.Start)
        {
            ScanResults[^1] = previous with { End = end };
        }
        else
        {
            ScanResults.Add(new ScanResultRow(slaveId, functionCode, step.Start, end, null));
        }
    }

    // 扫描使用独立的探测客户端，与连接是否已建立无关；串口类端点经共享通道与轮询排队
    private async Task RunScanAsync(Func<ModbusScanner, CancellationToken, Task> scan)
    {
        if (!TryBuildSettings(out var settings) || !int.TryParse(ScanTimeoutMs, out var timeout) || timeout < MinScanTimeoutMs)
        {
            SetScanStatus("Status_InvalidParams");
            return;
        }

        settings = settings with { TimeoutMilliseconds = timeout };
        using var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        IsScanning = true;
        ScanResults.Clear();
        ScanProgress = 0;
        IProtocolClient? client = null;
        try
        {
            client = _factory.CreateProbe(settings, Name);
            await scan(new ModbusScanner(client), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            SetScanStatus("Scan_Cancelled");
        }
        catch (ScanAbortedException ex)
        {
            SetScanStatus(ex.ReasonKey);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Warning(ex, "扫描失败 连接={Connection}", Name);
            SetScanStatus("Scan_Failed", ex.Message);
        }
        finally
        {
            if (client is not null)
            {
                await Task.Run(client.Dispose);
            }

            _scanCancellation = null;
            IsScanning = false;
        }
    }

    private void SetScanStatus(string key, params object[] args)
    {
        _scanStatusSource = (key, args);
        ScanStatusText = LangStrings.Format(key, args);
    }

    private void RefreshScanLocalization()
    {
        ScanStatusText = LangStrings.Format(_scanStatusSource.Key, _scanStatusSource.Args);
        for (var i = 0; i < ScanResults.Count; i++)
        {
            ScanResults[i] = ScanResults[i] with { };
        }
    }

    #endregion

    #region 通讯记录

    /// <summary>通讯记录保留条数</summary>
    public const int MaxTraceRows = 1000;

    private readonly ConcurrentQueue<CommunicationRecord> _pendingTrace = new();
    private readonly List<TraceRow> _traceHistory = [];
    private IDisposable? _traceSubscription;
    private DispatcherTimer? _traceTimer;

    /// <summary>通讯记录来源（由客户端页注入）</summary>
    public CommunicationTraceHub? TraceHub { get; init; }

    /// <summary>导出通讯记录时使用的文件选择（由客户端页注入）</summary>
    public IDialogService? DialogService { get; init; }

    /// <summary>表格展示的记录，新记录在前</summary>
    public ObservableCollection<TraceRow> TraceRows { get; } = [];

    /// <summary>是否正在记录；切换页签不影响记录</summary>
    [ObservableProperty]
    public partial bool IsTracing { get; set; }

    [ObservableProperty]
    public partial bool TraceFailuresOnly { get; set; }

    partial void OnIsTracingChanged(bool value)
    {
        SubscribeTrace();
        if (value)
        {
            // 请求线程只入队，界面按固定间隔批量刷新
            _traceTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => FlushTrace());
            _traceTimer.Start();
        }
        else
        {
            _traceTimer?.Stop();
            FlushTrace();
        }
    }

    partial void OnTraceFailuresOnlyChanged(bool value) => RebuildTraceRows();

    partial void OnNameChanged(string value)
    {
        if (IsTracing)
        {
            SubscribeTrace();
        }
    }

    private void SubscribeTrace()
    {
        _traceSubscription?.Dispose();
        _traceSubscription = IsTracing ? TraceHub?.Subscribe(Name, _pendingTrace.Enqueue) : null;
    }

    /// <summary>把排队的记录并入列表（定时器调用）</summary>
    public void FlushTrace()
    {
        while (_pendingTrace.TryDequeue(out var record))
        {
            var row = new TraceRow(record);
            _traceHistory.Add(row);
            if (!TraceFailuresOnly || row.IsFailed)
            {
                TraceRows.Insert(0, row);
            }
        }

        if (_traceHistory.Count > MaxTraceRows)
        {
            var excess = _traceHistory.Count - MaxTraceRows;
            var dropped = _traceHistory.GetRange(0, excess).ToHashSet();
            _traceHistory.RemoveRange(0, excess);
            while (TraceRows.Count > 0 && dropped.Contains(TraceRows[^1]))
            {
                TraceRows.RemoveAt(TraceRows.Count - 1);
            }
        }
    }

    private void RebuildTraceRows()
    {
        TraceRows.Clear();
        for (var i = _traceHistory.Count - 1; i >= 0; i--)
        {
            if (!TraceFailuresOnly || _traceHistory[i].IsFailed)
            {
                TraceRows.Add(_traceHistory[i]);
            }
        }
    }

    // 语言切换后按原始记录重建行文案
    private void RefreshTraceLocalization()
    {
        for (var i = 0; i < _traceHistory.Count; i++)
        {
            _traceHistory[i] = new TraceRow(_traceHistory[i].Record);
        }

        RebuildTraceRows();
    }

    [RelayCommand]
    private void ClearTrace()
    {
        _pendingTrace.Clear();
        _traceHistory.Clear();
        TraceRows.Clear();
    }

    /// <summary>按时间先后导出当前显示的记录</summary>
    [RelayCommand]
    private async Task ExportTraceAsync()
    {
        if (DialogService is null)
        {
            return;
        }

        try
        {
            await using var stream = await DialogService.OpenSaveFileAsync(
                $"{Name}-{DateTime.Now:yyyyMMdd-HHmmss}.txt", "txt", LangStrings.Get("Socket_TextFileType"), ["*.txt"]);
            if (stream is null)
            {
                return;
            }

            await using var writer = new StreamWriter(stream);
            await writer.WriteLineAsync(string.Join('\t',
                LangStrings.Get("Trace_Time"), LangStrings.Get("Trace_Direction"), LangStrings.Get("RW_SlaveId"),
                LangStrings.Get("Trace_Function"), LangStrings.Get("RW_ColAddress"), LangStrings.Get("RW_Count"),
                LangStrings.Get("Trace_Elapsed"), LangStrings.Get("Trace_Result"), LangStrings.Get("Trace_Frames")));
            foreach (var row in TraceRows.Reverse().ToArray())
            {
                await writer.WriteLineAsync(string.Join('\t',
                    row.TimeText, row.DirectionText, row.SlaveId, row.FunctionText, row.Address, row.Count, row.ElapsedMilliseconds, row.ResultText,
                    row.FramesText.Replace("\n", "  ")));
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConnectionViewModel>().Warning(ex, "导出通讯记录失败 连接={Connection}", Name);
        }
    }

    #endregion

    #region 私有方法

    private static bool TryParseInterval(string text, out int interval)
        => int.TryParse(text, out interval) && interval > 0;

    private void RaiseConfigChanged()
        => ConfigChanged?.Invoke(this, EventArgs.Empty);

    // 摘除客户端引用后在后台断开释放
    private Task ReleaseClientAsync()
    {
        var client = _client;
        _client = null;
        return _pendingShutdown = ChainShutdownAsync(_pendingShutdown, PollingShutdown.ReleaseAsync(null, null, client));
    }

    // 前一次收尾的异常已由其调用方处理，这里只保证先后顺序
    private static async Task ChainShutdownAsync(Task previous, Task next)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await next;
    }

    internal bool TryBuildSettings(out ModbusConnectionSettings settings)
    {
        if (!int.TryParse(Port, out var portValue) || !int.TryParse(BaudRate, out var baudValue)
            || !int.TryParse(TimeoutMilliseconds, out var timeoutValue))
        {
            SetStatus("Status_InvalidParams");
            settings = null!;
            return false;
        }

        settings = new ModbusConnectionSettings
        {
            Transport = Transport,
            Host = Host,
            Port = portValue,
            PortName = PortName,
            BaudRate = baudValue,
            Parity = Parity,
            StopBits = StopBits,
            RegisterWordOrder = RegisterWordOrder,
            TimeoutMilliseconds = timeoutValue,
        };
        return true;
    }

    /// <summary>按当前 UI 参数构建连接设置（供工程导出）</summary>
    public ModbusConnectionSettings BuildSettings()
        => TryBuildSettings(out var settings) ? settings : new ModbusConnectionSettings();

    /// <summary>导出轮询配置（无点位时返回 null）</summary>
    public PollingConfig? ExportPollingConfig()
    {
        if (PollPoints.Count == 0)
        {
            return null;
        }

        return new PollingConfig
        {
            IntervalMs = _lastValidIntervalMs,
            Points = PollPoints
                .Select(p => new PollPointConfig { SlaveId = p.SlaveId, FunctionCode = p.FunctionCode, Address = p.Address, DataType = p.DataType })
                .ToList(),
        };
    }

    /// <summary>应用编辑后的连接参数：断开原连接、刷新全部参数（排列方式与端序随新连接生效）</summary>
    public async Task ApplyConnectionSettingsAsync(string newName, string newGroup, ModbusConnectionSettings settings, bool isReadOnly = false, PollReadOptions? readOptions = null)
    {
        MergeReads = readOptions?.Merge ?? true;
        MergeGap = readOptions?.MaxGap ?? 0;
        // 只读标记先行生效，避免等待断开期间仍可写入
        IsReadOnly = isReadOnly;
        // 扫描用的是旧参数
        CancelScan();
        _ = StopPollingAsync();
        SetPollStatus("Poll_NotStarted");
        try
        {
            await ReleaseClientAsync();
        }
        catch (ObjectDisposedException)
        {
            // 已释放时无需断开
        }

        Name = newName;
        Group = newGroup;
        Transport = settings.Transport;
        Host = settings.Host;
        Port = settings.Port.ToString();
        PortName = settings.PortName;
        BaudRate = settings.BaudRate.ToString();
        Parity = settings.Parity;
        StopBits = settings.StopBits;
        TimeoutMilliseconds = settings.TimeoutMilliseconds.ToString();
        RegisterWordOrder = settings.RegisterWordOrder;
        IsConnected = false;
        SetStatus("Status_NotConnected");
    }

    /// <summary>从工程配置恢复轮询点位与周期（不自动启动）</summary>
    public void ApplyPollingConfig(PollingConfig config)
    {
        PollingIntervalMs = config.IntervalMs.ToString();
        PollPoints.Clear();
        foreach (var pointConfig in config.Points)
        {
            var dataType = pointConfig.FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
                ? RegisterDataType.Bool
                : pointConfig.DataType;
            PollPoints.Add(new PollPointRow(pointConfig.SlaveId, pointConfig.FunctionCode, pointConfig.Address, dataType));
        }
    }

    #endregion

    #region 状态文案（随语言切换重算）

    // 记录资源键与参数，语言切换时按新文化重新格式化；异常消息等参数原样保留
    private (string Key, object[] Args) _statusSource = ("Status_NotConnected", []);
    private (string Key, object[] Args) _readStatusSource = ("Status_Ready", []);
    private (string Key, object[] Args) _writeStatusSource = ("Status_Ready", []);
    private (string Key, object[] Args) _pollStatusSource = ("Poll_NotStarted", []);

    private void SetStatus(string key, params object[] args)
    {
        _statusSource = (key, args);
        StatusText = LangStrings.Format(key, args);
    }

    private void SetReadStatus(string key, params object[] args)
    {
        _readStatusSource = (key, args);
        ReadStatusText = LangStrings.Format(key, args);
    }

    private void SetWriteStatus(string key, params object[] args)
    {
        _writeStatusSource = (key, args);
        WriteStatusText = LangStrings.Format(key, args);
    }

    private void SetPollStatus(string key, params object[] args)
    {
        _pollStatusSource = (key, args);
        PollStatusText = LangStrings.Format(key, args);
    }

    /// <summary>语言切换后按新文化重算连接 / 读写 / 轮询四个状态文案</summary>
    private void RefreshStatusLocalization()
    {
        StatusText = LangStrings.Format(_statusSource.Key, _statusSource.Args);
        ReadStatusText = LangStrings.Format(_readStatusSource.Key, _readStatusSource.Args);
        WriteStatusText = LangStrings.Format(_writeStatusSource.Key, _writeStatusSource.Args);
        PollStatusText = LangStrings.Format(_pollStatusSource.Key, _pollStatusSource.Args);
    }

    #endregion

    #region 生命周期

    protected override void OnCultureChangedCore()
    {
        RefreshStatusLocalization();
        OnPropertyChanged(nameof(GroupDisplay));
        OnPropertyChanged(nameof(WriteCountText));
        OnPropertyChanged(nameof(PollingIntervalError));
        RefreshTraceLocalization();
        RefreshScanLocalization();
        foreach (var point in PollPoints)
        {
            point.RefreshLocalization();
        }
    }

    public override void Dispose()
    {
        IsTracing = false;
        CancelScan();
        _ = StopPollingAsync();
        _ = LogShutdownFailureAsync(ReleaseClientAsync());
        base.Dispose();
    }

    #endregion
}
