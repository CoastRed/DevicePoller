using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.Views.Dialogs;
using DevicePoller.Views.Shell;

namespace DevicePoller.Services;

/// <summary>基于 owner 主窗口的模态对话框服务</summary>
public sealed class DialogService : IDialogService
{
    public async Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("主窗口未就绪，无法显示对话框");

        using var overlay = (owner as MainWindow)?.BeginDialogOverlay();
        var dialog = new ConnectionDialogWindow { DataContext = viewModel };
        return await dialog.ShowOwnedAsync(owner, () => viewModel.Result);
    }

    public async Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("主窗口未就绪，无法显示对话框");

        using var overlay = (owner as MainWindow)?.BeginDialogOverlay();
        var dialog = new SocketSessionDialogWindow { DataContext = viewModel };
        return await dialog.ShowOwnedAsync(owner, () => viewModel.Result);
    }

    public async Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("主窗口未就绪，无法显示对话框");

        using var overlay = (owner as MainWindow)?.BeginDialogOverlay();
        var dialog = new SerialSessionDialogWindow { DataContext = viewModel };
        return await dialog.ShowOwnedAsync(owner, () => viewModel.Result);
    }

    public Task<string?> PickSaveFilePathAsync(string suggestedFileName)
        => PickSaveFilePathAsync(suggestedFileName, "txt", LangStrings.Get("Socket_TextFileType"), ["*.txt"]);

    public async Task<string?> PickSaveFilePathAsync(
        string suggestedFileName,
        string defaultExtension,
        string fileTypeLabel,
        IReadOnlyList<string> patterns)
    {
        var owner = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (owner?.MainWindow is null)
        {
            return null;
        }

        var file = await owner.MainWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedFileName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = [new FilePickerFileType(fileTypeLabel) { Patterns = patterns.ToArray() }],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null)
    {
        var owner = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (owner?.MainWindow is null)
        {
            return null;
        }

        var options = new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        };
        if (patterns is { Count: > 0 })
        {
            options.FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns.ToArray() }];
        }

        var files = await owner.MainWindow.StorageProvider.OpenFilePickerAsync(options);
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public Task<bool> ShowConfirmAsync(string title, string message)
        => ShowConfirmCoreAsync(title, message, null);

    public Task<bool> ShowActionConfirmAsync(string title, string message, string confirmText)
        => ShowConfirmCoreAsync(title, message, confirmText);

    private static async Task<bool> ShowConfirmCoreAsync(string title, string message, string? confirmText)
    {
        var owner = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (owner?.MainWindow is null)
        {
            // 非桌面生命周期无法弹出确认框，按未确认处理以阻止删除
            return false;
        }

        using var overlay = (owner.MainWindow as MainWindow)?.BeginDialogOverlay();
        return await ConfirmDialogWindow.ShowAsync(owner.MainWindow, title, message, confirmText);
    }

    public async Task<bool> ShowUpdatePromptAsync(string title, string message)
    {
        var owner = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (owner?.MainWindow is null)
        {
            // 非桌面生命周期无法弹出提示框，按稍后处理
            return false;
        }

        using var overlay = (owner.MainWindow as MainWindow)?.BeginDialogOverlay();
        return await UpdatePromptWindow.ShowAsync(owner.MainWindow, title, message);
    }
}