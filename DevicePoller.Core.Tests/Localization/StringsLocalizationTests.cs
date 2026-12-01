using System.Globalization;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using System.Xml.Linq;
using Xunit;

namespace DevicePoller.Core.Tests.Localization;

public sealed class StringsLocalizationTests
{
    [Fact]
    public void 中英文资源键_集合完全对齐()
    {
        var neutralPath = Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..",
            "DevicePoller", "Localization", "Strings.resx");
        var englishPath = Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..",
            "DevicePoller", "Localization", "Strings.en.resx");

        var neutralKeys = XDocument.Load(neutralPath)
            .Descendants("data")
            .Select(node => (string?)node.Attribute("name"))
            .Where(name => !string.IsNullOrEmpty(name))
            .ToHashSet();
        var englishKeys = XDocument.Load(englishPath)
            .Descendants("data")
            .Select(node => (string?)node.Attribute("name"))
            .Where(name => !string.IsNullOrEmpty(name))
            .ToHashSet();

        Assert.Equal(neutralKeys, englishKeys);
    }

    [Fact]
    public void 兼容层查询_跟随ResXLocalization当前文化()
    {
        var originalCulture = Localizer.Current.CurrentCulture;

        try
        {
            Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
            var chinese = LangStrings.Get("Group_Ungrouped");

            Localizer.Current.CurrentCulture = CultureInfo.GetCultureInfo("en");
            var english = LangStrings.Get("Group_Ungrouped");

            Assert.NotEqual(chinese, english);
            Assert.Equal("Ungrouped", english);
        }
        finally
        {
            Localizer.Current.CurrentCulture = originalCulture;
        }
    }
}