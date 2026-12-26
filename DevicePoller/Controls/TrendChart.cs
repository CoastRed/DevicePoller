using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using DevicePoller.Core.History;
using ScottPlot.Avalonia;
using ScottPlot.Plottables;

namespace DevicePoller.Controls;

/// <summary>图上的一条曲线</summary>
public sealed record TrendLine(Color Color, TrendData Data);

/// <summary>趋势曲线图：封装 ScottPlot。默认随数据自适应范围，用户拖动或滚轮缩放后保持其视图并通知宿主</summary>
public sealed class TrendChart : AvaPlot
{
    #region 属性与事件

    public static readonly StyledProperty<IReadOnlyList<TrendLine>?> LinesProperty =
        AvaloniaProperty.Register<TrendChart, IReadOnlyList<TrendLine>?>(nameof(Lines));

    public static readonly StyledProperty<bool> AutoFitProperty =
        AvaloniaProperty.Register<TrendChart, bool>(nameof(AutoFit), true);

    private VerticalLine? _cursor;

    public TrendChart()
    {
        // 该调用会重建横轴并重置范围，只能做一次，否则用户缩放会在刷新时丢失
        Plot.Axes.DateTimeTicksBottom();
        // 库自带的右键菜单只有英文，双击会显示性能浮层，均不需要
        Menu?.Clear();
        UserInputProcessor.DoubleLeftClickBenchmark(false);
        AddHandler(PointerWheelChangedEvent, (_, _) => OnUserZoom(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerPressedEvent, (_, _) => OnUserZoom(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnCursorMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        ActualThemeVariantChanged += (_, _) => Redraw();
    }

    public IReadOnlyList<TrendLine>? Lines
    {
        get => GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    /// <summary>刷新数据时是否重设坐标范围</summary>
    public bool AutoFit
    {
        get => GetValue(AutoFitProperty);
        set => SetValue(AutoFitProperty, value);
    }

    /// <summary>游标移动到的时间</summary>
    public event Action<DateTime>? CursorMoved;

    /// <summary>用户开始手动缩放或平移</summary>
    public event Action? UserZoomed;

    // 沿用库控件的样式与模板查找
    protected override Type StyleKeyOverride => typeof(AvaPlot);

    #endregion

    #region 绘制与交互

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LinesProperty || (change.Property == AutoFitProperty && AutoFit))
        {
            Redraw();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Redraw();
    }

    private void Redraw()
    {
        var cursor = _cursor?.X;
        Plot.Clear();
        ApplyTheme();
        var hasData = false;
        foreach (var line in Lines ?? [])
        {
            if (line.Data.Times.Length == 0)
            {
                continue;
            }

            var scatter = Plot.Add.ScatterLine(
                Array.ConvertAll(line.Data.Times, static time => time.ToOADate()),
                line.Data.Values,
                ToPlotColor(line.Color));
            scatter.LineWidth = 1.5f;
            hasData = true;
        }

        // 先定范围再加游标线，避免占位坐标被算进自适应范围
        if (AutoFit && hasData)
        {
            Plot.Axes.AutoScale();
        }

        _cursor = Plot.Add.VerticalLine(cursor ?? 0);
        _cursor.IsVisible = cursor is > 0;
        _cursor.LineWidth = 1;
        _cursor.Color = ThemeColor("TextMutedBrush", Colors.Gray);
        Refresh();
    }

    private void ApplyTheme()
    {
        var background = ThemeColor("CardBackgroundBrush", Colors.White);
        Plot.FigureBackground.Color = background;
        Plot.DataBackground.Color = background;
        Plot.Axes.Color(ThemeColor("TextSecondaryBrush", Colors.Gray));
        Plot.Grid.MajorLineColor = ThemeColor("GridLineBrush", Colors.LightGray);
    }

    private ScottPlot.Color ThemeColor(string key, Color fallback)
        => ToPlotColor(this.TryFindResource(key, ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? brush.Color
            : fallback);

    private static ScottPlot.Color ToPlotColor(Color color) => new(color.R, color.G, color.B, color.A);

    private void OnUserZoom() => UserZoomed?.Invoke();

    private void OnCursorMoved(object? sender, PointerEventArgs e)
    {
        if (_cursor is null || Lines is not { Count: > 0 })
        {
            return;
        }

        // 图按逻辑像素绘制，指针位置无需再乘缩放比例
        var position = e.GetPosition(this);
        var x = Plot.GetCoordinates(new ScottPlot.Pixel((float)position.X, (float)position.Y)).X;
        // 坐标超出日期可表示范围时忽略
        if (x is < 1 or > 2_900_000)
        {
            return;
        }

        _cursor.X = x;
        _cursor.IsVisible = true;
        Refresh();
        CursorMoved?.Invoke(DateTime.FromOADate(x));
    }

    #endregion
}
