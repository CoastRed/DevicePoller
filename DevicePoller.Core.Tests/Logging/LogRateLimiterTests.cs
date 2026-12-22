using DevicePoller.Core.Logging;
using Xunit;

namespace DevicePoller.Core.Tests.Logging;

public sealed class LogRateLimiterTests
{
    [Fact]
    public void 窗口期内同键只放行一次_过期后再次放行()
    {
        var limiter = new LogRateLimiter(TimeSpan.FromMilliseconds(80));

        Assert.True(limiter.ShouldLog("a"));
        Assert.False(limiter.ShouldLog("a"));
        Thread.Sleep(120);
        Assert.True(limiter.ShouldLog("a"));
    }

    [Fact]
    public void 不同键互不影响()
    {
        var limiter = new LogRateLimiter(TimeSpan.FromSeconds(10));

        Assert.True(limiter.ShouldLog("a"));
        Assert.True(limiter.ShouldLog("b"));
        Assert.False(limiter.ShouldLog("a"));
        Assert.False(limiter.ShouldLog("b"));
    }

    [Fact]
    public void 键数量超过上限时重置且不抛异常()
    {
        var limiter = new LogRateLimiter(TimeSpan.FromSeconds(10));

        for (var i = 0; i <= 100; i++)
        {
            Assert.True(limiter.ShouldLog($"k{i}"));
        }
    }
}