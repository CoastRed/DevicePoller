using Avalonia.Controls;
using DevicePoller.Core.Messaging;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Socket;

/// <summary>移动端快捷指令表单（DataContext 为会话的 QuickCommandDraft 草稿）：保存走 AddQuickCommandCommand，以快捷指令数变化判定成功</summary>
public partial class QuickCommandFormView : UserControl
{
    #region 字段与构造

    private SocketSessionViewModel? _session;

    public QuickCommandFormView()
    {
        InitializeComponent();
    }

    #endregion

    #region 压栈入口

    /// <summary>以会话的快捷指令草稿为 DataContext 全屏压入表单；取消 / 放弃时恢复打开前的草稿</summary>
    public static Task PushAsync(Control source, SocketSessionViewModel session)
    {
        var view = new QuickCommandFormView { DataContext = session.QuickDraft, _session = session };
        var draft = QuickCommandDraftSnapshot.Capture(session.QuickDraft);
        return MobileFormPage.PushAsync(
            source,
            LangStrings.Get("Script_AddQuick"),
            view,
            view.TrySaveAsync,
            view.CanSave,
            null,
            () => draft.Restore(session.QuickDraft));
    }

    private bool CanSave()
        => _session?.QuickDraft is { } draft && !string.IsNullOrWhiteSpace(draft.Name) && !string.IsNullOrWhiteSpace(draft.Content);

    // 保存后以快捷指令数变化判定成功：增加则返回提示文案（弹栈并提示），否则把草稿上的错误留在页内
    private Task<string?> TrySaveAsync()
    {
        if (_session is not { } session)
        {
            return Task.FromResult<string?>(null);
        }

        ShowSaveError(null);
        var before = session.QuickCommands.Count;
        session.AddQuickCommandCommand.Execute(null);
        if (session.QuickCommands.Count > before)
        {
            return Task.FromResult<string?>(LangStrings.Format("Mobile_QuickCommandAdded", session.QuickCommands[^1].Name));
        }

        ShowSaveError(session.QuickDraft.ErrorMessage);
        return Task.FromResult<string?>(null);
    }

    #endregion

    #region 私有辅助

    private void ShowSaveError(string? message)
    {
        var hasError = !string.IsNullOrWhiteSpace(message);
        SaveErrorBox.IsVisible = hasError;
        SaveErrorText.Text = hasError ? message : null;
    }

    #endregion

    #region 草稿快照

    /// <summary>快捷指令草稿快照：表单直接绑定草稿对象，取消 / 放弃时按快照恢复</summary>
    private sealed record QuickCommandDraftSnapshot(
        string Name,
        string Content,
        bool UseHex,
        TextEncodingKind TextEncoding,
        SendChecksumMode ChecksumMode,
        SendTerminatorMode TerminatorMode)
    {
        public static QuickCommandDraftSnapshot Capture(QuickCommandDraftViewModel draft)
            => new(draft.Name, draft.Content, draft.UseHex, draft.TextEncoding, draft.ChecksumMode, draft.TerminatorMode);

        public void Restore(QuickCommandDraftViewModel draft)
        {
            draft.Name = Name;
            draft.Content = Content;
            draft.SelectedMode = draft.ModeOptions.First(option => option.UseHex == UseHex);
            draft.TextEncoding = TextEncoding;
            draft.ChecksumMode = ChecksumMode;
            draft.TerminatorMode = TerminatorMode;
            draft.ErrorMessage = string.Empty;
        }
    }

    #endregion
}