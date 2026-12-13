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

    public async Task<string?> PickSaveFilePathAsync(string suggestedFileName)
    {
        var owner = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (owner?.MainWindow is null)
        {
            return null;
        }

        var file = await owner.MainWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "txt",
            FileTypeChoices = [new FilePickerFileType(LangStrings.Get("Socket_TextFileType")) { Patterns = ["*.txt"] }],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<bool> ShowConfirmAsync(string title, string message)
    {
        var owner = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (owner?.MainWindow is null)
        {
            // 非桌面生命周期无法弹出确认框，按未确认处理以阻止删除
            return false;
        }

        using var overlay = (owner.MainWindow as MainWindow)?.BeginDialogOverlay();
        return await ConfirmDialogWindow.ShowAsync(owner.MainWindow, title, message);
    }
}