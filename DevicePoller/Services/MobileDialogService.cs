using Avalonia.Platform.Storage;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.Views.Dialogs;

namespace DevicePoller.Services;

/// <summary>移动端对话框服务：表单与确认框经主视图内的覆盖层呈现，不依赖多窗口；宿主未挂载时按取消处理</summary>
public sealed class MobileDialogService(IDialogHost host) : IDialogService
{
    #region 表单对话框

    /// <inheritdoc />
    public async Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
    {
        if (!host.IsAttached)
        {
            return null;
        }

        var sheet = CreateForm(viewModel.DialogTitle, new ConnectionFormView { DataContext = viewModel }, viewModel.ConfirmCommand, viewModel.CancelCommand);
        var closing = new TaskCompletionSource<ConnectionDialogResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnConfirm(object? sender, EventArgs e) { closing.TrySetResult(viewModel.Result); host.Close(); }
        void OnCancel(object? sender, EventArgs e) { closing.TrySetResult(null); host.Close(); }
        viewModel.ConfirmRequested += OnConfirm;
        viewModel.CancelRequested += OnCancel;
        try
        {
            await host.ShowAsync(sheet);
        }
        finally
        {
            viewModel.ConfirmRequested -= OnConfirm;
            viewModel.CancelRequested -= OnCancel;
        }

        // 覆盖层被外部关闭（未收到 VM 事件）时视为取消
        return closing.Task.IsCompletedSuccessfully ? await closing.Task : null;
    }

    /// <inheritdoc />
    public async Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
    {
        if (!host.IsAttached)
        {
            return null;
        }

        var sheet = CreateForm(LangStrings.Get("Socket_AddSession"), new SocketSessionFormView { DataContext = viewModel }, viewModel.ConfirmCommand, viewModel.CancelCommand);
        var closing = new TaskCompletionSource<SocketSessionDialogResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnConfirm(object? sender, EventArgs e) { closing.TrySetResult(viewModel.Result); host.Close(); }
        void OnCancel(object? sender, EventArgs e) { closing.TrySetResult(null); host.Close(); }
        viewModel.ConfirmRequested += OnConfirm;
        viewModel.CancelRequested += OnCancel;
        try
        {
            await host.ShowAsync(sheet);
        }
        finally
        {
            viewModel.ConfirmRequested -= OnConfirm;
            viewModel.CancelRequested -= OnCancel;
        }

        return closing.Task.IsCompletedSuccessfully ? await closing.Task : null;
    }

    /// <inheritdoc />  移动端不开放串口
    public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
        => Task.FromResult<SerialSessionDialogResult?>(null);

    #endregion

    #region 确认框

    /// <inheritdoc />
    public Task<bool> ShowConfirmAsync(string title, string message)
        => ShowConfirmCoreAsync(title, message, null);

    /// <inheritdoc />
    public Task<bool> ShowActionConfirmAsync(string title, string message, string confirmText)
        => ShowConfirmCoreAsync(title, message, confirmText);

    private async Task<bool> ShowConfirmCoreAsync(string title, string message, string? confirmText)
    {
        if (!host.IsAttached)
        {
            return false;
        }

        var view = new ConfirmView();
        view.SetMessage(title, message, confirmText);
        var sheet = new DialogSheet { Title = title, Body = view, Presentation = DialogPresentation.Alert };
        var closing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnConfirmed(object? sender, EventArgs e) { closing.TrySetResult(true); host.Close(); }
        void OnCancelled(object? sender, EventArgs e) { closing.TrySetResult(false); host.Close(); }
        view.Confirmed += OnConfirmed;
        view.Cancelled += OnCancelled;
        try
        {
            await host.ShowAsync(sheet);
        }
        finally
        {
            view.Confirmed -= OnConfirmed;
            view.Cancelled -= OnCancelled;
        }

        return closing.Task.IsCompletedSuccessfully ? await closing.Task : false;
    }

    #endregion

    #region 文件选择

    /// <inheritdoc />
    public Task<string?> PickSaveFilePathAsync(string suggestedFileName)
        => PickSaveFilePathAsync(suggestedFileName, "txt", LangStrings.Get("Socket_TextFileType"), ["*.txt"]);

    /// <inheritdoc />
    public async Task<string?> PickSaveFilePathAsync(string suggestedFileName, string defaultExtension, string fileTypeLabel, IReadOnlyList<string> patterns)
    {
        if (host.TopLevel is not { } topLevel)
        {
            return null;
        }

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedFileName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = [new FilePickerFileType(fileTypeLabel) { Patterns = patterns.ToArray() }],
        });
        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null)
    {
        if (host.TopLevel is not { } topLevel)
        {
            return null;
        }

        var options = new FilePickerOpenOptions { Title = title, AllowMultiple = false };
        if (patterns is { Count: > 0 })
        {
            options.FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns.ToArray() }];
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(options);
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<Stream?> OpenSaveFileAsync(string name, string defaultExtension, string fileTypeLabel, IReadOnlyList<string> patterns)
    {
        if (host.TopLevel is not { } topLevel)
        {
            return null;
        }

        // 系统选择器会自动补上默认扩展名：建议文件名已带该扩展名时先去掉，避免生成 …txt.txt
        var suggested = name.EndsWith("." + defaultExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^(defaultExtension.Length + 1)]
            : name;
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggested,
            DefaultExtension = defaultExtension,
            FileTypeChoices = [new FilePickerFileType(fileTypeLabel) { Patterns = patterns.ToArray() }],
        });
        // Android 上选择器返回的是 content://，取不到本地路径，只能经它给的流写入
        return file is null ? null : await file.OpenWriteAsync();
    }

    /// <inheritdoc />
    public async Task<(Stream Stream, string Name)?> OpenReadFileAsync(string title, IReadOnlyList<string>? patterns = null)
    {
        if (host.TopLevel is not { } topLevel)
        {
            return null;
        }

        var options = new FilePickerOpenOptions { Title = title, AllowMultiple = false };
        if (patterns is { Count: > 0 })
        {
            options.FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns.ToArray() }];
        }

        var file = (await topLevel.StorageProvider.OpenFilePickerAsync(options)).FirstOrDefault();
        // Android 上选择器返回的是 content://，只能经它给的流读取；显示名取选择器返回的文件名
        return file is null ? null : (await file.OpenReadAsync(), file.Name);
    }

    #endregion

    #region 私有辅助

    private static DialogSheet CreateForm(string title, Avalonia.Controls.Control content, System.Windows.Input.ICommand? primary, System.Windows.Input.ICommand? cancel)
        => new() { Title = title, Body = content, PrimaryCommand = primary, CancelCommand = cancel };

    #endregion
}
