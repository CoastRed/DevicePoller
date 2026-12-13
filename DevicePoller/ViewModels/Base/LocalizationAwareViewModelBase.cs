using System;
using RentADeveloper.ResXLocalization;

namespace DevicePoller.ViewModels.Base;

/// <summary>
/// 支持语言热切换的 ViewModel 基类；子类在文化变化回调中重算持久展示文案
/// </summary>
public abstract class LocalizationAwareViewModelBase : ViewModelBase, IDisposable
{
    private bool _disposed;

    protected LocalizationAwareViewModelBase()
    {
        Localizer.Current.CultureChanged += OnLocalizerCultureChanged;
    }

    /// <summary>解除语言变化订阅并释放子类资源</summary>
    public virtual void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Localizer.Current.CultureChanged -= OnLocalizerCultureChanged;
        DisposeCore();
    }

    /// <summary>子类释放自身持有的资源</summary>
    protected virtual void DisposeCore()
    {
    }

    private void OnLocalizerCultureChanged(object? sender, CultureChangedEventArgs e) => OnCultureChangedCore();

    /// <summary>文化变化后重算当前语言文案</summary>
    protected virtual void OnCultureChangedCore()
    {
    }
}
