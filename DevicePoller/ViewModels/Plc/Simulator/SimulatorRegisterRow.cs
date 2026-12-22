using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Modbus;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>寄存器/线圈数据行：持久化点位的类型化视图（按字序+类型解码显示、可编辑）</summary>
public sealed partial class SimulatorRegisterRow : ViewModelBase
{
    private readonly VirtualPlcViewModel _owner;
    private bool _suppressChanged;

    /// <summary>从站号</summary>
    public byte SlaveId { get; }

    /// <summary>区类型（四个读功能码之一）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>数据类型（决定解码方式与占用寄存器数）</summary>
    public RegisterDataType DataType { get; }

    /// <summary>类型简称（bool/short/ushort/int/uint/long/ulong/float/double）</summary>
    public string TypeDisplay => RegisterDataTypeInfo.ShortName(DataType);

    /// <summary>元素首地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>点位名称（未命名为空；编辑提交后同步配置）</summary>
    [ObservableProperty]
    public partial string PointName { get; set; }

    /// <summary>是否为位区（线圈/离散输入，布尔编辑）</summary>
    public bool IsBit => FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;

    /// <summary>布尔值（位区行使用）</summary>
    [ObservableProperty]
    public partial bool BoolValue { get; set; }

    /// <summary>解码值文本（寄存器行使用，按类型格式）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    /// <summary>打开本点位脚本配置（由所属虚拟 PLC 注入打开逻辑）</summary>
    public RelayCommand OpenScriptCommand { get; }

    /// <summary>删除本数据点位命令（由所属虚拟 PLC 注入删除逻辑）</summary>
    public RelayCommand RemoveCommand { get; }

    public SimulatorRegisterRow(
        VirtualPlcViewModel owner,
        byte slaveId,
        ModbusFunctionCode functionCode,
        RegisterDataType dataType,
        ushort address,
        string pointName,
        bool boolValue,
        string valueText,
        Action remove,
        Action openScript)
    {
        _owner = owner;
        OpenScriptCommand = new RelayCommand(openScript);
        RemoveCommand = new RelayCommand(remove);
        SlaveId = slaveId;
        FunctionCode = functionCode;
        DataType = dataType;
        Address = address;
        _suppressChanged = true;
        PointName = pointName;
        BoolValue = boolValue;
        ValueText = valueText;
        _suppressChanged = false;
    }

    partial void OnBoolValueChanged(bool value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyBitValue(this, value);
        }
    }

    partial void OnPointNameChanged(string value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!string.Equals(value, trimmed, StringComparison.Ordinal))
        {
            _suppressChanged = true;
            PointName = trimmed;
            _suppressChanged = false;
        }

        if (!_suppressChanged)
        {
            _owner.ApplyPointName(this, PointName);
        }
    }

    partial void OnValueTextChanged(string value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyTypedValue(this, value);
        }
    }

    /// <summary>外部（主站写入/重建）更新显示，不触发写回</summary>
    public void SetValues(bool boolValue, string valueText)
    {
        _suppressChanged = true;
        BoolValue = boolValue;
        ValueText = valueText;
        _suppressChanged = false;
    }
}
