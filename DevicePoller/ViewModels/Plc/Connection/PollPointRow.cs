using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Modbus;
using RentADeveloper.ResXLocalization;
using DevicePoller.Models;
using DevicePoller.ViewModels.Base;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels.Plc;

/// <summary>轮询点位行：点位定义与实时轮询结果同表展示</summary>
public sealed partial class PollPointRow : ViewModelBase
{
    /// <summary>从站号（每个轮询点位独立保存）</summary>
    public byte SlaveId { get; }

    /// <summary>读取功能码（决定轮询区）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>解码数据类型</summary>
    public RegisterDataType DataType { get; }

    /// <summary>区类型显示名（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string AreaDisplay { get; set; } = string.Empty;

    /// <summary>数据类型显示名（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string TypeDisplay { get; set; } = string.Empty;

    /// <summary>轮询值</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    /// <summary>最近一轮读取是否失败（驱动值列红色失败文案）</summary>
    [ObservableProperty]
    public partial bool IsValueFailed { get; set; }

    /// <summary>寄存器十六进制（由解码值反推）</summary>
    [ObservableProperty]
    public partial string Hex { get; set; } = string.Empty;

    /// <summary>最近成功更新时间</summary>
    [ObservableProperty]
    public partial string LastUpdate { get; set; } = "-";

    /// <summary>最近一次读取失败原因（成功后清空）</summary>
    [ObservableProperty]
    public partial string? Error { get; set; }

    public PollPointRow(byte slaveId, ModbusFunctionCode functionCode, ushort address, RegisterDataType dataType)
    {
        SlaveId = slaveId;
        FunctionCode = functionCode;
        Address = address;
        // 位区固定 Bool；寄存器区的 Bool 为历史无效组合时回退 Int16，确保轮询与点位参数一致
        DataType = functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
            ? RegisterDataType.Bool
            : dataType == RegisterDataType.Bool ? RegisterDataType.Int16 : dataType;
        RefreshLocalization();
    }

    /// <summary>应用成功读取结果（UI 线程调用）</summary>
    public void Update(RegisterRow result, string timestamp)
    {
        Value = result.Value;
        Hex = result.Hex;
        LastUpdate = timestamp;
        Error = null;
        IsValueFailed = false;
    }

    /// <summary>标记读取失败（UI 线程调用）</summary>
    public void MarkError(string message)
    {
        Value = Localizer.Current.Get(StringsKeys.Mon_ReadFailed);
        IsValueFailed = true;
        Error = message;
    }

    /// <summary>语言热切换后重算行内持久展示文案</summary>
    public void RefreshLocalization()
    {
        AreaDisplay = GetAreaDisplay(FunctionCode);
        TypeDisplay = FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
            ? Localizer.Current.Get(StringsKeys.DT_Bool)
            : Localizer.Current.Get(new ResourceKey("DT_" + DataType, StringsKeys.ResourceManager));
        if (IsValueFailed)
        {
            Value = Localizer.Current.Get(StringsKeys.Mon_ReadFailed);
        }
    }

    public static string GetAreaDisplay(ModbusFunctionCode code) => code switch
    {
        ModbusFunctionCode.ReadCoils => Localizer.Current.Get(StringsKeys.Poll_TabCoils),
        ModbusFunctionCode.ReadDiscreteInputs => Localizer.Current.Get(StringsKeys.Poll_TabDiscrete),
        ModbusFunctionCode.ReadInputRegisters => Localizer.Current.Get(StringsKeys.Poll_TabInput),
        _ => Localizer.Current.Get(StringsKeys.Poll_TabHolding),
    };
}
