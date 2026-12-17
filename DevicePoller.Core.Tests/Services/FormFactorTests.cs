using DevicePoller.Services;
using Xunit;

namespace DevicePoller.Core.Tests.Services;

/// <summary>设备档位判定：覆盖优先，其次按移动系统与平板探测器；仅手机档使用手机 View。覆盖为静态状态，与外壳测试串行</summary>
[Collection("FormFactor")]
public sealed class FormFactorTests
{
    [Theory]
    [InlineData(DeviceClass.Desktop, false)]
    [InlineData(DeviceClass.Tablet, false)]
    [InlineData(DeviceClass.Phone, true)]
    public void 仅手机档使用手机视图(DeviceClass deviceClass, bool expected)
    {
        try
        {
            FormFactor.DeviceClassOverride = deviceClass;

            Assert.Equal(deviceClass, FormFactor.DeviceClass);
            Assert.Equal(expected, FormFactor.UsePhoneViews);
        }
        finally
        {
            FormFactor.DeviceClassOverride = null;
        }
    }

    [Fact]
    public void 无覆盖时按移动系统与平板探测器判定()
    {
        try
        {
            FormFactor.DeviceClassOverride = null;
            FormFactor.TabletDetector = () => true;

            // 非移动系统始终为桌面；移动系统按探测器结果区分平板 / 手机
            Assert.Equal(FormFactor.IsMobileOS ? DeviceClass.Tablet : DeviceClass.Desktop, FormFactor.DeviceClass);
        }
        finally
        {
            FormFactor.TabletDetector = null;
        }
    }
}
