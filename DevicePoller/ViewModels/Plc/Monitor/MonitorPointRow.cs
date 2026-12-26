using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.History;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Localization;
using DevicePoller.Models;
using DevicePoller.ViewModels.Base;
using System.Globalization;

namespace DevicePoller.ViewModels.Plc;

/// <summary>监控点位行：点位定义、标签、实时值与行内写入同表展示</summary>
public sealed partial class MonitorPointRow : ViewModelBase
{
    private readonly List<string> _userTags = [];
    private bool _isNormalizingTags;

    // 最近一次读取结果，换算配置变化后据此重新格式化
    private PointValue? _lastRead;

    /// <summary>所属连接名（作为首个标签展示，不可删除）；连接改名后由分组同步</summary>
    public string OwnerConnectionName { get; private set; }

    /// <summary>点位名称（行内可编辑，可为空）</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>从站号（点位属性，添加时确定）</summary>
    public byte SlaveId { get; }

    /// <summary>读取功能码（决定监控区与写入区）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>解码数据类型</summary>
    public RegisterDataType DataType { get; }

    /// <summary>区类型显示名（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string AreaDisplay { get; set; } = string.Empty;

    /// <summary>数据类型简称（构造时固定，如 short/int；位点位显示位号）</summary>
    public string TypeDisplay { get; }

    /// <summary>读取坐标（合并读取与解码用）</summary>
    internal PollPointSpec Spec => new(SlaveId, FunctionCode, Address, DataType);

    /// <summary>行内写入命令（由所属分组注入，寄存器区使用）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCommand { get; set; }

    /// <summary>线圈行快捷写 True 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCoilTrueCommand { get; set; }

    /// <summary>线圈行快捷写 False 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCoilFalseCommand { get; set; }

    /// <summary>寄存器行快捷写 1 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteRegisterOneCommand { get; set; }

    /// <summary>寄存器行快捷写 0 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteRegisterZeroCommand { get; set; }

    /// <summary>是否为可写线圈行（显示 True/False 快捷写入）</summary>
    public bool IsCoilWritable => FunctionCode == ModbusFunctionCode.ReadCoils;

    /// <summary>是否为可写寄存器行（保持寄存器区，显示写值输入）；位点位只读</summary>
    public bool IsRegisterWritable => FunctionCode == ModbusFunctionCode.ReadHoldingRegisters && Transform.BitIndex is null;

    /// <summary>快捷写 0 / 1 写的是原始值，有换算时隐藏以免误解</summary>
    public bool CanQuickWrite => IsRegisterWritable && !Transform.HasScaling;

    /// <summary>倍率、偏移、单位、小数位只对按整值解析的寄存器点位有意义</summary>
    public bool IsScalable
        => FunctionCode is ModbusFunctionCode.ReadHoldingRegisters or ModbusFunctionCode.ReadInputRegisters
           && Transform.BitIndex is null;

    /// <summary>行内读取一次命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? ReadOnceCommand { get; set; }

    /// <summary>行内删除命令（由所属分组注入）</summary>
    public IRelayCommand<MonitorPointRow?>? DeleteCommand { get; set; }

    /// <summary>带确认的删除命令（由所属分组注入，移动端详情页使用；桌面按钮仍绑 DeleteCommand 直接删除）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? RequestDeleteCommand { get; set; }

    /// <summary>所属分组（创建时注入；移动端详情页据此判断运行状态）</summary>
    public MonitorGroupViewModel? Owner { get; internal set; }

    /// <summary>当前设备是否支持录制（由所属分组注入）</summary>
    public bool CanRecord { get; init; }

    /// <summary>监控运行时是否录制</summary>
    [ObservableProperty]
    public partial bool IsRecorded { get; set; }

    /// <summary>下限（工程值）</summary>
    public decimal? LowLimit { get; private set; }

    /// <summary>上限（工程值）</summary>
    public decimal? HighLimit { get; private set; }

    /// <summary>当前值超出上下限（行高亮）；读取失败时保持上一次的判定</summary>
    [ObservableProperty]
    public partial bool IsOverLimit { get; set; }

    /// <summary>应用换算配置命令（由所属页面经分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? ApplyTransformCommand { get; set; }

    /// <summary>标签变更后请求保存工程（由所属分组注入）</summary>
    public Action? SaveRequested { get; set; }

    /// <summary>监控值（未读取时为空；读取失败显示失败文案）</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    /// <summary>最近一轮读取是否失败（切换值列正常值/失败文案）</summary>
    [ObservableProperty]
    public partial bool IsValueFailed { get; set; }

    /// <summary>行内写入值输入（单值）</summary>
    [ObservableProperty]
    public partial string WriteValue { get; set; } = "0";

/// <summary>标签文本（逗号分隔；首个为连接名标签，编辑时自动保留）</summary>
    [ObservableProperty]
    public partial string TagsText { get; set; } = string.Empty;

    /// <summary>当前生效的换算配置</summary>
    public PointValueTransform Transform { get; private set; }

    /// <summary>未换算的原始值文本</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RawValueHint))]
    public partial string RawValue { get; set; } = string.Empty;

    /// <summary>原始值提示；未做换算时为 null（不显示）</summary>
    public string? RawValueHint
        => Transform.IsIdentity || RawValue.Length == 0 ? null : LangStrings.Format("Mon_RawValue", RawValue);

    #region 换算配置草稿

    [ObservableProperty]
    public partial string ScaleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OffsetText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UnitText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DecimalsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EnumMapText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsRecordedDraft { get; set; }

    [ObservableProperty]
    public partial string LowLimitText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HighLimitText { get; set; } = string.Empty;

    /// <summary>草稿校验失败原因（通过为 null）</summary>
    [ObservableProperty]
    public partial string? TransformError { get; set; }

    /// <summary>打开编辑区时用生效配置重置草稿</summary>
    [RelayCommand]
    internal void BeginTransformEdit()
    {
        ScaleText = Transform.Scale.ToString(CultureInfo.InvariantCulture);
        OffsetText = Transform.Offset.ToString(CultureInfo.InvariantCulture);
        UnitText = Transform.Unit;
        DecimalsText = Transform.Decimals?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        EnumMapText = Transform.EnumMap;
        IsRecordedDraft = IsRecorded;
        LowLimitText = LowLimit?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        HighLimitText = HighLimit?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        TransformError = null;
    }

    /// <summary>解析草稿；位号是点位身份的一部分，不随编辑改变</summary>
    internal bool TryReadTransformDraft(out PointValueTransform transform, out string errorKey)
    {
        if (!PointValueTransform.TryParse(
                ScaleText, OffsetText, UnitText, DecimalsText,
                Transform.BitIndex?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                EnumMapText, out transform, out errorKey))
        {
            return false;
        }

        transform = transform.Normalize(FunctionCode, DataType);
        return true;
    }

    /// <summary>解析上下限草稿；不适用的点位一律视为未设置</summary>
    internal bool TryReadLimitDraft(out decimal? low, out decimal? high, out string errorKey)
    {
        low = high = null;
        errorKey = string.Empty;
        if (!IsScalable)
        {
            return true;
        }

        if (!TryParseLimit(LowLimitText, out low) || !TryParseLimit(HighLimitText, out high))
        {
            errorKey = "Val_Limit";
        }
        else if (low > high)
        {
            errorKey = "Val_LimitOrder";
        }

        return errorKey.Length == 0;
    }

    /// <summary>应用点位设置：按新配置重显当前值并重新判定超限；有变化才请求保存</summary>
    internal void ApplySettings(PointValueTransform transform, bool isRecorded, decimal? low, decimal? high)
    {
        var changed = transform != Transform || isRecorded != IsRecorded || low != LowLimit || high != HighLimit;
        if (!changed)
        {
            return;
        }

        IsRecorded = isRecorded;
        SetLimits(low, high);
        if (transform != Transform)
        {
            Transform = transform;
            OnPropertyChanged(nameof(Transform));
            OnPropertyChanged(nameof(CanQuickWrite));
            OnPropertyChanged(nameof(RawValueHint));
        }

        ApplyLastRead();
        SaveRequested?.Invoke();
    }

    /// <summary>设置上下限（工程加载与导入用）</summary>
    internal void SetLimits(decimal? low, decimal? high)
    {
        LowLimit = IsScalable ? low : null;
        HighLimit = IsScalable ? high : null;
        if (LowLimit is null && HighLimit is null)
        {
            IsOverLimit = false;
        }
    }

    #endregion

    public MonitorPointRow(
        string ownerConnectionName,
        byte slaveId,
        string name,
        ModbusFunctionCode functionCode,
        ushort address,
        RegisterDataType dataType,
        IEnumerable<string>? userTags = null,
        PointValueTransform? transform = null)
    {
        Transform = (transform ?? PointValueTransform.Identity).Normalize(functionCode, dataType);
        OwnerConnectionName = ownerConnectionName;
        SlaveId = slaveId;
        Name = name;
        FunctionCode = functionCode;
        Address = address;
        DataType = dataType;
        RefreshLocalization();
        TypeDisplay = Transform.BitIndex is { } bit ? $"bit{bit}" : RegisterDataTypeInfo.ShortName(dataType);
        if (userTags is not null)
        {
            _userTags.AddRange(userTags
                .Where(t => !string.IsNullOrWhiteSpace(t) && t != ownerConnectionName)
                .Distinct());
        }

        TagsText = FormatTags();
    }

    /// <summary>用户标签快照（不含连接名标签，供工程导出）</summary>
    public IReadOnlyList<string> UserTags
        => _userTags.ToArray();

    /// <summary>所属连接改名后同步归属名</summary>
    internal void RenameOwner(string connectionName) => OwnerConnectionName = connectionName;

    /// <summary>应用成功读取结果（UI 线程调用）</summary>
    public void Update(string value)
    {
        Value = value;
        IsValueFailed = false;
    }

    /// <summary>应用成功读取结果并按换算配置显示（UI 线程调用）</summary>
    public void Update(PointValue value)
    {
        _lastRead = value;
        ApplyLastRead();
        TrendBuffer?.Add(DateTime.Now, Convert.ToDouble(Transform.ToHistoryValue(DataType, value), CultureInfo.InvariantCulture));
    }

    /// <summary>实时曲线缓冲；仅在该点位被选入趋势曲线时存在</summary>
    internal TrendBuffer? TrendBuffer { get; set; }

    /// <summary>标记本轮读取失败（UI 线程调用）</summary>
    public void MarkReadFailed()
    {
        _lastRead = null;
        TrendBuffer?.Add(DateTime.Now, double.NaN);
        RawValue = string.Empty;
        Value = LangStrings.Get("Mon_ReadFailed");
        IsValueFailed = true;
    }

    private void ApplyLastRead()
    {
        if (_lastRead is null)
        {
            return;
        }

        var raw = RegisterRowFormat.From(Spec, _lastRead).Value;
        RawValue = raw;
        Update(Transform.IsIdentity ? raw : Transform.Format(DataType, _lastRead, raw));
        CheckLimits(_lastRead);
    }

    // 只在越限与恢复的瞬间各记一次日志
    private void CheckLimits(PointValue read)
    {
        if (LowLimit is null && HighLimit is null)
        {
            return;
        }

        var value = Convert.ToDouble(Transform.ToHistoryValue(DataType, read), CultureInfo.InvariantCulture);
        var over = value < (double?)LowLimit || value > (double?)HighLimit;
        if (over == IsOverLimit)
        {
            return;
        }

        IsOverLimit = over;
        var logger = Serilog.Log.ForContext<MonitorPointRow>();
        if (over)
        {
            logger.Warning("点位超限 连接={Connection} 点位={Name} 从站={SlaveId} 地址={Address} 值={Value} 下限={Low} 上限={High}",
                OwnerConnectionName, Name, SlaveId, Address, value, LowLimit, HighLimit);
        }
        else
        {
            logger.Information("点位恢复正常 连接={Connection} 点位={Name} 从站={SlaveId} 地址={Address} 值={Value}",
                OwnerConnectionName, Name, SlaveId, Address, value);
        }
    }

    private static bool TryParseLimit(string text, out decimal? limit)
    {
        limit = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        limit = parsed;
        return true;
    }

    /// <summary>语言热切换后刷新区名与读取失败文案</summary>
    public void RefreshLocalization()
    {
        AreaDisplay = PollPointRow.GetAreaDisplay(FunctionCode);
        if (IsValueFailed)
        {
            Value = LangStrings.Get("Mon_ReadFailed");
        }

        OnPropertyChanged(nameof(RawValueHint));
    }

    /// <summary>名称修改后请求保存工程（由所属分组注入）</summary>
    partial void OnNameChanged(string value)
        => SaveRequested?.Invoke();

    partial void OnTagsTextChanged(string value)
    {
        if (_isNormalizingTags)
        {
            return;
        }

        // 连接归属由分组展示，文本中剔除同名输入，只保留用户标签
        _userTags.Clear();
        _userTags.AddRange(value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != OwnerConnectionName)
            .Distinct());
        var formatted = FormatTags();
        if (formatted != value)
        {
            _isNormalizingTags = true;
            TagsText = formatted;
            _isNormalizingTags = false;
        }

        SaveRequested?.Invoke();
    }

    private string FormatTags()
        => string.Join(",", _userTags);
}
