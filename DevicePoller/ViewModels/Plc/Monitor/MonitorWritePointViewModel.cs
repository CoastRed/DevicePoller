using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>一键写入点位选择项：包装监控分组与点位行</summary>
public sealed class MonitorWritePointViewModel : ViewModelBase
{
    public MonitorWritePointViewModel(MonitorGroupViewModel group, MonitorPointRow row)
    {
        Group = group;
        Row = row;
    }

    /// <summary>目标分组（提供连接名与写入链路）</summary>
    public MonitorGroupViewModel Group { get; }

    /// <summary>目标监控点位行</summary>
    public MonitorPointRow Row { get; }

    /// <summary>语言热切换后刷新下拉显示文本</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PointName));
        OnPropertyChanged(nameof(Display));
    }
    /// <summary>点位名称；未命名时显示占位</summary>    /// <summary>点位名称；未命名时显示占位</summary>
    public string PointName => string.IsNullOrWhiteSpace(Row.Name)
        ? LangStrings.Get("Mon_PointUnnamed")
        : Row.Name;

    /// <summary>下拉显示文本；PLC 连接名放最前，便于按连接查找点位</summary>
    public string Display => string.Join(" / ",
    [
        Group.ConnectionName,
        PointName,
        LangStrings.Format("Mon_SlaveUnit", Row.SlaveId),
        LangStrings.Get("FC_" + Row.FunctionCode),
        Row.Address.ToString(),
        Row.TypeDisplay,
    ]);
}
