using Avalonia.Controls;
using Avalonia.Controls.Templates;
using DevicePoller.Services;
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
/// 新增页面时在静态构造中登记一行即可；未登记类型返回带提示的占位控件便于发现遗漏。
/// 手机档优先查移动路由，桌面 / 平板档取桌面路由；未登记移动 View 的页面沿用桌面 View
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    #region 路由注册表

    private static readonly Dictionary<Type, Type> ViewTypes = new();
    private static readonly Dictionary<Type, Func<Control>> Factories = new();
    private static readonly Dictionary<Type, Type> MobileViewTypes = new();
    private static readonly Dictionary<Type, Func<Control>> MobileFactories = new();

    static ViewLocator()
    {
        Register<MainViewModel, MainView>();
        Register<PlcClientViewModel, PlcClientView>();
        Register<PlcMonitorViewModel, PlcMonitorView>();
        Register<PlcSimulatorViewModel, PlcSimulatorView>();
        Register<SocketDebugViewModel, SocketDebugView>();
        Register<SerialDebugViewModel, SerialDebugView>();
        Register<ConfigViewModel, ConfigView>();
        Register<ConnectionViewModel, ConnectionView>();

        // 手机档：列表 → 详情栈式页面，ViewModel 与桌面完全相同，仅 View 不同
        RegisterMobile<PlcClientViewModel, PlcClientMobileView>();
        RegisterMobile<ConnectionViewModel, ConnectionMobileView>();
        RegisterMobile<PlcMonitorViewModel, PlcMonitorMobileView>();
        RegisterMobile<MonitorGroupViewModel, MonitorGroupMobileView>();
        RegisterMobile<MonitorPointRow, MonitorPointMobileView>();
        RegisterMobile<PlcSimulatorViewModel, PlcSimulatorMobileView>();
        RegisterMobile<VirtualPlcViewModel, PlcSimulatorPlcMobileView>();
        RegisterMobile<SocketDebugViewModel, SocketDebugMobileView>();
        RegisterMobile<SocketSessionViewModel, SocketSessionMobileView>();
    }

    private static void Register<TViewModel, TView>()
        where TView : Control, new()
    {
        ViewTypes[typeof(TViewModel)] = typeof(TView);
        Factories[typeof(TViewModel)] = static () => new TView();
    }

    private static void RegisterMobile<TViewModel, TView>()
        where TView : Control, new()
    {
        MobileViewTypes[typeof(TViewModel)] = typeof(TView);
        MobileFactories[typeof(TViewModel)] = static () => new TView();
    }

    #endregion

    /// <summary>判断指定 ViewModel 类型是否已登记路由（桌面或移动任一形态登记即视为已登记）</summary>
    public static bool IsRegistered(Type viewModelType)
        => ViewTypes.ContainsKey(viewModelType) || MobileViewTypes.ContainsKey(viewModelType);

    /// <summary>判断指定 ViewModel 类型是否登记了手机档专用 View</summary>
    public static bool HasMobileView(Type viewModelType) => MobileViewTypes.ContainsKey(viewModelType);

    /// <summary>查询指定 ViewModel 在给定设备档位下将解析出的 View 类型（手机档取移动路由，桌面 / 平板档取桌面路由；未登记返回 null）；仅供单元测试守护路由表</summary>
    public static Type? GetViewType(Type viewModelType, DeviceClass deviceClass)
        => (deviceClass == DeviceClass.Phone ? MobileViewTypes : ViewTypes).TryGetValue(viewModelType, out var viewType) ? viewType : null;

    #region 模板解析

    /// <inheritdoc />
    public Control? Build(object? param)
    {
        if (param is null)
        {
            return null;
        }

        var viewModelType = param.GetType();
        if (FormFactor.UsePhoneViews && MobileFactories.TryGetValue(viewModelType, out var mobileFactory))
        {
            return mobileFactory();
        }

        if (Factories.TryGetValue(viewModelType, out var factory))
        {
            return factory();
        }

        return new TextBlock
        {
            Text = "Not Found: " + viewModelType.FullName,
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