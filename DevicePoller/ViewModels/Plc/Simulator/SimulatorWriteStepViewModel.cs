using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>一键写入步骤：展示并编辑一个点位的写入值</summary>
public sealed partial class SimulatorWriteStepViewModel : WriteStepViewModelBase
{
    #region 字段与构造

    private readonly SimulatorWriteScriptViewModel _owner;

    internal SimulatorWriteStepViewModel(SimulatorWriteScriptViewModel owner, SimulatorWriteStepConfig config) : base(owner)
    {
        _owner = owner;
        Config = config;
        ValueText = config.ValueText;
    }

    internal SimulatorWriteStepConfig Config { get; }

    /// <summary>写入值文本；线圈点位支持 0/1/True/False</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    partial void OnValueTextChanged(string value) => OnValueChangedCore(value);

    /// <summary>目标虚拟 PLC 名称</summary>
    public string ServerName => Config.ServerName;

    /// <summary>目标从站号</summary>
    public byte SlaveId => Config.SlaveId;

    /// <summary>目标区类型显示名</summary>
    public string AreaDisplay => LangStrings.Get("FC_" + Config.FunctionCode);

    /// <summary>目标地址</summary>
    public ushort Address => Config.Address;

    /// <summary>目标数据类型简称</summary>
    public string TypeDisplay => RegisterDataTypeInfo.ShortName(Config.DataType);

    protected override string MissingPointText => LangStrings.Get("Sim_PointMissing");

    /// <summary>值文本变更写回工程配置</summary>
    protected override void OnValueChangedCore(string value) => Config.ValueText = value;

    /// <summary>解析步骤引用的点位名称</summary>
    protected override string? ResolvePointName() => _owner.FindPoint(Config)?.PointName;

    #endregion
}
