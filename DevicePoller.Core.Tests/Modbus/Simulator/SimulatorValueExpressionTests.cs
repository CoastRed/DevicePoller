using DevicePoller.Core.Modbus;
using Xunit;
using DevicePoller.Core.Modbus.Simulator;

namespace DevicePoller.Core.Tests.Modbus.Simulator;

public sealed class SimulatorValueExpressionTests
{
    #region 合法表达式

    [Theory]
    [InlineData("1", 3, 1)]
    [InlineData("{value} * 2", 3, 6)]
    [InlineData("({value} + 2) * 3", 3, 15)]
    [InlineData("-{value} + 10", 4, 6)]
    [InlineData("{value} % 3", 7, 1)]
    public void TryParse_支持变量数字与四则运算(string text, decimal source, decimal expected)
    {
        var ok = SimulatorValueExpression.TryParse(text, out var expression, out var error);

        Assert.True(ok, error ?? string.Empty);
        Assert.Null(error);
        Assert.NotNull(expression);
        Assert.Equal(expected, expression!.Evaluate(source));
    }

    #endregion

    #region 非法表达式

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{other} * 2")]
    [InlineData("{value} *")]
    [InlineData("({value} + 1")]
    [InlineData("1 2")]
    public void TryParse_拒绝非法表达式(string text)
    {
        var ok = SimulatorValueExpression.TryParse(text, out var expression, out var error);

        Assert.False(ok);
        Assert.Null(expression);
        Assert.NotNull(error);
    }

    [Fact]
    public void Evaluate_除数为零时返回失败()
    {
        var ok = SimulatorValueExpression.TryParse("{value} / 0", out var expression, out var error);

        Assert.True(ok, error ?? string.Empty);
        Assert.False(expression!.TryEvaluate(2m, out var result, out var evaluatedError));
        Assert.Equal(0m, result);
        Assert.NotNull(evaluatedError);
    }

    #endregion
}

