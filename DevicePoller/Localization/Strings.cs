using System.Globalization;
using System.Resources;

namespace DevicePoller.Localization;

/// <summary>
/// 本地化文案访问入口；默认语言为简体中文（Strings.resx），英文见 Strings.en.resx
/// 语言切换需重启应用（CurrentUICulture 在启动时确定）
/// </summary>
public static class Strings
{
    private static readonly ResourceManager ResourceManager =
        new("DevicePoller.Localization.Strings", typeof(Strings).Assembly);

    /// <summary>按键取文案；缺失时返回键名本身，便于发现漏译</summary>
    public static string Get(string key)
        => ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    /// <summary>带参数格式化</summary>
    public static string Format(string key, params object[] args)
        => string.Format(CultureInfo.CurrentUICulture, Get(key), args);
}
