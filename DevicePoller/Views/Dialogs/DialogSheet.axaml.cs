using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls;
using DevicePoller.Localization;

namespace DevicePoller.Views.Dialogs;

/// <summary>对话框呈现方式：表单（手机全屏 / 平板居中卡片，带标题带与底栏）或提示（内容自带色带与底栏，外壳不加修饰）</summary>
public enum DialogPresentation
{
    /// <summary>表单</summary>
    Form,

    /// <summary>提示 / 确认</summary>
    Alert,
}

/// <summary>移动端对话框外壳：标题带 + 可滚动内容 + 底栏；有未保存修改时取消前先确认放弃</summary>
public partial class DialogSheet : UserControl
{
    #region 字段与构造

    private INotifyPropertyChanged? _observed;
    private bool _hasUnsavedChanges;
    private bool _isFullScreen;
    private bool _isDiscardPromptShown;
    private bool _isCancelVisible = true;
    private IDisposable? _inputPaneAvoidance;

    // 类型选择器按 StyleKey 精确匹配：声明为 UserControl 才能让 MobileStyles 的 UserControl.fullscreen 全屏外壳样式生效
    protected override Type StyleKeyOverride => typeof(UserControl);

    public DialogSheet()
    {
        InitializeComponent();
        PrimaryButton.Content = LangStrings.Get("Dialog_Confirm");
        CancelButton.Content = LangStrings.Get("Dialog_Cancel");
        ContinueButton.Content = LangStrings.Get("Mobile_ContinueEditing");
        DiscardButton.Content = LangStrings.Get("Mobile_Discard");
        Presentation = DialogPresentation.Form;
        UpdateFooter();
    }

    #endregion

    #region 属性

    /// <summary>全屏时内容区占满剩余高度、底栏贴底；居中卡片时按内容收缩</summary>
    public bool IsFullScreen
    {
        get => _isFullScreen;
        set
        {
            _isFullScreen = value;
            Root.RowDefinitions = new RowDefinitions(value ? "Auto,*,Auto" : "Auto,Auto,Auto");
            _inputPaneAvoidance?.Dispose();
            _inputPaneAvoidance = null;
            // 全屏时软键盘不缩放窗口，按 InputPane 上报的遮挡区域给底栏让位
            if (value)
            {
                _inputPaneAvoidance = InputPaneAvoidance.Attach(this);
            }
        }
    }

    /// <summary>标题带文字</summary>
    public string Title { get => TitleText.Text ?? string.Empty; set => TitleText.Text = value; }

    /// <summary>主操作命令（确定 / 保存）</summary>
    public ICommand? PrimaryCommand { get => PrimaryButton.Command; set => PrimaryButton.Command = value; }

    /// <summary>主操作按钮文案（默认"确定"；全屏表单页用"保存"）</summary>
    public string PrimaryText { get => PrimaryButton.Content as string ?? string.Empty; set => PrimaryButton.Content = value; }

    /// <summary>是否已有未保存修改</summary>
    public bool HasUnsavedChanges => _hasUnsavedChanges;

    /// <summary>是否正处于放弃确认态（底栏显示 继续编辑 / 放弃）</summary>
    public bool IsDiscardConfirmShown => _isDiscardPromptShown;

    /// <summary>限定哪些属性变更视为未保存修改（null 表示内容 DataContext 的任意属性变更都算）</summary>
    public IReadOnlySet<string>? TrackedProperties { get; set; }

    /// <summary>取消命令；为 null 时（提示类）返回键与关闭按钮直接关闭</summary>
    public ICommand? CancelCommand { get => CancelButton.Command; set => CancelButton.Command = value; }

    /// <summary>是否有取消命令</summary>
    public bool HasCancelCommand => CancelCommand is not null;

    /// <summary>是否显示底栏取消按钮；改动即时生效的选项类对话框只有"确定"，关闭即生效、无取消语义</summary>
    public bool IsCancelVisible
    {
        get => _isCancelVisible;
        set
        {
            _isCancelVisible = value;
            UpdateFooter();
        }
    }

    /// <summary>内容区最大高度，由覆盖层按可用高度设置；内容超出时在内容区滚动</summary>
    public double ContentMaxHeight { get => Scroller.MaxHeight; set => Scroller.MaxHeight = value; }

    /// <summary>呈现方式：表单显示标题带与底栏，提示只显示内容</summary>
    public DialogPresentation Presentation
    {
        get => Band.IsVisible ? DialogPresentation.Form : DialogPresentation.Alert;
        set
        {
            var showChrome = value == DialogPresentation.Form;
            Band.IsVisible = showChrome;
            Footer.IsVisible = showChrome;
        }
    }

    /// <summary>对话框内容；订阅其 DataContext 的属性变更作为"有未保存修改"的依据</summary>
    public Control? Body
    {
        get => BodyPresenter.Content as Control;
        set
        {
            if (_observed is not null)
            {
                _observed.PropertyChanged -= OnContentPropertyChanged;
                _observed = null;
            }

            _hasUnsavedChanges = false;
            _isDiscardPromptShown = false;
            UpdateFooter();
            BodyPresenter.Content = value;
            if (value?.DataContext is INotifyPropertyChanged observable)
            {
                _observed = observable;
                observable.PropertyChanged += OnContentPropertyChanged;
            }
        }
    }

    #endregion

    #region 取消与放弃确认

    /// <summary>请求取消：有未保存修改且未在确认中时先切换为放弃确认，否则执行取消命令</summary>
    public void RequestCancel()
    {
        if (_hasUnsavedChanges && !_isDiscardPromptShown)
        {
            _isDiscardPromptShown = true;
            UpdateFooter();
            return;
        }

        CancelCommand?.Execute(null);
    }

    private void OnContentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (TrackedProperties is null || (e.PropertyName is { } name && TrackedProperties.Contains(name)))
        {
            _hasUnsavedChanges = true;
        }
    }

    private void OnCloseClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => RequestCancel();

    private void OnCancelClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => RequestCancel();

    private void OnContinueClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _isDiscardPromptShown = false;
        UpdateFooter();
    }

    private void OnDiscardClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CancelCommand?.Execute(null);

    // 放弃确认态只显示 继续编辑 / 放弃，并把提示文案切换为放弃确认
    private void UpdateFooter()
    {
        DiscardButton.IsVisible = _isDiscardPromptShown;
        ContinueButton.IsVisible = _isDiscardPromptShown;
        PrimaryButton.IsVisible = !_isDiscardPromptShown;
        CancelButton.IsVisible = !_isDiscardPromptShown && _isCancelVisible;
        HintText.Text = _isDiscardPromptShown ? LangStrings.Get("Mobile_DiscardChanges") : string.Empty;
    }

    #endregion
}
