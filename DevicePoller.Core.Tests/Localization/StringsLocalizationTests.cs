using System.Globalization;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using Xunit;

namespace DevicePoller.Core.Tests.Localization;

public sealed class StringsLocalizationTests
{
    [Fact]
    public void 兼容层查询_跟随ResXLocalization当前文化()
    {
        var originalCulture = Localizer.Current.CurrentCulture;

        try
        {
            Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
            var chinese = Strings.Get("Group_Ungrouped");

            Localizer.Current.CurrentCulture = CultureInfo.GetCultureInfo("en");
            var english = Strings.Get("Group_Ungrouped");

            Assert.NotEqual(chinese, english);
            Assert.Equal("Ungrouped", english);
        }
        finally
        {
            Localizer.Current.CurrentCulture = originalCulture;
        }
    }
}