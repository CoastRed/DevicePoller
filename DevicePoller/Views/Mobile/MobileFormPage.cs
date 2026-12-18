using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.Views.Dialogs;

namespace DevicePoller.Views.Mobile;

/// <summary>移动端全屏表单页：复用 DialogSheet 外壳压栈到来源页面所在的 NavigationPage，不经 ViewLocator</summary>
public static class MobileFormPage
{
    #region 压栈入口

    /// <summary>
    /// 压入全屏表单页。body 的 DataContext 即表单数据源（宿主 ViewModel 或其子对象）；
    /// trySave 返回提示文案表示保存成功（弹栈并 Toast），返回 null 表示校验未通过或保存失败（留在页内显示原因）；
    /// canSave 决定保存按钮可用性（随数据源属性变更刷新）；trackedProperties 限定哪些属性变更算"未保存修改"，为 null 时任意属性变更都算；
    /// onDiscard 在取消 / 放弃离开页面时调用，供表单把宿主 ViewModel 上的草稿字段恢复为打开时的值
    /// </summary>
    public static async Task PushAsync(
        Control source,
        string title,
        Control body,
        Func<Task<string?>> trySave,
        Func<bool>? canSave = null,
        IReadOnlySet<string>? trackedProperties = null,
        Action? onDiscard = null)
    {
        if (source.FindAncestorOfType<ContentPage>()?.Navigation is not { } navigation)
        {
            return;
        }

        var sheet = new DialogSheet
        {
            Title = title,
            PrimaryText = LangStrings.Get("Mobile_Save"),
            TrackedProperties = trackedProperties,
            IsFullScreen = true,
            Body = body,
        };
        // 复用覆盖层全屏外壳的样式：标题带直角、底栏贴底、按钮加高
        sheet.Classes.Add("fullscreen");

        var page = new ContentPage { Content = sheet };
        NavigationPage.SetHasNavigationBar(page, false);

        var state = new FormPageState(navigation, page, sheet, trySave, canSave, onDiscard);
        sheet.PrimaryCommand = state.SaveCommand;
        sheet.CancelCommand = new AsyncRelayCommand(() => state.CloseAsync(discard: true));
        if (canSave is not null && body.DataContext is INotifyPropertyChanged observable)
        {
            observable.PropertyChanged += state.OnDataSourcePropertyChanged;
        }

        page.Navigating += state.OnNavigatingAsync;
        page.NavigatedFrom += state.OnNavigatedFrom;
        await navigation.PushAsync(page).ConfigureAwait(false);
    }

    #endregion

    #region 表单页状态

    /// <summary>单个表单页的保存、关闭与返回拦截状态</summary>
    private sealed class FormPageState
    {
        private readonly INavigation _navigation;
        private readonly ContentPage _page;
        private readonly DialogSheet _sheet;
        private readonly Func<Task<string?>> _trySave;
        private readonly Action? _onDiscard;
        private bool _isClosing;

        public FormPageState(INavigation navigation, ContentPage page, DialogSheet sheet, Func<Task<string?>> trySave, Func<bool>? canSave, Action? onDiscard)
        {
            _navigation = navigation;
            _page = page;
            _sheet = sheet;
            _trySave = trySave;
            _onDiscard = onDiscard;
            SaveCommand = new AsyncRelayCommand(SaveAsync, canSave ?? (static () => true));
        }

        /// <summary>保存按钮命令；canSave 随数据源属性变更刷新可用性</summary>
        public AsyncRelayCommand SaveCommand { get; }

        /// <summary>保存：成功后弹栈并提示，失败留在页内</summary>
        public async Task SaveAsync()
        {
            string? message;
            try
            {
                message = await _trySave().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                ToastService.Current?.ShowError(ex.Message);
                return;
            }

            if (message is null)
            {
                return;
            }

            await CloseAsync(discard: false).ConfigureAwait(true);
            ToastService.Current?.ShowSuccess(message);
        }

        /// <summary>关闭页面；取消 / 放弃时先恢复草稿，保存成功时保留</summary>
        public Task CloseAsync(bool discard)
        {
            _isClosing = true;
            if (discard && _onDiscard is not null)
            {
                try
                {
                    _onDiscard();
                }
                catch (Exception ex)
                {
                    ToastService.Current?.ShowError(ex.Message);
                }
            }

            return _navigation.PopAsync();
        }

        // 系统返回键 / 返回手势：有未保存修改且未进入放弃确认时拦截弹栈并切换为放弃确认；已在确认态时放行（视为放弃）
        public Task OnNavigatingAsync(NavigatingFromEventArgs e)
        {
            if (_isClosing || !_sheet.HasUnsavedChanges || _sheet.IsDiscardConfirmShown)
            {
                return Task.CompletedTask;
            }

            e.Cancel = true;
            _sheet.RequestCancel();
            return Task.CompletedTask;
        }

        public void OnDataSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
            => SaveCommand.NotifyCanExecuteChanged();

        // 页面离开后解除外壳与数据源的订阅
        public void OnNavigatedFrom(object? sender, NavigatedFromEventArgs e)
        {
            _page.Navigating -= OnNavigatingAsync;
            _page.NavigatedFrom -= OnNavigatedFrom;
            if (_sheet.Body?.DataContext is INotifyPropertyChanged observable)
            {
                observable.PropertyChanged -= OnDataSourcePropertyChanged;
            }

            _sheet.Body = null;
        }
    }

    #endregion
}
