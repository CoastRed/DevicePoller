using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>趋势曲线的可选点位：勾选后占用一个颜色槽位</summary>
public sealed partial class TrendPointItem(MonitorPointRow row) : ViewModelBase
{
    public MonitorPointRow Row { get; } = row;

    public string Name => string.IsNullOrWhiteSpace(Row.Name)
        ? $"{Row.OwnerConnectionName} / {Row.AreaDisplay} {Row.Address}"
        : $"{Row.OwnerConnectionName} / {Row.Name}";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>曲线颜色；未选中时透明</summary>
    [ObservableProperty]
    public partial IBrush Brush { get; set; } = Brushes.Transparent;

    /// <summary>游标处或最新的数值</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; } = string.Empty;
}
