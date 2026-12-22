using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>一键写入点位选项：汇总页面内已配置的类型化数据行供脚本选择</summary>
public sealed class SimulatorWritePointViewModel : ViewModelBase
{
    public SimulatorWritePointViewModel(VirtualPlcViewModel plc, SimulatorRegisterRow row)
    {
        Plc = plc;
        Row = row;
    }

    /// <summary>目标虚拟 PLC</summary>
    public VirtualPlcViewModel Plc { get; }

    /// <summary>目标类型化数据行</summary>
    public SimulatorRegisterRow Row { get; }

    /// <summary>点位名称；未命名时显示“未命名”</summary>
    public string PointName => string.IsNullOrWhiteSpace(Row.PointName)
        ? LangStrings.Get("Sim_PointUnnamed")
        : Row.PointName;

    /// <summary>语言热切换后刷新下拉显示文本</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PointName));
        OnPropertyChanged(nameof(Display));
    }

    /// <summary>下拉显示文本；点位名称放最前，便于按名称查找</summary>
    public string Display => string.Join(" / ",
    [
        PointName,
        Plc.Name,
        LangStrings.Format("Sim_SlaveUnit", Row.SlaveId),
        LangStrings.Get("FC_" + Row.FunctionCode),
        Row.Address.ToString(),
        Row.TypeDisplay,
    ]);
}
