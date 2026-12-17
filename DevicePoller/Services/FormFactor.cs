namespace DevicePoller.Services;

/// <summary>设备档位：决定外壳结构与页面 View 集合，启动时按设备判定一次，旋转不切换</summary>
public enum DeviceClass
{
    /// <summary>桌面（Windows / Linux / macOS）与浏览器</summary>
    Desktop,

    /// <summary>移动系统的平板：最小宽度 ≥600 dp，复用桌面外壳与桌面 View</summary>
    Tablet,

    /// <summary>移动系统的手机：最小宽度 &lt;600 dp，使用手机外壳与手机 View</summary>
    Phone,
}

/// <summary>
/// 设备形态判定：供 ViewLocator 等无法使用标记扩展的代码路径使用。
/// 档位按"是否移动系统 + 平板探测器"解析，Avalonia 的 OnFormFactor 只有桌面 / 移动两档且无法表达平板，外壳结构改由档位属性驱动
/// </summary>
public static class FormFactor
{
    #region 字段与属性

    private static DeviceClass? _deviceClassOverride;
    private static Func<bool>? _tabletDetector;

    /// <summary>测试用档位覆盖；为 null 时按运行平台与平板探测器判定</summary>
    public static DeviceClass? DeviceClassOverride
    {
        get => _deviceClassOverride;
        set => _deviceClassOverride = value;
    }

    /// <summary>平台工程注入的平板探测器（Android 读最小宽度 dp，iOS 读设备类型）；须在 UI 创建前设置</summary>
    public static Func<bool>? TabletDetector
    {
        get => _tabletDetector;
        set => _tabletDetector = value;
    }

    /// <summary>是否为移动系统（Android / iOS）；桌面与浏览器为 false</summary>
    public static bool IsMobileOS => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    /// <summary>当前设备档位</summary>
    public static DeviceClass DeviceClass => _deviceClassOverride ?? ComputeDeviceClass();

    /// <summary>是否使用手机 View 集合（仅手机档）</summary>
    public static bool UsePhoneViews => DeviceClass == DeviceClass.Phone;

    #endregion

    #region 私有辅助

    private static DeviceClass ComputeDeviceClass()
    {
        if (!IsMobileOS)
        {
            return DeviceClass.Desktop;
        }

        return _tabletDetector?.Invoke() == true ? DeviceClass.Tablet : DeviceClass.Phone;
    }

    #endregion
}
