using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using System.Collections.ObjectModel;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>点位脚本弹框编辑器：长期随机脚本与触发式同步流程的临时草稿</summary>
public sealed partial class PointScriptEditorViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly PlcSimulatorViewModel _page;
    private readonly VirtualPlcViewModel _plc;
    private readonly SimulatorRegisterRow _row;
    private readonly SimulatedPointConfig _pointConfig;

    public PointScriptEditorViewModel(
        PlcSimulatorViewModel page,
        VirtualPlcViewModel plc,
        SimulatorRegisterRow row,
        SimulatedPointConfig pointConfig,
        Action close)
    {
        _page = page;
        _plc = plc;
        _row = row;
        _pointConfig = pointConfig;
        Close = close;
        foreach (var candidate in plc.Rows)
        {
            TargetOptions.Add(new SimulatorWritePointViewModel(plc, candidate));
        }

        Load(pointConfig.Script ?? new SimulatedPointScriptConfig());
    }

    private Action Close { get; }

    #endregion

    #region 编辑器属性

    /// <summary>目标点位选项（仅同一虚拟 PLC）</summary>
    public ObservableCollection<SimulatorWritePointViewModel> TargetOptions { get; } = [];

    /// <summary>触发式同步流程草稿集合</summary>
    public ObservableCollection<PointScriptTriggerEditorViewModel> TriggerScripts { get; } = [];

    /// <summary>是否有触发流程</summary>
    public bool HasTriggerScripts => TriggerScripts.Count > 0;

    /// <summary>源点位显示名</summary>
    public string SourceDisplay => string.IsNullOrWhiteSpace(_row.PointName)
        ? LangStrings.Get("Sim_PointUnnamed")
        : _row.PointName;

    /// <summary>源点位完整标识（名称 / PLC / 从站 / 区 / 地址 / 类型）</summary>
    public string SourceDetail => string.Join(" / ",
    [
        SourceDisplay,
        _plc.Name,
        LangStrings.Format("Sim_SlaveUnit", _row.SlaveId),
        LangStrings.Get("FC_" + _row.FunctionCode),
        _row.Address.ToString(),
        _row.TypeDisplay,
    ]);

    /// <summary>语言热切换后刷新草稿展示与下拉选项</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(SourceDisplay));
        OnPropertyChanged(nameof(SourceDetail));
        OnPropertyChanged(nameof(RandomModeOptions));
        foreach (var option in TargetOptions)
        {
            option.RefreshLocalization();
        }

        foreach (var trigger in TriggerScripts)
        {
            trigger.RefreshLocalization();
        }
    }

    /// <summary>源点位是否为 Bool 类型</summary>
    public bool IsBoolSource => _row.IsBit;

    /// <summary>是否显示数值随机区间</summary>
    public bool ShowNumericRandom => !IsBoolSource;

    /// <summary>是否显示 Bool 随机概率</summary>
    public bool ShowBoolProbability => IsBoolSource;

    /// <summary>随机变化开关</summary>
    [ObservableProperty]
    public partial bool RandomEnabled { get; set; }

    /// <summary>随机模式选项（随语言热切换重建）</summary>
    public IReadOnlyList<string> RandomModeOptions =>
    [
        LangStrings.Get("Sim_RandomRange"),
        LangStrings.Get("Sim_RandomValues"),
    ];

    /// <summary>随机模式下拉索引（0 范围形，1 给定值）</summary>
    [ObservableProperty]
    public partial int RandomModeIndex { get; set; }

    /// <summary>是否为范围形随机</summary>
    public bool IsRangeRandom => RandomModeIndex == 0;

    /// <summary>是否为给定值随机</summary>
    public bool IsValuesRandom => RandomModeIndex == 1;

    /// <summary>随机变化间隔文本（毫秒）</summary>
    [ObservableProperty]
    public partial string RandomIntervalText { get; set; } = "1000";

    /// <summary>给定值随机信息文本</summary>
    [ObservableProperty]
    public partial string RandomGivenValuesText { get; set; } = "0";

    /// <summary>数值随机最小值文本</summary>
    [ObservableProperty]
    public partial string RandomMinText { get; set; } = "0";

    /// <summary>数值随机最大值文本</summary>
    [ObservableProperty]
    public partial string RandomMaxText { get; set; } = "100";

    /// <summary>Bool True 概率文本</summary>
    [ObservableProperty]
    public partial string RandomTrueProbabilityText { get; set; } = "50";

    /// <summary>保存/取消操作的状态提示</summary>
    [ObservableProperty]
    public partial string? StatusText { get; set; }

    partial void OnRandomEnabledChanged(bool value)
        => OnPropertyChanged(nameof(ShowNumericRandom));

    partial void OnRandomModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsRangeRandom));
        OnPropertyChanged(nameof(IsValuesRandom));
    }

    #endregion

    #region 命令与草稿转换

    /// <summary>新增触发式同步流程</summary>
    [RelayCommand]
    private void AddTrigger()
    {
        PointScriptTriggerEditorViewModel? trigger = null;
        trigger = new PointScriptTriggerEditorViewModel(
            TargetOptions,
            _row.DataType,
            () =>
            {
                var index = TriggerScripts.IndexOf(trigger!);
                if (index >= 0)
                {
                    TriggerScripts.RemoveAt(index);
                    OnPropertyChanged(nameof(HasTriggerScripts));
                }
            })
        {
            ConditionValueText = IsBoolSource ? "1" : "0",
        };
        TriggerScripts.Add(trigger);
        OnPropertyChanged(nameof(HasTriggerScripts));
    }

    /// <summary>校验并保存草稿；成功后关闭弹框</summary>
    [RelayCommand]
    private void Save()
    {
        StatusText = null;
        var script = BuildScript(out var error);
        if (!string.IsNullOrEmpty(error))
        {
            StatusText = error;
            return;
        }

        _page.ApplyPointScript(_plc, _pointConfig, script);
        Close();
    }

    /// <summary>取消编辑并关闭弹框</summary>
    [RelayCommand]
    private void Cancel() => Close();

    private SimulatedPointScriptConfig? BuildScript(out string error)
    {
        error = string.Empty;
        var hasRandom = false;
        var result = new SimulatedPointScriptConfig();

        if (RandomEnabled)
        {
            if (!TryParseInt(RandomIntervalText, 100, 3600000, out var interval))
            {
                error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                return null;
            }

            var random = new SimulatorRandomChangeConfig
            {
                Enabled = true,
                Mode = RandomModeIndex == 1
                    ? SimulatorRandomChangeMode.Values
                    : SimulatorRandomChangeMode.Range,
                IntervalMilliseconds = interval,
                GivenValuesText = RandomGivenValuesText.Trim(),
            };
            if (RandomModeIndex == 1)
            {
                if (!TryParseTypedValues(RandomGivenValuesText, _row.DataType, out var givenValues) || givenValues.Count == 0)
                {
                    error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                    return null;
                }
            }
            else if (IsBoolSource)
            {
                if (!TryParseInt(RandomTrueProbabilityText, 0, 100, out var probability))
                {
                    error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                    return null;
                }

                random.TrueProbabilityPercent = probability;
            }
            else
            {
                if (!TryParseTyped(RandomMinText, _row.DataType, out var min)
                    || !TryParseTyped(RandomMaxText, _row.DataType, out var max)
                    || min > max)
                {
                    error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                    return null;
                }

                random.MinValueText = RandomMinText.Trim();
                random.MaxValueText = RandomMaxText.Trim();
            }

            result.RandomChange = random;
            hasRandom = true;
        }

        var namedTriggers = TriggerScripts
            .Select(trigger => trigger.NameText.Trim())
            .Where(name => name.Length > 0)
            .ToList();
        var duplicateName = namedTriggers
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateName is not null)
        {
            error = LangStrings.Get("Sim_PointScriptNameDuplicate");
            return null;
        }

        foreach (var draft in TriggerScripts)
        {
            var savedTrigger = draft.Build(_row.DataType, out var triggerError);
            if (!string.IsNullOrEmpty(triggerError))
            {
                error = triggerError;
                return null;
            }

            result.TriggerScripts.Add(savedTrigger);
        }

        var usedNames = result.TriggerScripts
            .Select(trigger => trigger.Name)
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unnamedIndex = 1;
        foreach (var trigger in result.TriggerScripts.Where(trigger => trigger.Name.Length == 0))
        {
            string generatedName;
            do
            {
                generatedName = $"{LangStrings.Get("Sim_PointUnnamed")}{unnamedIndex}";
                unnamedIndex++;
            }
            while (!usedNames.Add(generatedName));

            trigger.Name = generatedName;
        }

        return hasRandom || result.TriggerScripts.Count > 0 ? result : null;
    }

    private void Load(SimulatedPointScriptConfig script)
    {
        var random = script.RandomChange;
        RandomEnabled = random?.Enabled == true;
        RandomModeIndex = random?.Mode == SimulatorRandomChangeMode.Values ? 1 : 0;
        RandomGivenValuesText = random?.GivenValuesText ?? "0";
        RandomIntervalText = random?.IntervalMilliseconds.ToString() ?? "1000";
        RandomMinText = random?.MinValueText ?? "0";
        RandomMaxText = random?.MaxValueText ?? "100";
        RandomTrueProbabilityText = random?.TrueProbabilityPercent.ToString() ?? "50";
        foreach (var triggerConfig in script.TriggerScripts)
        {
            PointScriptTriggerEditorViewModel? trigger = null;
            trigger = new PointScriptTriggerEditorViewModel(
                TargetOptions,
                _row.DataType,
                () =>
                {
                    var index = TriggerScripts.IndexOf(trigger!);
                    if (index >= 0)
                    {
                        TriggerScripts.RemoveAt(index);
                        OnPropertyChanged(nameof(HasTriggerScripts));
                    }
                },
                triggerConfig);
            TriggerScripts.Add(trigger);
        }

        OnPropertyChanged(nameof(HasTriggerScripts));
    }

    private static bool TryParseInt(string? text, int min, int max, out int value)
        => int.TryParse(text?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value)
           && value >= min
           && value <= max;

    private static bool TryParseTypedValues(string? text, RegisterDataType type, out List<decimal> values)
    {
        values = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (var item in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseTyped(item, type, out var value))
            {
                values = [];
                return false;
            }

            values.Add(value);
        }

        return values.Count > 0;
    }

    private static bool TryParseTyped(string? text, RegisterDataType type, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text) || SimulatorTypedValue.Encode(text, RegisterWordOrder.ABCD, type) is null)
        {
            return false;
        }

        try
        {
            value = type switch
            {
                RegisterDataType.Int16 => short.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt16 => ushort.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int32 => int.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt32 => uint.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int64 => long.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt64 => ulong.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                _ => decimal.Parse(text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture),
            };
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    #endregion
}
