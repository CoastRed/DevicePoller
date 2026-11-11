using System.Collections.ObjectModel;

namespace DevicePoller.ViewModels;

/// <summary>结果表格行</summary>
public sealed record RegisterRow(int Address, string Value, string Hex);

/// <summary>轮询监视行（含区类型列）</summary>
public sealed record MonitorRow(string Area, int Address, string Value, string Hex);

/// <summary>读写面板共享解析与行构造</summary>
internal static class RegisterPanelParse
{
    /// <summary>解析从站号/地址/数量（失败时输出默认值并返回 false）</summary>
    public static bool TryParseCommon(string slaveIdText, string startText, string countText, out byte slaveId, out ushort start, out ushort count)
    {
        slaveId = 0;
        start = 0;
        count = 0;
        if (!byte.TryParse(slaveIdText, out slaveId)
            || !ushort.TryParse(startText, out start)
            || !ushort.TryParse(countText, out count))
        {
            return false;
        }

        return true;
    }

    /// <summary>解析逗号分隔的写值</summary>
    public static bool TryParseValues(string text, out ushort[] values)
    {
        values = [];
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        values = new ushort[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!ushort.TryParse(parts[i], out values[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>线圈布尔数组 → 行集合</summary>
    public static RegisterRow[] ToRows(ushort start, ReadOnlySpan<bool> values)
    {
        var rows = new RegisterRow[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new RegisterRow(start + i, values[i] ? "True" : "False", string.Empty);
        }

        return rows;
    }

    /// <summary>寄存器数组 → 行集合</summary>
    public static RegisterRow[] ToRows(ushort start, ReadOnlySpan<ushort> values)
    {
        var rows = new RegisterRow[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new RegisterRow(start + i, values[i].ToString(), "0x" + values[i].ToString("X4"));
        }

        return rows;
    }
}

