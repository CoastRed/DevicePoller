using Avalonia;
using Avalonia.Controls;
using DevicePoller.Services;

namespace DevicePoller.Views.Dialogs;

/// <summary>移动端模态覆盖层：承载 DialogSheet，手机档表单全屏、其余居中卡片；打开期间蒙层阻断底层</summary>
public partial class DialogOverlayLayer : UserControl
{
    #region 字段与构造

    private const double CardMargin = 24;
    private const double CardMaxWidth = 560;
    private const double CardHeightRatio = 0.85;
    // 标题带与底栏的预留高度，内容区在其余空间内滚动
    private const double ChromeHeight = 150;
    private const double MinContentHeight = 200;

    private DialogSheet? _sheet;
    private TaskCompletionSource? _closed;

    // 类型选择器按 StyleKey 精确匹配：声明为 UserControl 才能让 MobileStyles 的 UserControl.fullscreen 全屏外壳样式生效
    protected override Type StyleKeyOverride => typeof(UserControl);

    public DialogOverlayLayer()
    {
        InitializeComponent();
    }

    /// <summary>是否有对话框正在显示</summary>
    public bool IsOpen => _sheet is not null;

    #endregion

    #region 显示与关闭

    /// <summary>显示对话框外壳，返回的任务在关闭时完成；已有对话框时先关闭旧的</summary>
    public Task ShowAsync(DialogSheet sheet)
    {
        Close();
        _sheet = sheet;
        SheetPresenter.Content = sheet;
        var isFullScreen = sheet.Presentation == DialogPresentation.Form && FormFactor.DeviceClass == DeviceClass.Phone;
        Classes.Set("fullscreen", isFullScreen);
        ApplyLayout(isFullScreen);
        sheet.IsFullScreen = isFullScreen;
        IsVisible = true;
        UpdateContentMaxHeight();
        _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _closed.Task;
    }

    /// <summary>关闭当前对话框</summary>
    public void Close()
    {
        if (_sheet is null)
        {
            return;
        }

        _sheet = null;
        SheetPresenter.Content = null;
        IsVisible = false;
        _closed?.TrySetResult();
    }

    /// <summary>请求取消：表单交给外壳（可能先确认放弃），提示类直接关闭</summary>
    public void RequestCancel()
    {
        if (_sheet is null)
        {
            return;
        }

        if (_sheet.HasCancelCommand)
        {
            _sheet.RequestCancel();
        }
        else
        {
            Close();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty)
        {
            UpdateContentMaxHeight();
        }
    }

    // 全屏：卡片铺满、无圆角；居中：24 边距、最大 560 宽
    private void ApplyLayout(bool isFullScreen)
    {
        Card.Margin = isFullScreen ? default : new Thickness(CardMargin);
        Card.MaxWidth = isFullScreen ? double.PositiveInfinity : CardMaxWidth;
        Card.HorizontalAlignment = isFullScreen ? Avalonia.Layout.HorizontalAlignment.Stretch : Avalonia.Layout.HorizontalAlignment.Center;
        Card.VerticalAlignment = isFullScreen ? Avalonia.Layout.VerticalAlignment.Stretch : Avalonia.Layout.VerticalAlignment.Center;
    }

    private void UpdateContentMaxHeight()
    {
        if (_sheet is null || Bounds.Height <= 0)
        {
            return;
        }

        var available = Card.HorizontalAlignment == Avalonia.Layout.HorizontalAlignment.Stretch
            ? Bounds.Height
            : Bounds.Height * CardHeightRatio;
        _sheet.ContentMaxHeight = Math.Max(MinContentHeight, available - ChromeHeight);
    }

    #endregion
}
