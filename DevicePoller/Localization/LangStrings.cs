using System.Resources;
using RentADeveloper.ResXLocalization;

namespace DevicePoller.Localization;

/// <summary>
/// 兼容层文案访问入口；默认语言为简体中文（Strings.resx），英文见 Strings.en.resx
/// 查询文化跟随 ResXLocalization，现有 C# 调用无需逐处替换即可参与语言热切换
/// </summary>
public static class LangStrings
{
    private static readonly ResourceManager ResourceManager =
        new("DevicePoller.Localization.Strings", typeof(LangStrings).Assembly);

    /// <summary>按键取文案；缺失时返回键名本身，便于发现漏译</summary>
    public static string Get(string key)
        => ResourceManager.GetString(key, Localizer.Current.CurrentCulture) ?? key;

    /// <summary>带参数格式化</summary>
    public static string Format(string key, params object[] args)
        => string.Format(Localizer.Current.CurrentCulture, Get(key), args);
}