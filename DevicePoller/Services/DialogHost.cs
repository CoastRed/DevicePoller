using Avalonia.Controls;
using DevicePoller.Views.Dialogs;

namespace DevicePoller.Services;

/// <summary>覆盖层宿主默认实现：持有主视图内的 DialogOverlayLayer，主视图重建时重新挂载</summary>
public sealed class DialogHost : IDialogHost
{
    #region 字段与属性

    private DialogOverlayLayer? _layer;

    /// <inheritdoc />
    public bool IsAttached => _layer is not null;

    /// <inheritdoc />
    public bool IsOpen => _layer?.IsOpen ?? false;

    /// <inheritdoc />
    public TopLevel? TopLevel => _layer is null ? null : TopLevel.GetTopLevel(_layer);

    #endregion

    #region 挂载

    /// <summary>主视图挂载到视觉树时绑定其覆盖层</summary>
    public void Attach(DialogOverlayLayer layer) => _layer = layer;

    /// <summary>主视图卸载时解除绑定；仅当当前绑定的正是该层时生效</summary>
    public void Detach(DialogOverlayLayer layer)
    {
        if (ReferenceEquals(_layer, layer))
        {
            _layer = null;
        }
    }

    #endregion

    #region 显示与关闭

    /// <inheritdoc />
    public Task ShowAsync(DialogSheet sheet) => _layer?.ShowAsync(sheet) ?? Task.CompletedTask;

    /// <inheritdoc />
    public void Close() => _layer?.Close();

    /// <inheritdoc />
    public void RequestCancel() => _layer?.RequestCancel();

    #endregion
}
