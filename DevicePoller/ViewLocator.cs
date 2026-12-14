using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Shell;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views;
using DevicePoller.Views.Plc;
using DevicePoller.Views.Serial;
using DevicePoller.Views.Settings;
using DevicePoller.Views.Shell;
using DevicePoller.Views.Socket;

namespace DevicePoller;

/// <summary>
/// ViewModel → View 显式注册路由表（Native AOT / Trimming 安全，不依赖运行时反射）。
/// 新增页面时在此登记一行即可；未登记类型返回带提示的占位控件便于发现遗漏
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    #region 路由注册表

    private static readonly Dictionary<Type, Func<Control>> Factories = new()
    {
        [typeof(MainViewModel)] = () => new MainView(),
        [typeof(PlcClientViewModel)] = () => new PlcClientView(),
        [typeof(PlcMonitorViewModel)] = () => new PlcMonitorView(),
        [typeof(PlcSimulatorViewModel)] = () => new PlcSimulatorView(),
        [typeof(SocketDebugViewModel)] = () => new SocketDebugView(),
        [typeof(SerialDebugViewModel)] = () => new SerialDebugView(),
        [typeof(ConfigViewModel)] = () => new ConfigView(),
        [typeof(ConnectionViewModel)] = () => new ConnectionView(),
    };

    #endregion

    /// <summary>判断指定 ViewModel 类型是否已登记路由（供单元测试守护与诊断使用）</summary>
    public static bool IsRegistered(Type viewModelType) => Factories.ContainsKey(viewModelType);

    #region 模板解析

    /// <inheritdoc />
    public Control? Build(object? param)
    {
        if (param is null)
        {
            return null;
        }

        if (Factories.TryGetValue(param.GetType(), out var factory))
        {
            return factory();
        }

        return new TextBlock
        {
            Text = "Not Found: " + param.GetType().FullName,
            Margin = new Avalonia.Thickness(12),
        };
    }

    /// <inheritdoc />
    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }

    #endregion
}