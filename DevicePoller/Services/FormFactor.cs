namespace DevicePoller.Services;

/// <summary>
/// 设备形态判定：Android / iOS 视为移动形态，与 XAML 的 OnFormFactor 在本项目各目标平台上的判定一致；
/// 供 ViewLocator 等无法使用标记扩展的代码路径使用
/// </summary>
public static class FormFactor
{
    private static bool? _isMobileOverride;

    /// <summary>测试用形态覆盖；为 null 时按运行平台判定</summary>
    public static bool? IsMobileOverride
    {
        get => _isMobileOverride;
        set => _isMobileOverride = value;
    }

    /// <summary>是否为移动形态（Android / iOS）；桌面与浏览器为 false</summary>
    public static bool IsMobile => _isMobileOverride ?? OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
}