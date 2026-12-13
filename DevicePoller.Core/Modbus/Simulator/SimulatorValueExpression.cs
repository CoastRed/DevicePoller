using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DevicePoller.Core.Modbus.Simulator;

/// <summary>
/// 模拟器点位动作值表达式：支持 {value}、数字常量、加减乘除、取余与括号；
/// 运算使用 decimal，结果由目标点位的数据类型继续做范围与精度校验
/// </summary>
public sealed class SimulatorValueExpression
{
    #region 字段与构造

    private readonly Node _root;

    private SimulatorValueExpression(Node root)
    {
        _root = root;
    }

    #endregion

    #region 解析与求值

    /// <summary>解析表达式；语法非法时返回 false 并给出错误文本</summary>
    public static bool TryParse(
        string? text,
        [NotNullWhen(true)] out SimulatorValueExpression? expression,
        [NotNullWhen(false)] out string? error)
    {
        expression = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "表达式不能为空";
            return false;
        }

        try
        {
            var tokens = Tokenize(text);
            var position = 0;
            var root = ParseExpression(tokens, ref position);
            if (position != tokens.Count)
            {
                error = "表达式语法无效";
                return false;
            }

            expression = new SimulatorValueExpression(root);
            return true;
        }
        catch (FormatException)
        {
            error = "表达式数字无效";
            return false;
        }
        catch (OverflowException)
        {
            error = "表达式数字超出范围";
            return false;
        }
        catch (ArgumentException)
        {
            error = "表达式语法无效";
            return false;
        }
    }

    /// <summary>按触发源当前值求值；求值失败时返回 false</summary>
    public decimal Evaluate(decimal sourceValue)
        => TryEvaluate(sourceValue, out var result, out _)
            ? result
            : throw new InvalidOperationException("表达式求值失败");

    /// <summary>按触发源当前值求值；除数为零等运行期错误返回 false</summary>
    public bool TryEvaluate(decimal sourceValue, out decimal result, [NotNullWhen(false)] out string? error)
    {
        try
        {
            result = _root.Evaluate(sourceValue);
            error = null;
            return true;
        }
        catch (DivideByZeroException)
        {
            result = 0m;
            error = "表达式中存在除零";
            return false;
        }
        catch (OverflowException)
        {
            result = 0m;
            error = "表达式结果超出范围";
            return false;
        }
    }

    #endregion

    #region 私有解析

    private static List<object> Tokenize(string text)
    {
        var tokens = new List<object>();
        var index = 0;
        while (index < text.Length)
        {
            var ch = text[index];
            if (char.IsWhiteSpace(ch))
            {
                index++;
                continue;
            }

            if (ch is '(' or ')' or '+' or '-' or '*' or '/' or '%')
            {
                tokens.Add(ch.ToString());
                index++;
                continue;
            }

            if (ch == '{')
            {
                var end = text.IndexOf('}', index + 1);
                if (end < 0 || !string.Equals(text[(index + 1)..end], "value", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("变量名无效");
                }

                tokens.Add(new VariableNode());
                index = end + 1;
                continue;
            }

            if (char.IsDigit(ch) || ch == '.')
            {
                var end = index + 1;
                while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.'))
                {
                    end++;
                }

                tokens.Add(new NumberNode(decimal.Parse(text[index..end], NumberStyles.Float, CultureInfo.InvariantCulture)));
                index = end;
                continue;
            }

            throw new ArgumentException("表达式包含无效字符");
        }

        return tokens;
    }

    private static Node ParseExpression(List<object> tokens, ref int position)
    {
        var left = ParseTerm(tokens, ref position);
        while (position < tokens.Count && tokens[position] is string token and ("+" or "-"))
        {
            position++;
            var right = ParseTerm(tokens, ref position);
            left = token == "+" ? new BinaryNode(left, right, (a, b) => a + b) : new BinaryNode(left, right, (a, b) => a - b);
        }

        return left;
    }

    private static Node ParseTerm(List<object> tokens, ref int position)
    {
        var left = ParseFactor(tokens, ref position);
        while (position < tokens.Count && tokens[position] is string token and ("*" or "/" or "%"))
        {
            position++;
            var right = ParseFactor(tokens, ref position);
            left = token switch
            {
                "*" => new BinaryNode(left, right, (a, b) => a * b),
                "/" => new BinaryNode(left, right, (a, b) => a / b),
                _ => new BinaryNode(left, right, (a, b) => a % b),
            };
        }

        return left;
    }

    private static Node ParseFactor(List<object> tokens, ref int position)
    {
        if (position >= tokens.Count)
        {
            throw new ArgumentException("表达式不完整");
        }

        if (tokens[position] is string token and ("+" or "-"))
        {
            position++;
            var value = ParseFactor(tokens, ref position);
            return token == "-" ? new UnaryNode(value) : value;
        }

        if (tokens[position] is Node node)
        {
            position++;
            return node;
        }

        if (tokens[position] is "(")
        {
            position++;
            var expression = ParseExpression(tokens, ref position);
            if (position >= tokens.Count || tokens[position] is not ")")
            {
                throw new ArgumentException("括号未闭合");
            }

            position++;
            return expression;
        }

        throw new ArgumentException("表达式语法无效");
    }

    #endregion

    #region 表达式节点

    private abstract class Node
    {
        public abstract decimal Evaluate(decimal sourceValue);
    }

    private sealed class NumberNode(decimal value) : Node
    {
        public override decimal Evaluate(decimal sourceValue) => value;
    }

    private sealed class VariableNode : Node
    {
        public override decimal Evaluate(decimal sourceValue) => sourceValue;
    }

    private sealed class UnaryNode(Node value) : Node
    {
        public override decimal Evaluate(decimal sourceValue) => -value.Evaluate(sourceValue);
    }

    private sealed class BinaryNode(Node left, Node right, Func<decimal, decimal, decimal> operation) : Node
    {
        public override decimal Evaluate(decimal sourceValue) => operation(left.Evaluate(sourceValue), right.Evaluate(sourceValue));
    }

    #endregion
}
