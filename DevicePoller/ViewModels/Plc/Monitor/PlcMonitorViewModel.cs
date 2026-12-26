using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Controls;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using RentADeveloper.ResXLocalization;
using System.Collections.Specialized;
using System.Collections.ObjectModel;
using DevicePoller.Models;
using DevicePoller.ViewModels.Base;
using System.Globalization;

namespace DevicePoller.ViewModels.Plc;

/// <summary>PLC点位监控页：多连接分组监控、顶部添加点位与行内写入</summary>
public partial class PlcMonitorViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly IProtocolClientFactory _factory;
    private readonly PlcClientViewModel _client;
    private readonly IDialogService _dialogService;
    private readonly HistoryRecorder? _history;

    /// <summary>监控点位发生变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    public PlcMonitorViewModel(IProtocolClientFactory factory, PlcClientViewModel client, PollerProject project, IDialogService dialogService, HistoryRecorder? history = null)
    {
        _factory = factory;
        _client = client;
        _dialogService = dialogService;
        _history = history;
        _historySettings = new HistorySettings { RetentionDays = project.History.RetentionDays, MaxSizeMb = project.History.MaxSizeMb };
        ApplyHistorySettings();
        RetentionDaysText = _historySettings.RetentionDays.ToString(CultureInfo.InvariantCulture);
        MaxHistorySizeText = _historySettings.MaxSizeMb.ToString(CultureInfo.InvariantCulture);

        foreach (var groupConfig in project.MonitorGroups)
        {
            var group = CreateMonitorGroup(groupConfig.ConnectionName);
            SubscribeGroup(group);
            foreach (var point in groupConfig.Points)
            {
                group.LoadPoint(point);
            }

            Groups.Add(group);
        }

        Groups.CollectionChanged += (_, _) => RefreshTagFilters();
        ProjectChanged += (_, _) => OnMonitorPointsChanged();
        // 连接删除时级联移除其监控分组
        _client.Connections.CollectionChanged += OnConnectionsChanged;
        _client.ConnectionRenamed += OnConnectionRenamed;
        _client.MonitorPointImporter = ImportMonitorPoints;
        _client.ProjectChanged += (_, _) =>
        {
            foreach (var group in Groups)
            {
                group.RefreshReadOnly();
            }
        };
        // 启动加载工程后立即重建标签候选与筛选（此时无变更事件）
        OnMonitorPointsChanged();
        RefreshRunState();

        foreach (var scriptConfig in project.MonitorWriteScripts)
        {
            WriteScripts.Add(new MonitorWriteScriptViewModel(this, scriptConfig));
        }

        if (WriteScripts.Count > 0)
        {
            SelectedWriteScript = WriteScripts[0];
        }

        RefreshWritePointOptions();
    }

    #endregion

    #region 可观察属性与分组

    /// <summary>监控分组列表（每组绑定一个已保存连接）</summary>
    public ObservableCollection<MonitorGroupViewModel> Groups { get; } = [];

    /// <summary>筛选后的分组列表（按标签与点位名称匹配过滤，供页面展示与全局启停）</summary>
    public ObservableCollection<MonitorGroupViewModel> FilteredGroups { get; } = [];

    /// <summary>是否没有任何监控分组（控制空态提示显隐）</summary>
    public bool HasNoGroups => Groups.Count == 0;

    /// <summary>筛选生效但无匹配分组（控制无匹配提示显隐）</summary>
    public bool HasNoMatches => Groups.Count > 0 && FilteredGroups.Count == 0;

    /// <summary>标签筛选项（由全部监控点位的标签聚合，勾选即纳入筛选）</summary>
    public ObservableCollection<TagFilterItem> TagFilters { get; } = [];

    /// <summary>筛选按钮摘要文案（未勾选显示全部标签，勾选显示标签名列表）</summary>
    public string TagFilterSummary
    {
        get
        {
            var selected = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToList();
            return selected.Count == 0 ? LangStrings.Get("Mon_TagAll") : string.Join(", ", selected);
        }
    }

    /// <summary>点位名称搜索关键字（模糊匹配，空表示全部）</summary>
    [ObservableProperty]
    public partial string PointSearchText { get; set; } = string.Empty;

    /// <summary>是否有点位名称搜索关键字（控制清除按钮显隐）</summary>
    public bool HasPointSearchText => !string.IsNullOrWhiteSpace(PointSearchText);

    partial void OnPointSearchTextChanged(string value)
    {
        ApplyMonitorFilter();
        OnPropertyChanged(nameof(HasPointSearchText));
    }

    /// <summary>全局状态文案</summary>
    [ObservableProperty]
    public partial string MonStatusText { get; set; } = LangStrings.Get("Mon_Idle");

    /// <summary>是否有分组监控中（控制全局启停按钮与点位表导入可用性）</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportPointsCommand))]
    public partial bool IsAnyRunning { get; set; }

    /// <summary>ComboBox 选项：监控功能码（决定监控区）</summary>
    public static ModbusFunctionCode[] PollingOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    /// <summary>ComboBox 选项：点位解码数据类型</summary>
    public static RegisterDataType[] DataTypeOptions { get; } =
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

    #endregion

    #region 添加点位（可观察属性）

    /// <summary>可选源连接（实时复用客户端管理页连接列表）</summary>
    public ObservableCollection<ConnectionViewModel> SourceConnections => _client.Connections;

    /// <summary>选中的源连接（新增点位归属的连接）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial ConnectionViewModel? SelectedSourceConnection { get; set; }

    /// <summary>添加点位状态文案</summary>
    [ObservableProperty]
    public partial string AddPointStatusText { get; set; } = " ";

    /// <summary>新点位：功能码</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointDataTypeOptions))]
    [NotifyPropertyChangedFor(nameof(NewPointTypeError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial ModbusFunctionCode NewPointFunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>点位数据类型全量选项（固定实例，避免 ComboBox 因选项列表重建而丢选中态）</summary>
    private static readonly RegisterDataType[] AllTypeOptions =
    [
        RegisterDataType.Bool,
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float32,
        RegisterDataType.Float64,
    ];

    /// <summary>新点位数据类型选项（包含全部类型；与功能码不兼容的组合在切换/添加时自动纠正）</summary>
    public RegisterDataType[] NewPointDataTypeOptions
        => AllTypeOptions;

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

    partial void OnNewPointDataTypeChanged(RegisterDataType value)
    {
        OnPropertyChanged(nameof(NewPointDataTypeIndex));
        OnPropertyChanged(nameof(NewPointTypeError));
        OnPropertyChanged(nameof(NewPointTransformError));
        OnPropertyChanged(nameof(CanSubmitNewPoint));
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


    /// <summary>新点位：名称（可空；批量添加且数量大于 1 时自动追加序号）</summary>
    [ObservableProperty]
    public partial string NewPointName { get; set; } = string.Empty;

    /// <summary>新点位：标签输入（逗号分隔，可空；连接名标签由分组自动附加）</summary>
    [ObservableProperty]
    public partial string NewPointTags { get; set; } = string.Empty;

    /// <summary>标签下拉候选（全部监控点位的已有标签聚合，随点位变化重建）</summary>
    public ObservableCollection<string> TagSuggestions { get; } = [];

    /// <summary>下拉中选中的候选标签（选中即追加到标签输入并清空，支持连续选择多个）</summary>
    [ObservableProperty]
    public partial string? SelectedTagSuggestion { get; set; }

    partial void OnSelectedTagSuggestionChanged(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var tags = NewPointTags
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToList();
        if (!tags.Contains(value))
        {
            tags.Add(value);
        }

        // 追加后保留尾逗号，方便继续输入下一个标签
        NewPointTags = string.Join(",", tags) + ",";
        SelectedTagSuggestion = null;
    }

    /// <summary>新点位：从站号</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointSlaveIdError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointSlaveId { get; set; } = "1";

    /// <summary>新点位：起始地址</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointAddressError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointAddress { get; set; } = "0";

    /// <summary>新点位：批量添加数量（地址按类型寄存器数步进）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointCountError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointCount { get; set; } = "1";

    /// <summary>新点位：解码数据类型</summary>
    [ObservableProperty]
    public partial RegisterDataType NewPointDataType { get; set; } = RegisterDataType.Int16;

    #region 换算与位解析（新点位草稿）

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointTransformError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointScale { get; set; } = "1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointTransformError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointOffset { get; set; } = "0";

    [ObservableProperty]
    public partial string NewPointUnit { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointTransformError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointDecimals { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointTransformError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointBitIndex { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointTransformError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointEnumMap { get; set; } = string.Empty;

    /// <summary>换算配置错误文案（通过为 null）</summary>
    public string? NewPointTransformError
    {
        get
        {
            if (!TryBuildNewPointTransform(out var transform, out var errorKey))
            {
                return LangStrings.Get(errorKey);
            }

            return transform.BitIndex is not null && !PointValueTransform.SupportsBit(NewPointFunctionCode, NewPointDataType)
                ? LangStrings.Get("Val_BitType")
                : null;
        }
    }

    private bool TryBuildNewPointTransform(out PointValueTransform transform, out string errorKey)
        => PointValueTransform.TryParse(
            NewPointScale, NewPointOffset, NewPointUnit, NewPointDecimals, NewPointBitIndex, NewPointEnumMap,
            out transform, out errorKey);

    private void ResetNewPointTransform()
    {
        NewPointScale = "1";
        NewPointOffset = "0";
        NewPointUnit = string.Empty;
        NewPointDecimals = string.Empty;
        NewPointBitIndex = string.Empty;
        NewPointEnumMap = string.Empty;
    }

    #endregion

    /// <summary>从站号行内错误文案（通过为 null）</summary>
    public string? NewPointSlaveIdError
        => byte.TryParse(NewPointSlaveId, out _) ? null : LangStrings.Format("Val_SlaveIdRange", 0, 255);

    /// <summary>起始地址行内错误文案（通过为 null）</summary>
    public string? NewPointAddressError
        => ushort.TryParse(NewPointAddress, out _) ? null : LangStrings.Get("Val_AddressRange");

    /// <summary>数量行内错误文案（通过为 null）</summary>
    public string? NewPointCountError
        => ushort.TryParse(NewPointCount, out var count) && count > 0 ? null : LangStrings.Get("Val_CountRange");

    /// <summary>数据类型与功能码是否匹配（位区仅 Bool、寄存器区不支持 Bool；通过为 null）</summary>
    public string? NewPointTypeError
    {
        get
        {
            var isBitArea = NewPointFunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
            return isBitArea != (NewPointDataType == RegisterDataType.Bool) ? LangStrings.Get("Mon_TypeMismatch") : null;
        }
    }

    /// <summary>新增点位表单是否可提交（已选连接且各字段行内校验通过）</summary>
    public bool CanSubmitNewPoint
        => SelectedSourceConnection is not null
           && NewPointSlaveIdError is null
           && NewPointAddressError is null
           && NewPointCountError is null
           && NewPointTypeError is null
           && NewPointTransformError is null;

    #endregion

    #region 命令

    /// <summary>快速清空点位名称搜索输入并恢复全部点位</summary>
    [RelayCommand]
    private void ClearPointSearch()
        => PointSearchText = string.Empty;

    /// <summary>手动新增点位：选中连接后按功能码/起始地址/数量/数据类型批量生成</summary>
    [RelayCommand]
    private void AddPoint()
    {
        var connection = SelectedSourceConnection;
        if (connection is null)
        {
            AddPointStatusText = LangStrings.Get("Mon_SelectConnection");
            return;
        }

        // 行内校验与提交同源：任一字段未通过即拒绝，文案与行内提示一致
        if (NewPointSlaveIdError is not null || NewPointAddressError is not null || NewPointCountError is not null)
        {
            AddPointStatusText = LangStrings.Get("Status_ParseInvalid");
            return;
        }

        // 位区仅支持 Bool，寄存器区不支持 Bool：不兼容组合直接拒绝
        if (NewPointTypeError is not null)
        {
            AddPointStatusText = LangStrings.Get("Mon_TypeMismatch");
            return;
        }

        if (NewPointTransformError is { } transformError)
        {
            AddPointStatusText = transformError;
            return;
        }

        TryBuildNewPointTransform(out var transform, out _);
        byte.TryParse(NewPointSlaveId, out var slaveId);
        ushort.TryParse(NewPointAddress, out var startAddress);
        ushort.TryParse(NewPointCount, out var count);

        var userTags = NewPointTags
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != connection.Name)
            .Distinct()
            .ToList();

        var group = GetOrCreateGroup(connection.Name);
        var step = RegisterDataTypeInfo.RegisterCount(NewPointDataType);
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

            // 数量大于 1 且填了名称时按序号区分，避免整批同名
            var pointName = count == 1 ? NewPointName.Trim() : string.IsNullOrWhiteSpace(NewPointName) ? string.Empty : $"{NewPointName.Trim()}{i + 1}";
            if (group.TryAddPoint(slaveId, pointName, NewPointFunctionCode, (ushort)(startAddress + offset), NewPointDataType, userTags, transform))
            {
                added++;
            }
            else
            {
                skipped++;
            }
        }

        if (added > 0)
        {
            // 添加成功后清空点位名称与标签输入，便于连续录入；换算项收在浮层里，一并复位避免误带
            NewPointName = string.Empty;
            NewPointTags = string.Empty;
            ResetNewPointTransform();
            OnGroupChanged();
        }

        AddPointStatusText = LangStrings.Format("Poll_PointsAdded", added, skipped);
    }

    /// <summary>应用行内编辑的换算配置；倍率或偏移变化会改变脚本写入值的含义，被脚本引用时先确认</summary>
    [RelayCommand]
    private async Task ApplyPointTransformAsync(MonitorPointRow? row)
    {
        if (row is null)
        {
            return;
        }

        decimal? low = null;
        decimal? high = null;
        if (!row.TryReadTransformDraft(out var transform, out var errorKey)
            || !row.TryReadLimitDraft(out low, out high, out errorKey))
        {
            row.TransformError = LangStrings.Get(errorKey);
            return;
        }

        row.TransformError = null;
        var recordedChanged = row.IsRecordedDraft != row.IsRecorded;
        var scalingChanged = transform.Scale != row.Transform.Scale || transform.Offset != row.Transform.Offset;
        if (scalingChanged
            && IsReferencedByScript(row)
            && !await _dialogService.ShowActionConfirmAsync(
                LangStrings.Get("Mon_ScaleChangeTitle"),
                LangStrings.Get("Mon_ScaleChangeMessage"),
                LangStrings.Get("Mon_Apply")))
        {
            return;
        }

        row.ApplySettings(transform, row.IsRecordedDraft, low, high);
        if (recordedChanged)
        {
            OnPropertyChanged(nameof(RecordedCountText));
        }
    }

    private bool IsReferencedByScript(MonitorPointRow row)
        => row.IsRegisterWritable && WriteScripts.Any(script => script.Config.Steps.Any(step =>
            step.ConnectionName == row.OwnerConnectionName
            && step.SlaveId == row.SlaveId
            && step.FunctionCode == row.FunctionCode
            && step.DataType == row.DataType
            && step.Address == row.Address));

    /// <summary>带确认删除点位（移动端详情页入口）：确认后转调所属分组既有删除；分组监控中不执行</summary>
    [RelayCommand(CanExecute = nameof(CanRequestDeletePoint))]
    private async Task RequestDeletePointAsync(MonitorPointRow? row)
    {
        if (row?.Owner is not { } group || group.IsRunning)
        {
            return;
        }

        var display = string.IsNullOrWhiteSpace(row.Name) ? $"{row.AreaDisplay} {row.Address}" : row.Name;
        if (!await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Mobile_DeletePointTitle"),
                LangStrings.Format("Mobile_DeletePointMessage", display)))
        {
            return;
        }

        group.DeletePointCommand.Execute(row);
    }

    private bool CanRequestDeletePoint(MonitorPointRow? row) => row?.Owner is { IsRunning: false };

    /// <summary>带确认删除连接下的全部监控点位（移动端分组卡片入口）：确认后清空该连接的分组；分组监控中不执行</summary>
    [RelayCommand(CanExecute = nameof(CanRequestClearGroupPoints))]
    private async Task RequestClearGroupPointsAsync(MonitorGroupViewModel? group)
    {
        if (group is null || !CanRequestClearGroupPoints(group))
        {
            return;
        }

        if (!await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Mobile_DeleteConnectionPointsTitle"),
                LangStrings.Format("Mobile_DeleteConnectionPointsMessage", group.ConnectionName, CountPointsFor(group.ConnectionName))))
        {
            return;
        }

        // 确认框等待期间分组可能已开始监控，执行前逐组复核
        foreach (var target in Groups.Where(g => g.ConnectionName == group.ConnectionName && !g.IsRunning).ToList())
        {
            target.ClearPoints();
        }
    }

    private bool CanRequestClearGroupPoints(MonitorGroupViewModel? group)
        => group is { IsRunning: false, Points.Count: > 0 };

    /// <summary>全部开始：只针对筛选结果，自动连接并启动监控，单个失败不阻塞其他</summary>
    [RelayCommand]
    private async Task StartAllAsync()
    {
        // 含录制点位的分组即使被筛掉也要启动
        var targets = FilteredGroups.Union(Groups.Where(g => g.HasRecordedPoints)).ToList();
        if (targets.Count == 0)
        {
            MonStatusText = LangStrings.Get("Mon_NoGroups");
            return;
        }

        MonStatusText = LangStrings.Get("Mon_Starting");
        var results = await Task.WhenAll(targets.Select(StartGroupAsync));
        var ok = results.Count(r => r);
        MonStatusText = ok == targets.Count
            ? LangStrings.Get("Mon_Started")
            : LangStrings.Format("Mon_PartialStart", ok, targets.Count - ok);
        RefreshRunState();
    }

    /// <summary>全部停止：筛选结果与其余运行中的分组（运行期间筛选控件禁用，不停掉就无处可停）</summary>
    [RelayCommand]
    private async Task StopAllAsync()
    {
        await Task.WhenAll(FilteredGroups.Union(Groups.Where(g => g.IsRunning)).Select(g => g.StopAsync()));
        MonStatusText = LangStrings.Get("Mon_Stopped");
        RefreshRunState();
    }

    #endregion

    #region 历史录制

    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    private readonly HistorySettings _historySettings;

    /// <summary>当前设备是否支持录制（浏览器与手机不支持）</summary>
    public bool CanRecord => _history is not null;

    /// <summary>已开启录制的点位数说明</summary>
    public string RecordedCountText
        => LangStrings.Format("Hist_RecordedCount", Groups.Sum(g => g.Points.Count(p => p.IsRecorded)));

    [ObservableProperty]
    public partial string RetentionDaysText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MaxHistorySizeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExportFromText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExportToText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HistoryStatusText { get; set; } = " ";

    partial void OnRetentionDaysTextChanged(string value) => UpdateHistorySettings();

    partial void OnMaxHistorySizeTextChanged(string value) => UpdateHistorySettings();

    /// <summary>导出历史记录配置（供工程保存）</summary>
    public HistorySettings ExportHistorySettings()
        => new() { RetentionDays = _historySettings.RetentionDays, MaxSizeMb = _historySettings.MaxSizeMb };

    /// <summary>打开历史浮层时默认给出最近一小时</summary>
    [RelayCommand]
    private void BeginHistoryExport()
    {
        var now = DateTime.Now;
        ExportFromText = now.AddHours(-1).ToString(TimeFormat, CultureInfo.InvariantCulture);
        ExportToText = now.ToString(TimeFormat, CultureInfo.InvariantCulture);
        HistoryStatusText = " ";
        OnPropertyChanged(nameof(RecordedCountText));
    }

    [RelayCommand]
    private async Task ExportHistoryAsync()
    {
        if (_history is null)
        {
            return;
        }

        if (!TryParseTime(ExportFromText, out var from) || !TryParseTime(ExportToText, out var to) || from > to)
        {
            HistoryStatusText = LangStrings.Get("Hist_InvalidRange");
            return;
        }

        var english = Localizer.Current.CurrentCulture.TwoLetterISOLanguageName == "en";
        try
        {
            await using var stream = await _dialogService.OpenSaveFileAsync(
                $"history-{from:yyyyMMdd-HHmmss}.csv", "csv", "CSV", ["*.csv"]);
            if (stream is null)
            {
                return;
            }

            HistoryStatusText = LangStrings.Get("Hist_Exporting");
            await _history.FlushAsync();
            // 结束时间按整秒输入，包含该秒内的采样
            var count = await Task.Run(() => HistoryCsv.Write(stream, _history.Query(from, to.AddMilliseconds(999)), english));
            HistoryStatusText = LangStrings.Format("Hist_Exported", count);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<PlcMonitorViewModel>().Warning(ex, "导出历史记录失败");
            HistoryStatusText = LangStrings.Format("Csv_WriteFailed", ex.Message);
        }
    }

    private static bool TryParseTime(string text, out DateTimeOffset time)
        => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out time);

    // 输入中途的空值或非法值不覆盖当前配置
    private void UpdateHistorySettings()
    {
        if (!int.TryParse(RetentionDaysText, out var days) || days < 1
            || !int.TryParse(MaxHistorySizeText, out var size) || size < 1
            || (days == _historySettings.RetentionDays && size == _historySettings.MaxSizeMb))
        {
            return;
        }

        _historySettings.RetentionDays = days;
        _historySettings.MaxSizeMb = size;
        ApplyHistorySettings();
        OnGroupChanged();
    }

    private void ApplyHistorySettings()
    {
        if (_history is not null)
        {
            _history.Retention = TimeSpan.FromDays(_historySettings.RetentionDays);
            _history.MaxBytes = _historySettings.MaxSizeMb * 1024L * 1024;
        }
    }

    #endregion

    #region 趋势曲线

    /// <summary>同时显示的曲线上限</summary>
    public const int MaxTrendLines = 8;

    private const int MaxPointsPerLine = 2000;

    private static readonly Color[] TrendColors =
    [
        Color.Parse("#2563EB"), Color.Parse("#DC2626"), Color.Parse("#059669"), Color.Parse("#D97706"),
        Color.Parse("#7C3AED"), Color.Parse("#0891B2"), Color.Parse("#DB2777"), Color.Parse("#65A30D"),
    ];

    private readonly MonitorPointRow?[] _trendRows = new MonitorPointRow?[MaxTrendLines];
    private readonly TrendData[] _trendData = new TrendData[MaxTrendLines];
    private DispatcherTimer? _trendTimer;

    public ObservableCollection<TrendPointItem> TrendPoints { get; } = [];

    [ObservableProperty]
    public partial bool IsTrendOpen { get; set; }

    /// <summary>false 显示实时缓冲，true 显示历史库中的录制数据</summary>
    [ObservableProperty]
    public partial bool IsTrendHistory { get; set; }

    [ObservableProperty]
    public partial bool IsTrendPaused { get; set; }

    [ObservableProperty]
    public partial bool TrendAutoFit { get; set; } = true;

    [ObservableProperty]
    public partial IReadOnlyList<TrendLine> TrendLines { get; set; } = [];

    [ObservableProperty]
    public partial string TrendStatusText { get; set; } = " ";

    [ObservableProperty]
    public partial string TrendCursorText { get; set; } = " ";

    [ObservableProperty]
    public partial string TrendFromText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TrendToText { get; set; } = string.Empty;

    partial void OnIsTrendOpenChanged(bool value)
    {
        if (!value)
        {
            _trendTimer?.Stop();
            return;
        }

        RebuildTrendPoints();
        var now = DateTime.Now;
        TrendFromText = now.AddHours(-1).ToString(TimeFormat, CultureInfo.InvariantCulture);
        TrendToText = now.ToString(TimeFormat, CultureInfo.InvariantCulture);
        TrendStatusText = " ";
        TrendCursorText = " ";
        IsTrendHistory = false;
        IsTrendPaused = false;
        TrendAutoFit = true;
        RefreshTrend();
        _trendTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) =>
        {
            if (!IsTrendHistory && !IsTrendPaused)
            {
                RefreshTrend();
            }
        });
        _trendTimer.Start();
    }

    async partial void OnIsTrendHistoryChanged(bool value)
    {
        TrendCursorText = " ";
        TrendStatusText = " ";
        TrendAutoFit = true;
        if (value)
        {
            await LoadTrendHistoryAsync();
        }
        else
        {
            IsTrendPaused = false;
            RefreshTrend();
        }
    }

    // 恢复刷新时重新跟随数据
    partial void OnIsTrendPausedChanged(bool value)
    {
        if (!value && !IsTrendHistory)
        {
            TrendAutoFit = true;
            TrendCursorText = " ";
            RefreshTrend();
        }
    }

    /// <summary>用户缩放后保持其视图；实时模式同时暂停，避免新数据把视图拉走</summary>
    public void HoldTrendView()
    {
        TrendAutoFit = false;
        if (!IsTrendHistory)
        {
            IsTrendPaused = true;
        }
    }

    [RelayCommand]
    private void FitTrend()
    {
        // 属性未变化时不会触发重绘，先复位
        TrendAutoFit = false;
        TrendAutoFit = true;
    }

    [RelayCommand]
    private void CloseTrend() => IsTrendOpen = false;

    /// <summary>用实时缓冲重画曲线</summary>
    public void RefreshTrend()
    {
        for (var i = 0; i < MaxTrendLines; i++)
        {
            _trendData[i] = _trendRows[i]?.TrendBuffer?.Snapshot().BreakGaps().Downsample(MaxPointsPerLine) ?? TrendData.Empty;
        }

        PublishTrend();
    }

    /// <summary>游标移到指定时间：列表显示各曲线在该时刻的数值</summary>
    public void SetTrendCursor(DateTime time)
    {
        TrendCursorText = time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        foreach (var item in TrendPoints.Where(item => item.IsSelected))
        {
            var slot = Array.IndexOf(_trendRows, item.Row);
            item.ValueText = FormatTrendValue(item.Row, _trendData[slot].ValueAt(time));
        }
    }

    /// <summary>按时间段载入已录制的历史数据</summary>
    [RelayCommand]
    private async Task LoadTrendHistoryAsync()
    {
        if (_history is null)
        {
            return;
        }

        if (!TryParseTime(TrendFromText, out var from) || !TryParseTime(TrendToText, out var to) || from > to)
        {
            TrendStatusText = LangStrings.Get("Hist_InvalidRange");
            return;
        }

        var keys = _trendRows.Select(row => row is null ? ((string, byte, ModbusFunctionCode, ushort, RegisterDataType, int?, string)?)null : TrendKey(row)).ToArray();
        TrendStatusText = LangStrings.Get("Trend_Loading");
        try
        {
            await _history.FlushAsync();
            var (data, count) = await Task.Run(() => ReadTrendHistory(_history, keys, from, to.AddMilliseconds(999)));
            // 读取期间切回了实时模式
            if (!IsTrendHistory)
            {
                return;
            }

            data.CopyTo(_trendData, 0);
            TrendAutoFit = true;
            PublishTrend();
            TrendStatusText = count == 0 ? LangStrings.Get("Trend_NoHistory") : LangStrings.Format("Trend_Loaded", count);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<PlcMonitorViewModel>().Warning(ex, "读取历史曲线失败");
            TrendStatusText = LangStrings.Format("Trend_LoadFailed", ex.Message);
        }
    }

    private static (TrendData[] Data, int Count) ReadTrendHistory(
        HistoryRecorder history,
        (string, byte, ModbusFunctionCode, ushort, RegisterDataType, int?, string)?[] keys,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        var slots = new Dictionary<(string, byte, ModbusFunctionCode, ushort, RegisterDataType, int?, string), int>();
        for (var i = 0; i < keys.Length; i++)
        {
            if (keys[i] is { } key)
            {
                slots.TryAdd(key, i);
            }
        }

        var times = keys.Select(_ => new List<DateTime>()).ToArray();
        var values = keys.Select(_ => new List<double>()).ToArray();
        var count = 0;
        foreach (var (series, time, value) in history.Query(from, to))
        {
            var key = (series.ConnectionName, series.SlaveId, series.FunctionCode, series.Address, series.DataType, series.BitIndex, series.Unit);
            if (!slots.TryGetValue(key, out var slot))
            {
                continue;
            }

            times[slot].Add(time.LocalDateTime);
            values[slot].Add(value is null ? double.NaN : Convert.ToDouble(value, CultureInfo.InvariantCulture));
            count++;
        }

        var data = keys
            .Select((_, i) => new TrendData([.. times[i]], [.. values[i]]).BreakGaps().Downsample(MaxPointsPerLine))
            .ToArray();
        return (data, count);
    }

    private static (string, byte, ModbusFunctionCode, ushort, RegisterDataType, int?, string) TrendKey(MonitorPointRow row)
        => (row.OwnerConnectionName, row.SlaveId, row.FunctionCode, row.Address, row.DataType, row.Transform.BitIndex, row.Transform.Unit);

    // 打开时按当前点位重建可选列表；已删除点位让出槽位
    private void RebuildTrendPoints()
    {
        var rows = Groups.SelectMany(g => g.Points).ToList();
        for (var i = 0; i < MaxTrendLines; i++)
        {
            if (_trendRows[i] is { } row && !rows.Contains(row))
            {
                row.TrendBuffer = null;
                _trendRows[i] = null;
            }
        }

        TrendPoints.Clear();
        foreach (var row in rows)
        {
            var slot = Array.IndexOf(_trendRows, row);
            var item = new TrendPointItem(row) { IsSelected = slot >= 0 };
            if (slot >= 0)
            {
                item.Brush = new SolidColorBrush(TrendColors[slot]);
            }

            item.PropertyChanged += OnTrendItemChanged;
            TrendPoints.Add(item);
        }
    }

    private async void OnTrendItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not TrendPointItem item || e.PropertyName != nameof(TrendPointItem.IsSelected))
        {
            return;
        }

        var slot = Array.IndexOf(_trendRows, item.Row);
        if (item.IsSelected && slot < 0)
        {
            slot = Array.IndexOf(_trendRows, null);
            if (slot < 0)
            {
                TrendStatusText = LangStrings.Format("Trend_TooMany", MaxTrendLines);
                item.IsSelected = false;
                return;
            }

            _trendRows[slot] = item.Row;
            item.Row.TrendBuffer = new TrendBuffer();
            item.Brush = new SolidColorBrush(TrendColors[slot]);
        }
        else if (!item.IsSelected && slot >= 0)
        {
            _trendRows[slot] = null;
            item.Row.TrendBuffer = null;
            item.Brush = Brushes.Transparent;
            item.ValueText = string.Empty;
        }
        else
        {
            return;
        }

        if (IsTrendHistory)
        {
            await LoadTrendHistoryAsync();
        }
        else
        {
            RefreshTrend();
        }
    }

    private void PublishTrend()
    {
        TrendLines = Enumerable.Range(0, MaxTrendLines)
            .Where(i => _trendRows[i] is not null)
            .Select(i => new TrendLine(TrendColors[i], _trendData[i]))
            .ToList();

        // 游标未放置时列表显示最新值
        if (string.IsNullOrWhiteSpace(TrendCursorText))
        {
            foreach (var item in TrendPoints.Where(item => item.IsSelected))
            {
                var values = _trendData[Array.IndexOf(_trendRows, item.Row)].Values;
                item.ValueText = FormatTrendValue(item.Row, values.Length == 0 || double.IsNaN(values[^1]) ? null : values[^1]);
            }
        }
    }

    private static string FormatTrendValue(MonitorPointRow row, double? value)
        => value is { } number
            ? $"{number.ToString("0.###", CultureInfo.InvariantCulture)} {row.Transform.Unit}".TrimEnd()
            : "—";

    #endregion

    #region 点位表导入导出

    /// <summary>预览里最多列出的错误行数</summary>
    private const int MaxListedErrors = 10;

    [RelayCommand]
    private Task ExportPointsAsync()
        => SaveCsvAsync($"points-{DateTime.Now:yyyyMMdd-HHmmss}.csv", ExportImportedPoints(), "Csv_Exported");

    [RelayCommand]
    private Task ExportPointTemplateAsync()
        => SaveCsvAsync("points-template.csv", [], "Csv_TemplateSaved");

    /// <summary>读取点位表，预览确认后把不重复的合法行并入监控分组</summary>
    [RelayCommand(CanExecute = nameof(CanImportPoints))]
    private async Task ImportPointsAsync()
    {
        byte[] content;
        try
        {
            var file = await _dialogService.OpenReadFileAsync(LangStrings.Get("Csv_Import"), ["*.csv"]);
            if (file is null)
            {
                return;
            }

            await using var stream = file.Value.Stream;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            content = buffer.ToArray();
        }
        catch (Exception ex)
        {
            // 常见原因是文件仍被表格软件占用
            Serilog.Log.ForContext<PlcMonitorViewModel>().Warning(ex, "读取点位表失败");
            AddPointStatusText = LangStrings.Format("Csv_ReadFailed", ex.Message);
            return;
        }

        var result = PointCsv.Parse(content, SourceConnections.Select(c => c.Name).ToHashSet(StringComparer.Ordinal));
        if (result.MissingColumns.Count > 0)
        {
            AddPointStatusText = LangStrings.Format("Csv_MissingColumns", string.Join(", ", result.MissingColumns));
            return;
        }

        var (fresh, duplicates) = SplitDuplicates(result.Points);
        if (!await _dialogService.ShowActionConfirmAsync(
                LangStrings.Get("Csv_Import"),
                BuildImportPreview(fresh.Count, duplicates, result.Errors),
                LangStrings.Get("Csv_ImportAction")))
        {
            return;
        }

        // 确认框等待期间可能已开始监控
        if (IsAnyRunning)
        {
            return;
        }

        var (added, _) = ImportMonitorPoints(fresh);
        AddPointStatusText = LangStrings.Format("Csv_Imported", added, duplicates, result.Errors.Count);
    }

    private bool CanImportPoints() => !IsAnyRunning;

    /// <summary>把点位并入对应连接的监控分组，重复项跳过；有新增时保存一次工程</summary>
    internal (int Added, int Skipped) ImportMonitorPoints(IReadOnlyList<ImportedPoint> points)
    {
        var added = 0;
        foreach (var connection in points.GroupBy(p => p.ConnectionName, StringComparer.Ordinal))
        {
            added += GetOrCreateGroup(connection.Key).AddPoints(connection.Select(p => p.Point));
        }

        if (added > 0)
        {
            OnGroupChanged();
        }

        return (added, points.Count - added);
    }

    private (List<ImportedPoint> Fresh, int Duplicates) SplitDuplicates(List<ImportedPoint> points)
    {
        var keys = ExportImportedPoints().Select(IdentityOf).ToHashSet();
        var fresh = points.Where(point => keys.Add(IdentityOf(point))).ToList();
        return (fresh, points.Count - fresh.Count);
    }

    private static (string, byte, ModbusFunctionCode, ushort, RegisterDataType, int?) IdentityOf(ImportedPoint imported)
        => (imported.ConnectionName, imported.Point.SlaveId, imported.Point.FunctionCode, imported.Point.Address,
            imported.Point.DataType, imported.Point.BitIndex);

    private IEnumerable<ImportedPoint> ExportImportedPoints()
        => ExportMonitorGroups().SelectMany(group => group.Points.Select(point => new ImportedPoint(group.ConnectionName, point)));

    private static string BuildImportPreview(int importable, int duplicates, List<PointCsvError> errors)
    {
        var lines = new List<string> { LangStrings.Format("Csv_Preview", importable, duplicates, errors.Count) };
        lines.AddRange(errors.Take(MaxListedErrors).Select(error => LangStrings.Format(
            "Csv_ErrorLine",
            error.Line,
            error.Value.Length == 0 ? LangStrings.Get(error.ReasonKey) : $"{LangStrings.Get(error.ReasonKey)} ({error.Value})")));
        if (errors.Count > MaxListedErrors)
        {
            lines.Add(LangStrings.Format("Csv_MoreErrors", errors.Count - MaxListedErrors));
        }

        return string.Join(Environment.NewLine, lines);
    }

    private async Task SaveCsvAsync(string fileName, IEnumerable<ImportedPoint> points, string successKey)
    {
        var english = Localizer.Current.CurrentCulture.TwoLetterISOLanguageName == "en";
        var content = PointCsv.Write(points, english);
        try
        {
            await using var stream = await _dialogService.OpenSaveFileAsync(fileName, "csv", "CSV", ["*.csv"]);
            if (stream is null)
            {
                return;
            }

            await stream.WriteAsync(content);
            AddPointStatusText = LangStrings.Get(successKey);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<PlcMonitorViewModel>().Warning(ex, "导出点位表失败");
            AddPointStatusText = LangStrings.Format("Csv_WriteFailed", ex.Message);
        }
    }

    #endregion

    #region 连接级联

    /// <summary>指定连接名下的监控点位数，供删除连接前的确认文案使用</summary>
    public int CountPointsFor(string connectionName)
        => Groups.Where(g => g.ConnectionName == connectionName).Sum(g => g.Points.Count);

    // 连接删除后分组按名查找参数会失效，且分组自带客户端会继续轮询已删除的设备，必须级联移除并先停止轮询
    private void OnConnectionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Remove)
        {
            return;
        }

        foreach (var connection in e.OldItems?.OfType<ConnectionViewModel>() ?? [])
        {
            _ = RemoveGroupsForConnectionAsync(connection.Name);
        }
    }

    private async Task RemoveGroupsForConnectionAsync(string connectionName)
    {
        var removed = Groups.Where(g => g.ConnectionName == connectionName).ToList();
        if (removed.Count == 0)
        {
            return;
        }

        // 先同步移除分组并刷新派生状态，让界面与工程保存立即一致；停止轮询在后台完成
        foreach (var group in removed)
        {
            Groups.Remove(group);
        }

        if (SelectedSourceConnection?.Name == connectionName)
        {
            SelectedSourceConnection = null;
        }

        RefreshWritePointOptions();
        ProjectChanged?.Invoke(this, EventArgs.Empty);

        foreach (var group in removed)
        {
            try
            {
                await group.StopAsync();
            }
            catch (Exception ex)
            {
                Serilog.Log.ForContext<PlcMonitorViewModel>().Warning(ex, "停止已删除连接的监控分组失败：{ConnectionName}", connectionName);
            }
        }
    }

    // 连接改名后分组、点位行与写入脚本步骤都按新名定位，否则会显示"未找到关联连接"或"点位不存在"
    private void OnConnectionRenamed(object? sender, ConnectionRenamedEventArgs e)
    {
        foreach (var group in Groups.Where(g => g.ConnectionName == e.OldName))
        {
            group.Rename(e.NewName);
        }

        foreach (var step in WriteScripts.SelectMany(script => script.Steps).OfType<MonitorWriteStepViewModel>())
        {
            if (step.Config.ConnectionName == e.OldName)
            {
                step.Config.ConnectionName = e.NewName;
            }
        }

        foreach (var script in WriteScripts)
        {
            script.RefreshSteps();
        }

        RefreshWritePointOptions();
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region 私有方法

    /// <summary>获取或创建指定连接的监控分组</summary>
    private MonitorGroupViewModel GetOrCreateGroup(string connectionName)
    {
        var group = Groups.FirstOrDefault(g => g.ConnectionName == connectionName);
        if (group is null)
        {
            group = CreateMonitorGroup(connectionName);
            SubscribeGroup(group);
            Groups.Add(group);
            // 搜索进行中新建的分组同样只显示匹配点位
            group.SetPointNameFilter(PointSearchText);
        }

        return group;
    }

    // 创建监控分组并注入临时写入所需连接参数提供器
    // 连接改名后分组名会变化，参数解析按分组当前名动态查找
    private MonitorGroupViewModel CreateMonitorGroup(string connectionName)
    {
        var group = new MonitorGroupViewModel(_factory, connectionName, OnGroupChanged);
        group.ConnectionSettingsResolver = GetConnectionSettings;
        group.IsReadOnlyResolver = name => _client.Connections.FirstOrDefault(c => c.Name == name)?.IsReadOnly ?? false;
        group.Page = this;
        group.History = _history;
        group.RequestDeletePointCommand = RequestDeletePointCommand;
        return group;
    }

    // 获取当前连接参数；连接缺失或参数无效时不执行临时写入
    private ModbusConnectionSettings? GetConnectionSettings(string connectionName)
    {
        var connection = _client.Connections.FirstOrDefault(c => c.Name == connectionName);
        return connection is not null && connection.TryBuildSettings(out var settings) ? settings : null;
    }

    /// <summary>启动单个分组：解析连接当前参数与轮询周期后交由分组启动</summary>
    private async Task<bool> StartGroupAsync(MonitorGroupViewModel group)
    {
        var connection = _client.Connections.FirstOrDefault(c => c.Name == group.ConnectionName);
        if (connection is null)
        {
            group.MarkUnreachable(LangStrings.Get("Mon_GroupMissing"));
            return false;
        }

        if (!int.TryParse(connection.PollingIntervalMs, out var interval))
        {
            group.MarkUnreachable(LangStrings.Get("Poll_InvalidParams"));
            return false;
        }

        return await group.StartAsync(connection.BuildSettings(), interval, connection.PollOptions);
    }


    /// <summary>分组运行状态变化时刷新全局启停按钮可用性</summary>
    private void SubscribeGroup(MonitorGroupViewModel group)
    {
        group.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MonitorGroupViewModel.IsRunning))
            {
                group.ReadPointOnceCommand.NotifyCanExecuteChanged();
                RefreshRunState();
            }
        };
    }

    /// <summary>监控点位或脚本变更后通知外壳保存工程</summary>
    internal void OnGroupChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>监控点位变更后清理点位已清空的分组（不再展示到筛选结果区），再刷新筛选</summary>
    private void OnMonitorPointsChanged()
    {
        foreach (var group in Groups.Where(g => g.Points.Count == 0).ToList())
        {
            Groups.Remove(group);
        }

        RefreshTagSuggestions();
        RefreshTagFilters();
    }

    /// <summary>重建标签筛选项并保持勾选状态，随后刷新过滤结果</summary>
    private void RefreshTagFilters()
    {
        var checkedNames = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet();
        TagFilters.Clear();
        foreach (var tag in EnumerateTagNames())
        {
            var item = new TagFilterItem(tag) { IsChecked = checkedNames.Contains(tag) };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TagFilterItem.IsChecked))
                {
                    ApplyMonitorFilter();
                }
            };
            TagFilters.Add(item);
        }

        ApplyMonitorFilter();
    }

    /// <summary>重建标签下拉候选（排除连接名隐藏标签，仅聚合用户标签；不保留选择态）</summary>
    private void RefreshTagSuggestions()
    {
        var connectionNames = Groups.Select(g => g.ConnectionName).ToHashSet(StringComparer.Ordinal);
        TagSuggestions.Clear();
        foreach (var tag in EnumerateTagNames().Where(t => !connectionNames.Contains(t)))
        {
            TagSuggestions.Add(tag);
        }
    }

    /// <summary>聚合全部点位的标签（含连接名标签，去重排序）</summary>
    private IEnumerable<string> EnumerateTagNames()
        => Groups
            .SelectMany(g => g.Points)
            .SelectMany(p => p.TagsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal);

    /// <summary>外部强制刷新过滤（搜索框 TextChanged 兜底路径，绕过绑定时序）</summary>
    public void RefreshMonitorFilter()
        => ApplyMonitorFilter();

    /// <summary>按勾选标签与点位名称关键字过滤展示的分组（未勾选标签时全部显示；名称不区分大小写包含匹配）</summary>
    private void ApplyMonitorFilter()
    {
        var selectedTags = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var matchAllTags = selectedTags.Count == 0;
        var keyword = PointSearchText.Trim();

        FilteredGroups.Clear();
        foreach (var group in Groups)
        {
            // 名称关键字先下发给分组过滤点位，分组自身仅按标签与匹配点位决定显隐
            group.SetPointNameFilter(keyword);
            group.IsInFilter = IsGroupVisible(group, selectedTags, matchAllTags, keyword);
            if (group.IsInFilter)
            {
                FilteredGroups.Add(group);
            }
        }

        OnPropertyChanged(nameof(TagFilterSummary));
        OnPropertyChanged(nameof(HasNoGroups));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    /// <summary>分组是否满足标签勾选与名称关键字条件</summary>
    private bool IsGroupVisible(MonitorGroupViewModel group, HashSet<string> selectedTags, bool matchAllTags, string keyword)
    {
        var matchesTag = matchAllTags || group.Points.Any(p =>
            p.TagsText
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(selectedTags.Contains));
        var matchesKeyword = keyword.Length == 0
            || group.Points.Any(p => p.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        return matchesTag && matchesKeyword;
    }

    /// <summary>刷新全局启停按钮可用性</summary>
    private void RefreshRunState()
        => IsAnyRunning = Groups.Any(g => g.IsRunning);

    /// <summary>导出监控点位配置（供工程保存）</summary>
    public List<MonitorGroupConfig> ExportMonitorGroups()
        => Groups
            .Where(g => g.Points.Count > 0)
            .Select(g => new MonitorGroupConfig
            {
                ConnectionName = g.ConnectionName,
                Points = g.Points
                    .Select(ExportPoint)
                    .ToList(),
            })
            .ToList();

    private static MonitorPointConfig ExportPoint(MonitorPointRow row)
    {
        var config = new MonitorPointConfig
        {
            Name = row.Name,
            SlaveId = row.SlaveId,
            FunctionCode = row.FunctionCode,
            Address = row.Address,
            DataType = row.DataType,
            Tags = row.UserTags.ToList(),
        };
        config.SetTransform(row.Transform);
        config.IsRecorded = row.IsRecorded;
        config.LowLimit = row.LowLimit;
        config.HighLimit = row.HighLimit;
        return config;
    }

    #endregion

    #region 一键写入脚本

    /// <summary>一键写入脚本集合（可跨连接）</summary>
    public ObservableCollection<MonitorWriteScriptViewModel> WriteScripts { get; } = [];

    /// <summary>可选点位集合（来自全部监控分组的可写点位，不受搜索过滤影响）</summary>
    public ObservableCollection<MonitorWritePointViewModel> WritePointOptions { get; } = [];

    /// <summary>当前编辑的脚本</summary>
    [ObservableProperty]
    public partial MonitorWriteScriptViewModel? SelectedWriteScript { get; set; }

    /// <summary>当前选择的点位</summary>
    [ObservableProperty]
    public partial MonitorWritePointViewModel? SelectedWritePoint { get; set; }

    /// <summary>新建脚本名称输入</summary>
    [ObservableProperty]
    public partial string NewWriteScriptName { get; set; } = string.Empty;

    /// <summary>添加点位时同步输入的写入值；选择点位后先带出行内写入值</summary>
    [ObservableProperty]
    public partial string NewWriteStepValueText { get; set; } = string.Empty;

    /// <summary>脚本操作状态提示</summary>
    [ObservableProperty]
    public partial string? WriteScriptStatusText { get; set; }

    /// <summary>是否存在脚本</summary>
    public bool HasWriteScripts => WriteScripts.Count > 0;

    /// <summary>是否已选中脚本</summary>
    public bool HasSelectedWriteScript => SelectedWriteScript is not null;

    /// <summary>是否存在可选点位</summary>
    public bool HasWritePoints => WritePointOptions.Count > 0;

    /// <summary>语言热切换后刷新点位行、下拉展示与计算文案</summary>
    protected override void OnCultureChangedCore()
    {
        foreach (var group in Groups)
        {
            group.RefreshLocalization();
        }

        foreach (var option in WritePointOptions)
        {
            option.RefreshLocalization();
        }

        OnPropertyChanged(nameof(TagFilterSummary));
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    /// <summary>写入值输入提示；线圈点位提示可接受的文本</summary>
    public string NewWriteStepValuePlaceholder => SelectedWritePoint?.Row.IsCoilWritable == true
        ? LangStrings.Get("Mon_BoolValuePlaceholder")
        : LangStrings.Get("Mon_WriteValuePlaceholder");

    partial void OnSelectedWritePointChanged(MonitorWritePointViewModel? value)
    {
        NewWriteStepValueText = value?.Row.WriteValue ?? string.Empty;
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    partial void OnSelectedWriteScriptChanged(MonitorWriteScriptViewModel? value)
    {
        OnPropertyChanged(nameof(HasWriteScripts));
        OnPropertyChanged(nameof(HasSelectedWriteScript));
    }

    /// <summary>新建脚本（名称非空且工程内唯一）</summary>
    [RelayCommand]
    private void AddWriteScript()
    {
        WriteScriptStatusText = null;
        var name = NewWriteScriptName.Trim();
        if (name.Length == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNameRequired");
            return;
        }

        if (WriteScripts.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNameExists");
            return;
        }

        var script = new MonitorWriteScriptViewModel(this, new MonitorWriteScriptConfig { Name = name });
        WriteScripts.Add(script);
        SelectedWriteScript = script;
        NewWriteScriptName = string.Empty;
        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Mon_ScriptAdded");
        OnGroupChanged();
    }

    /// <summary>删除脚本（确认后保留其引用的连接与点位不变）</summary>
    [RelayCommand]
    private async Task RemoveWriteScriptAsync(MonitorWriteScriptViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        var confirmed = await _dialogService.ShowConfirmAsync(
            LangStrings.Get("Mon_DeleteScriptTitle"),
            LangStrings.Format("Mon_DeleteScriptMessage", script.Name));
        if (!confirmed)
        {
            return;
        }

        WriteScripts.Remove(script);
        if (SelectedWriteScript == script)
        {
            SelectedWriteScript = WriteScripts.FirstOrDefault();
        }

        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Mon_ScriptRemoved");
        OnGroupChanged();
    }

    /// <summary>向当前脚本添加选中的点位；添加前校验写入值合法性</summary>
    [RelayCommand]
    private void AddWriteStep()
    {
        WriteScriptStatusText = null;
        if (SelectedWriteScript is null)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_NoScript");
            return;
        }

        if (SelectedWritePoint is null)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_NoWritePoint");
            return;
        }

        var point = SelectedWritePoint;
        var valueText = NewWriteStepValueText.Trim();
        var isValid = point.Row.IsCoilWritable
            ? RegisterPanelParse.TryParseBool(valueText, out _)
            : point.Row.Transform.TryToRaw(valueText, point.Row.DataType, out _);
        if (!isValid)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNewValueInvalid");
            return;
        }

        SelectedWriteScript.AddStep(new MonitorWriteStepConfig
        {
            ConnectionName = point.Group.ConnectionName,
            SlaveId = point.Row.SlaveId,
            FunctionCode = point.Row.FunctionCode,
            DataType = point.Row.DataType,
            Address = point.Row.Address,
            ValueText = valueText,
        });
        OnGroupChanged();
    }

    /// <summary>刷新可选点位并同步脚本步骤的失效状态（打开脚本弹框与执行前调用）</summary>
    public void RefreshWritePointOptions()
    {
        var selectedKey = SelectedWritePoint is null
            ? default((string ConnectionName, byte SlaveId, ModbusFunctionCode FunctionCode, RegisterDataType DataType, ushort Address)?)
            : GetMonitorPointKey(SelectedWritePoint);
        WritePointOptions.Clear();
        foreach (var group in Groups)
        {
            foreach (var row in group.Points.Where(p => p.IsCoilWritable || p.IsRegisterWritable))
            {
                WritePointOptions.Add(new MonitorWritePointViewModel(group, row));
            }
        }

        SelectedWritePoint = WritePointOptions.FirstOrDefault(p => GetMonitorPointKey(p) == selectedKey)
            ?? WritePointOptions.FirstOrDefault();
        OnPropertyChanged(nameof(HasWritePoints));

        // 点位可能已被删除，同步各脚本步骤的失效展示
        foreach (var script in WriteScripts)
        {
            script.RefreshSteps();
        }
    }

    /// <summary>执行脚本：先整体校验全部步骤，通过后按列表顺序写入；单步失败立即中止</summary>
    internal async Task ExecuteWriteScriptAsync(MonitorWriteScriptViewModel? script)
    {
        WriteScriptStatusText = null;
        if (script is null)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_NoScript");
            return;
        }

        if (script.Steps.Count == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNoSteps");
            return;
        }

        RefreshWritePointOptions();

        var prepared = new List<PreparedMonitorWriteStep>();
        foreach (var step in script.Steps)
        {
            var stepVm = (MonitorWriteStepViewModel)step;
            var point = FindMonitorPoint(stepVm.Config);
            var row = point?.Row;
            if (point is null || row is null)
            {
                WriteScriptStatusText = LangStrings.Format("Mon_ScriptPointMissing", stepVm.Sequence);
                return;
            }

            if (row.IsCoilWritable)
            {
                if (!RegisterPanelParse.TryParseBool(stepVm.ValueText, out var boolValue))
                {
                    WriteScriptStatusText = LangStrings.Format("Mon_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedMonitorWriteStep(stepVm.Sequence, point.Group, row, boolValue, null));
            }
            else
            {
                var valueText = stepVm.ValueText.Trim();
                if (!row.Transform.TryToRaw(valueText, row.DataType, out _))
                {
                    WriteScriptStatusText = LangStrings.Format("Mon_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedMonitorWriteStep(stepVm.Sequence, point.Group, row, null, valueText));
            }
        }

        // 任一步骤指向只读连接则整体不执行，避免写一半
        if (prepared.FirstOrDefault(static item => item.Group.IsReadOnly) is { } blocked)
        {
            WriteScriptStatusText = LangStrings.Format("Mon_ScriptReadOnly", script.Name, blocked.Group.ConnectionName);
            return;
        }

        var connections = string.Join(", ", prepared.Select(static item => item.Group.ConnectionName).Distinct());
        if (!await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Mon_RunScriptTitle"),
                LangStrings.Format("Mon_RunScriptMessage", script.Name, connections, prepared.Count)))
        {
            return;
        }

        foreach (var item in prepared)
        {
            var success = await item.Group.WritePointCoreAsync(item.Row, item.CoilState, null, item.ValueText);
            if (!success)
            {
                // 具体失败原因已由分组写入核心上移到分组头，这里提示中止位置
                WriteScriptStatusText = LangStrings.Format("Mon_ScriptPartialFailed", script.Name, item.Sequence);
                return;
            }
        }

        WriteScriptStatusText = LangStrings.Format("Mon_ScriptExecuted", script.Name, prepared.Count);
    }

    /// <summary>按连接与点位坐标定位监控点位（供脚本步骤引用；只含可写点位）</summary>
    internal MonitorWritePointViewModel? FindMonitorPoint(MonitorWriteStepConfig config)
        => WritePointOptions.FirstOrDefault(p =>
            string.Equals(p.Group.ConnectionName, config.ConnectionName, StringComparison.Ordinal)
            && p.Row.SlaveId == config.SlaveId
            && p.Row.FunctionCode == config.FunctionCode
            && p.Row.DataType == config.DataType
            && p.Row.Address == config.Address);

    private static (string ConnectionName, byte SlaveId, ModbusFunctionCode FunctionCode, RegisterDataType DataType, ushort Address) GetMonitorPointKey(
        MonitorWritePointViewModel point)
        => (point.Group.ConnectionName, point.Row.SlaveId, point.Row.FunctionCode, point.Row.DataType, point.Row.Address);

    private sealed record PreparedMonitorWriteStep(
        int Sequence,
        MonitorGroupViewModel Group,
        MonitorPointRow Row,
        bool? CoilState,
        string? ValueText);

    /// <summary>导出监控页一键写入脚本（供工程保存）</summary>
    public List<MonitorWriteScriptConfig> ExportMonitorWriteScripts()
        => WriteScripts.Select(s => s.Config).ToList();

    #endregion
}
