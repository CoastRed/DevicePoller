using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace DevicePoller.ViewModels;

/// <summary>轮询点位行：点位定义与实时轮询结果同表展示</summary>
public sealed partial class PollPointRow : ViewModelBase
{
    /// <summary>读取功能码（决定轮询区）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>解码数据类型</summary>
    public RegisterDataType DataType { get; }

    /// <summary>区类型显示名（构造时固定）</summary>
    public string AreaDisplay { get; }

    /// <summary>数据类型显示名（构造时固定）</summary>
    public string TypeDisplay { get; }

    /// <summary>轮询值</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = "-";

    /// <summary>寄存器十六进制（由解码值反推）</summary>
    [ObservableProperty]
    public partial string Hex { get; set; } = string.Empty;

    /// <summary>最近成功更新时间</summary>
    [ObservableProperty]
    public partial string LastUpdate { get; set; } = "-";

    /// <summary>最近一次读取失败原因（成功后清空）</summary>
    [ObservableProperty]
    public partial string? Error { get; set; }

    public PollPointRow(ModbusFunctionCode functionCode, ushort address, RegisterDataType dataType)
    {
        FunctionCode = functionCode;
        Address = address;
        DataType = dataType;
        AreaDisplay = GetAreaDisplay(functionCode);
        TypeDisplay = functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
            ? Strings.Get("DT_Bool")
            : Strings.Get("DT_" + dataType);
    }

    /// <summary>应用成功读取结果（UI 线程调用）</summary>
    public void Update(RegisterRow result, string timestamp)
    {
        Value = result.Value;
        Hex = result.Hex;
        LastUpdate = timestamp;
        Error = null;
    }

    /// <summary>标记读取失败（UI 线程调用）</summary>
    public void MarkError(string message)
        => Error = message;

    /// <summary>功能码 → 区类型显示名</summary>
    public static string GetAreaDisplay(ModbusFunctionCode code) => code switch
    {
        ModbusFunctionCode.ReadCoils => Strings.Get("Poll_TabCoils"),
        ModbusFunctionCode.ReadDiscreteInputs => Strings.Get("Poll_TabDiscrete"),
        ModbusFunctionCode.ReadInputRegisters => Strings.Get("Poll_TabInput"),
        _ => Strings.Get("Poll_TabHolding"),
    };
}

/// <summary>单个连接会话：参数编辑、连接控制、读取/写入面板、点位轮询监视（调度在 UI 层实现）</summary>
public sealed partial class ConnectionViewModel : ViewModelBase, IDisposable
{
    #region 字段与构造

    private readonly IProtocolClientFactory _factory;
    private IProtocolClient? _client;
    private CancellationTokenSource? _pollingCancellation;
    private Task? _pollingLoop;

    // 点位表增删/排序与后台轮询快照的互斥锁
    private readonly object _pollPointsGate = new();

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
        => string.IsNullOrWhiteSpace(Group) ? Strings.Get("Group_Ungrouped") : Group.Trim();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTcp))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    [NotifyPropertyChangedFor(nameof(TransportDisplay))]
    public partial ModbusTransport Transport { get; set; }

    /// <summary>传输类型显示名</summary>
    public string TransportDisplay => ModbusTransportDisplay.From(Transport);

    /// <summary>TCP 参数区显隐</summary>
    public bool IsTcp => Transport == ModbusTransport.Tcp;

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

    #endregion

    #region 连接状态（可观察属性）

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBrush))]
    public partial bool IsConnected { get; set; }

    /// <summary>状态颜色（绿=已连接，灰=未连接）</summary>
    public IBrush StatusBrush
        => IsConnected ? Brushes.Green : Brushes.Gray;

    [ObservableProperty]
    public partial string StatusText { get; set; } = Strings.Get("Status_NotConnected");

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

    [ObservableProperty]
    public partial RegisterDataType ReadDataType { get; set; } = RegisterDataType.Int16;

    [ObservableProperty]
    public partial string ReadSlaveId { get; set; } = "1";

    [ObservableProperty]
    public partial string ReadStartAddress { get; set; } = "0";

    [ObservableProperty]
    public partial string ReadCount { get; set; } = "10";

    [ObservableProperty]
    public partial string ReadStatusText { get; set; } = Strings.Get("Status_Ready");

    /// <summary>从站号（轮询复用读取面板的从站号）</summary>
    public byte ResolveSlaveId()
        => byte.TryParse(ReadSlaveId, out var slaveId) ? slaveId : (byte)1;

    /// <summary>读取命令：四区读取，寄存器区按选中数据类型走类型化读取</summary>
    [RelayCommand]
    private async Task ReadAsync()
    {
        if (!RegisterPanelParse.TryParseCommon(ReadSlaveId, ReadStartAddress, ReadCount, out var slaveIdValue, out var start, out var count))
        {
            ReadStatusText = Strings.Get("Status_ParseInvalid");
            return;
        }

        ReadStatusText = Strings.Get("Status_ReadRunning");
        try
        {
            var client = _client ?? throw new InvalidOperationException(Strings.Get("Error_NotConnected"));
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

            ReadStatusText = Strings.Format("Status_ReadSuccess", rows.Length);
        }
        catch (Exception ex)
        {
            ReadStatusText = Strings.Format("Status_ReadFailed", ex.Message);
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

    /// <summary>ComboBox 选项：寄存器解码数据类型</summary>
    public static RegisterDataType[] WriteDataTypeOptions { get; } =
    [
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
    public partial ModbusFunctionCode WriteFunctionCode { get; set; } = ModbusFunctionCode.WriteHoldingRegisters;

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
            return Strings.Format("RW_WriteCount", count);
        }
    }

    /// <summary>写入目标地址（保持寄存器展示约定）</summary>
    public string WriteTargetAddress
        => int.TryParse(WriteStartAddress, out var address) ? (address + 40001).ToString() : WriteStartAddress;

    [ObservableProperty]
    public partial string WriteStatusText { get; set; } = Strings.Get("Status_Ready");

    /// <summary>写入命令：线圈按原始 16 位值解析；寄存器按选中数据类型走类型化写入（单值/多值自动分发）</summary>
    [RelayCommand]
    private async Task WriteAsync()
    {
        if (!RegisterPanelParse.TryParseCommon(WriteSlaveId, WriteStartAddress, "1", out var slaveIdValue, out var start, out _))
        {
            WriteStatusText = Strings.Get("Status_ParseInvalid");
            return;
        }

        WriteStatusText = Strings.Get("Status_WriteRunning");
        try
        {
            var client = _client ?? throw new InvalidOperationException(Strings.Get("Error_NotConnected"));
            var count = 0;
            if (WriteFunctionCode == ModbusFunctionCode.WriteCoils)
            {
                // 线圈按原始 16 位值解析，非零即置位
                if (!RegisterPanelParse.TryParseValues(WriteValues, out var coilValues))
                {
                    WriteStatusText = Strings.Get("Status_WriteValuesInvalid");
                    return;
                }

                var bits = coilValues.Select(v => v != 0).ToArray();
                if (bits.Length == 1)
                {
                    await client.WriteSingleCoilAsync(slaveIdValue, start, bits[0]);
                }
                else
                {
                    await client.WriteMultipleCoilsAsync(slaveIdValue, start, bits);
                }

                count = bits.Length;
            }
            else
            {
                // 寄存器按选中数据类型解析并走类型化写入
                if (!RegisterPanelParse.TryParseValues(WriteValues, WriteDataType, out var values))
                {
                    WriteStatusText = Strings.Get("Status_WriteValuesInvalid");
                    return;
                }

                await client.WriteRegistersAsync(slaveIdValue, start, values, WriteDataType);
                count = values.Length;
            }

            WriteStatusText = Strings.Format("Status_WriteSuccess", count);
        }
        catch (Exception ex)
        {
            WriteStatusText = Strings.Format("Status_WriteFailed", ex.Message);
        }
    }

    #endregion

    #region 连接命令

    [RelayCommand]
    public async Task ConnectAsync()
    {
        if (IsConnected || !TryBuildSettings(out var settings))
        {
            StatusText = Strings.Get("Status_InvalidParams");
            return;
        }

        StatusText = Strings.Get("Status_Connecting");
        try
        {
            DisconnectCore();
            _client = _factory.Create(settings);
            await _client.ConnectAsync();
            IsConnected = true;
            StatusText = Strings.Format("Status_Connected", settings.Transport);
        }
        catch (Exception ex)
        {
            StatusText = Strings.Format("Status_ConnectFailed", ex.Message);
        }
    }

    [RelayCommand]
    public async Task DisconnectAsync()
    {
        if (!IsConnected)
        {
            return;
        }

        StopPollingCore();
        PollStatusText = Strings.Get("Poll_NotStarted");
        try
        {
            await Task.Run(DisconnectCore);
            IsConnected = false;
            StatusText = Strings.Get("Status_NotConnected");
        }
        catch (Exception ex)
        {
            StatusText = Strings.Format("Status_ConnectFailed", ex.Message);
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

    /// <summary>新点位：读取功能码</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointDataTypeOptions))]
    public partial ModbusFunctionCode NewPointFunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>新点位：地址</summary>
    [ObservableProperty]
    public partial string NewPointAddress { get; set; } = "0";

    /// <summary>新点位：批量添加数量（地址按类型寄存器数步进）</summary>
    [ObservableProperty]
    public partial string NewPointCount { get; set; } = "1";
    /// <summary>新点位：解码数据类型</summary>
    [ObservableProperty]
    public partial RegisterDataType NewPointDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>新点位数据类型选项：位区仅有 Bool，寄存器区支持全部寄存器类型</summary>
    public RegisterDataType[] NewPointDataTypeOptions
        => NewPointFunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
            ? [RegisterDataType.Bool]
            : PointDataTypeOptions;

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
    public partial string PollStatusText { get; set; } = Strings.Get("Poll_NotStarted");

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
        if (!ushort.TryParse(NewPointAddress, out var startAddress) || !ushort.TryParse(NewPointCount, out var count) || count == 0)
        {
            PollStatusText = Strings.Get("Status_ParseInvalid");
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
                p.Address == address && p.FunctionCode == NewPointFunctionCode && p.DataType == NewPointDataType);
            if (duplicate)
            {
                skipped++;
                continue;
            }

            newRows.Add(new PollPointRow(NewPointFunctionCode, address, NewPointDataType));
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
        }

        PollStatusText = Strings.Format("Poll_PointsAdded", added, skipped);
    }

    // 按功能码、地址排序点位表（重排保留行对象引用，选中态不丢失）
    private void SortPollPointsCore()
    {
        var sorted = PollPoints.OrderBy(p => p.FunctionCode).ThenBy(p => p.Address).ToList();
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
    }

    /// <summary>移除全部轮询点位；正在轮询时同步停止</summary>
    [RelayCommand]
    private void RemoveAllPollPoints()
    {
        if (PollPoints.Count == 0)
        {
            return;
        }

        StopPollingCore();
        lock (_pollPointsGate)
        {
            PollPoints.Clear();
        }

        SelectedPollPoint = null;
        PollStatusText = Strings.Get("Poll_Stopped");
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
            PollStatusText = Strings.Get("Poll_NeedConnection");
            return;
        }

        if (PollPoints.Count == 0)
        {
            PollStatusText = Strings.Get("Poll_NoPoints");
            return;
        }

        if (!int.TryParse(PollingIntervalMs, out var interval))
        {
            PollStatusText = Strings.Get("Poll_InvalidParams");
            return;
        }

        _pollingCancellation = new CancellationTokenSource();
        _pollingLoop = Task.Run(() => RunPollingLoopAsync(interval, _pollingCancellation.Token));
        IsPolling = true;
        PollStatusText = Strings.Get("Poll_Started");
    }

    /// <summary>停止轮询（等待当前轮进行完或超时）</summary>
    [RelayCommand]
    private void StopPolling()
    {
        StopPollingCore();
        PollStatusText = Strings.Get("Poll_Stopped");
    }

    private void StopPollingCore()
    {
        if (_pollingCancellation is null)
        {
            IsPolling = false;
            return;
        }

        _pollingCancellation.Cancel();
        try
        {
            _pollingLoop?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // 循环内已捕获业务异常，此处仅吞掉取消传播
        }

        _pollingCancellation.Dispose();
        _pollingCancellation = null;
        _pollingLoop = null;
        IsPolling = false;
    }

    #endregion

    #region 轮询循环（UI 层调度）

    // 每周期逐点位读取：单点位失败不影响其他点位，结果统一调度回 UI 线程更新
    private async Task RunPollingLoopAsync(int intervalMs, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(50, intervalMs)));
        var slaveId = ResolveSlaveId();
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var stopwatch = Stopwatch.StartNew();
            var client = _client;
            if (client is null)
            {
                continue;
            }

            // 后台线程遍历前取快照，与 UI 线程的点位增删/排序互斥
            PollPointRow[] snapshot;
            lock (_pollPointsGate)
            {
                snapshot = PollPoints.ToArray();
            }

            var updates = new List<(PollPointRow Row, RegisterRow Result)>();
            var errors = new List<(PollPointRow Row, string Message)>();
            foreach (var point in snapshot)
            {
                try
                {
                    updates.Add((point, await ReadPollPointAsync(client, slaveId, point)));
                }
                catch (Exception ex)
                {
                    errors.Add((point, ex.Message));
                }
            }

            var elapsed = stopwatch.ElapsedMilliseconds;
            var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var (row, result) in updates)
                {
                    row.Update(result, timestamp);
                }

                foreach (var (row, message) in errors)
                {
                    row.MarkError(message);
                }

                PollStatusText = Strings.Format("Poll_LastRun", timestamp, elapsed);
            });
        }
    }

    // 单点位读取：按功能码路由读取区，按数据类型类型化读取并格式化
    private static async Task<RegisterRow> ReadPollPointAsync(IProtocolClient client, byte slaveId, PollPointRow point)
    {
        switch (point.FunctionCode)
        {
            case ModbusFunctionCode.ReadCoils:
                return RegisterPanelParse.ToRows(point.Address, await client.ReadCoilsAsync(slaveId, point.Address, 1))[0];
            case ModbusFunctionCode.ReadDiscreteInputs:
                return RegisterPanelParse.ToRows(point.Address, await client.ReadDiscreteInputsAsync(slaveId, point.Address, 1))[0];
        }
        var area = point.FunctionCode == ModbusFunctionCode.ReadInputRegisters ? RegisterArea.Input : RegisterArea.Holding;
        return point.DataType switch
        {
            RegisterDataType.Int16 => RegisterRowFormat.FromInt16s(point.Address, await client.ReadInt16sAsync(slaveId, point.Address, 1, area))[0],
            RegisterDataType.UInt16 => RegisterRowFormat.FromUInt16s(point.Address, await client.ReadUInt16sAsync(slaveId, point.Address, 1, area))[0],
            RegisterDataType.Int32 => RegisterRowFormat.FromInt32s(point.Address, await client.ReadInt32sAsync(slaveId, point.Address, 1, area))[0],
            RegisterDataType.UInt32 => RegisterRowFormat.FromUInt32s(point.Address, await client.ReadUInt32sAsync(slaveId, point.Address, 1, area))[0],
            RegisterDataType.Int64 => RegisterRowFormat.FromInt64s(point.Address, await client.ReadInt64sAsync(slaveId, point.Address, 1, area))[0],
            RegisterDataType.UInt64 => RegisterRowFormat.FromUInt64s(point.Address, await client.ReadUInt64sAsync(slaveId, point.Address, 1, area))[0],
            RegisterDataType.Float32 => RegisterRowFormat.FromFloat32s(point.Address, await client.ReadFloatsAsync(slaveId, point.Address, 1, area))[0],
            _ => RegisterRowFormat.FromFloat64s(point.Address, await client.ReadDoublesAsync(slaveId, point.Address, 1, area))[0],
        };
    }

    #endregion

    #region 私有方法

    private void DisconnectCore()
    {
        _client?.Disconnect();
        _client?.Dispose();
        _client = null;
    }

    internal bool TryBuildSettings(out ModbusConnectionSettings settings)
    {
        if (!int.TryParse(Port, out var portValue) || !int.TryParse(BaudRate, out var baudValue)
            || !int.TryParse(TimeoutMilliseconds, out var timeoutValue))
        {
            StatusText = Strings.Get("Status_InvalidParams");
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

        if (!int.TryParse(PollingIntervalMs, out var interval))
        {
            return null;
        }

        return new PollingConfig
        {
            IntervalMs = interval,
            Points = PollPoints
                .Select(p => new PollPointConfig { FunctionCode = p.FunctionCode, Address = p.Address, DataType = p.DataType })
                .ToList(),
        };
    }

    /// <summary>应用编辑后的连接参数：断开原连接、刷新全部参数（排列方式与端序随新连接生效）</summary>
    public async Task ApplyConnectionSettingsAsync(string newName, string newGroup, ModbusConnectionSettings settings)
    {
        StopPollingCore();
        PollStatusText = Strings.Get("Poll_NotStarted");
        try
        {
            await Task.Run(DisconnectCore);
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
        StatusText = Strings.Get("Status_NotConnected");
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
            PollPoints.Add(new PollPointRow(pointConfig.FunctionCode, pointConfig.Address, dataType));
        }
    }

    #endregion

    #region 生命周期

    public void Dispose()
    {
        StopPollingCore();
        DisconnectCore();
    }

    #endregion
}