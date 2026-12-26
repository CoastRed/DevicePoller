using System.Globalization;
using System.Text;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Configuration;

/// <summary>一个待导入的监控点位及其归属连接</summary>
public sealed record ImportedPoint(string ConnectionName, MonitorPointConfig Point);

/// <summary>无法导入的行：行号（表头为第 1 行）、原因资源键与出错内容</summary>
public sealed record PointCsvError(int Line, string ReasonKey, string Value);

/// <summary>解析结果；MissingColumns 非空时整个文件不可导入</summary>
public sealed record PointCsvResult(List<ImportedPoint> Points, List<PointCsvError> Errors, List<string> MissingColumns);

/// <summary>
/// 监控点位表 CSV：按表头名称识别列（中英文均可，忽略括号里的说明），地址为 0 基；
/// 读取兼容 UTF-8 与 GBK，导出为带 BOM 的 UTF-8
/// </summary>
public static class PointCsv
{
    #region 列定义

    private enum Column
    {
        Connection,
        Name,
        SlaveId,
        FunctionCode,
        Address,
        DataType,
        Tags,
        Scale,
        Offset,
        Unit,
        Decimals,
        BitIndex,
        EnumMap,
    }

    // 顺序与 Column 一致
    private static readonly (string Chinese, string English)[] Headers =
    [
        ("连接名", "Connection"),
        ("名称", "Name"),
        ("从站号", "SlaveId"),
        ("功能码(1-4)", "FunctionCode(1-4)"),
        ("地址(0基)", "Address(0-based)"),
        ("数据类型", "DataType"),
        ("标签", "Tags"),
        ("倍率", "Scale"),
        ("偏移", "Offset"),
        ("单位", "Unit"),
        ("小数位", "Decimals"),
        ("位号", "Bit"),
        ("枚举映射", "Labels"),
    ];

    private static readonly Column[] RequiredColumns =
        [Column.Connection, Column.SlaveId, Column.FunctionCode, Column.Address, Column.DataType];

    private static readonly char[] TagSeparators = [',', '，'];

    #endregion

    #region 导出

    /// <summary>导出点位表；points 为空时即为只含表头的模板</summary>
    public static byte[] Write(IEnumerable<ImportedPoint> points, bool english)
    {
        var builder = new StringBuilder();
        AppendRecord(builder, Headers.Select(header => english ? header.English : header.Chinese));
        foreach (var (connectionName, point) in points)
        {
            var transform = point.ToTransform();
            AppendRecord(builder,
            [
                connectionName,
                point.Name,
                point.SlaveId.ToString(CultureInfo.InvariantCulture),
                FunctionNumber(point.FunctionCode).ToString(CultureInfo.InvariantCulture),
                point.Address.ToString(CultureInfo.InvariantCulture),
                point.DataType.ToString(),
                string.Join(",", point.Tags),
                transform.Scale.ToString(CultureInfo.InvariantCulture),
                transform.Offset.ToString(CultureInfo.InvariantCulture),
                transform.Unit,
                transform.Decimals?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                transform.BitIndex?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                transform.EnumMap,
            ]);
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(builder.ToString())];
    }

    private static void AppendRecord(StringBuilder builder, IEnumerable<string> fields)
        => builder.Append(JoinRecord(fields));

    // 历史数据导出共用同一套转义规则
    internal static string JoinRecord(IEnumerable<string> fields)
        => string.Join(',', fields.Select(Quote)) + "\r\n";

    private static string Quote(string field)
        => field.AsSpan().IndexOfAny(",\"\r\n") < 0 ? field : $"\"{field.Replace("\"", "\"\"")}\"";

    #endregion

    #region 导入

    /// <summary>解析点位表；连接名不在 connectionNames 中的行记为错误</summary>
    public static PointCsvResult Parse(byte[] content, IReadOnlyCollection<string> connectionNames)
    {
        var result = new PointCsvResult([], [], []);
        var records = ReadRecords(Decode(content));
        var columns = records.Count == 0 ? [] : MapColumns(records[0].Fields);
        result.MissingColumns.AddRange(RequiredColumns
            .Where(column => !columns.ContainsKey(column))
            .Select(column => Headers[(int)column].Chinese));
        if (result.MissingColumns.Count > 0)
        {
            return result;
        }

        foreach (var (line, fields, unterminated) in records.Skip(1))
        {
            if (fields.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (unterminated)
            {
                result.Errors.Add(new PointCsvError(line, "Csv_ErrQuote", string.Empty));
                continue;
            }

            string Field(Column column)
                => columns.TryGetValue(column, out var index) && index < fields.Count ? fields[index] : string.Empty;

            if (TryReadPoint(Field, connectionNames, out var point, out var errorKey, out var value))
            {
                result.Points.Add(point);
            }
            else
            {
                result.Errors.Add(new PointCsvError(line, errorKey, value));
            }
        }

        return result;
    }

    private static bool TryReadPoint(
        Func<Column, string> field,
        IReadOnlyCollection<string> connectionNames,
        out ImportedPoint point,
        out string errorKey,
        out string value)
    {
        point = null!;
        var connectionName = field(Column.Connection).Trim();
        if (!connectionNames.Contains(connectionName))
        {
            return Fail("Csv_ErrConnection", connectionName, out errorKey, out value);
        }

        var slaveText = field(Column.SlaveId).Trim();
        if (!byte.TryParse(slaveText, NumberStyles.None, CultureInfo.InvariantCulture, out var slaveId))
        {
            return Fail("Csv_ErrSlaveId", slaveText, out errorKey, out value);
        }

        var functionText = field(Column.FunctionCode).Trim();
        if (ParseFunctionCode(functionText) is not { } functionCode)
        {
            return Fail("Csv_ErrFunction", functionText, out errorKey, out value);
        }

        var addressText = field(Column.Address).Trim();
        if (!ushort.TryParse(addressText, NumberStyles.None, CultureInfo.InvariantCulture, out var address))
        {
            return Fail("Csv_ErrAddress", addressText, out errorKey, out value);
        }

        var isBit = functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        var typeText = field(Column.DataType).Trim();
        var dataType = isBit ? RegisterDataType.Bool : ParseDataType(typeText);
        if (dataType is null || (!isBit && dataType == RegisterDataType.Bool))
        {
            return Fail("Csv_ErrDataType", typeText, out errorKey, out value);
        }

        if (!isBit && address + RegisterDataTypeInfo.RegisterCount(dataType.Value) - 1 > ushort.MaxValue)
        {
            return Fail("Csv_ErrAddress", addressText, out errorKey, out value);
        }

        var bitText = field(Column.BitIndex);
        if (!PointValueTransform.TryParse(
                field(Column.Scale), field(Column.Offset), field(Column.Unit), field(Column.Decimals), bitText, field(Column.EnumMap),
                out var transform, out var transformError))
        {
            return Fail(transformError, string.Empty, out errorKey, out value);
        }

        if (transform.BitIndex is not null && !PointValueTransform.SupportsBit(functionCode, dataType.Value))
        {
            return Fail("Val_BitType", bitText.Trim(), out errorKey, out value);
        }

        var config = new MonitorPointConfig
        {
            Name = field(Column.Name),
            SlaveId = slaveId,
            FunctionCode = functionCode,
            Address = address,
            DataType = dataType.Value,
            Tags = [.. field(Column.Tags).Split(TagSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
        };
        config.SetTransform(transform.Normalize(functionCode, dataType.Value));
        point = new ImportedPoint(connectionName, config);
        errorKey = value = string.Empty;
        return true;
    }

    private static bool Fail(string key, string content, out string errorKey, out string value)
    {
        errorKey = key;
        value = content;
        return false;
    }

    // 按下标对应 Modbus 读功能码 01～04；枚举值从 0 起，不能直接当功能码号用
    private static readonly ModbusFunctionCode[] ReadableCodes =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    internal static int FunctionNumber(ModbusFunctionCode code) => Array.IndexOf(ReadableCodes, code) + 1;

    private static ModbusFunctionCode? ParseFunctionCode(string text)
    {
        var isNumber = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        foreach (var code in ReadableCodes)
        {
            if (isNumber ? FunctionNumber(code) == number : string.Equals(code.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                return code;
            }
        }

        return null;
    }

    // 接受枚举名与表格里展示的简称（short / int 等）
    private static RegisterDataType? ParseDataType(string text)
    {
        foreach (var type in Enum.GetValues<RegisterDataType>())
        {
            if (string.Equals(type.ToString(), text, StringComparison.OrdinalIgnoreCase)
                || string.Equals(RegisterDataTypeInfo.ShortName(type), text, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        return null;
    }

    private static string Decode(byte[] content)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return MessageDataEncoder.GetEncoding(TextEncodingKind.Gbk).GetString(content);
        }
    }

    private static Dictionary<Column, int> MapColumns(List<string> header)
    {
        var columns = new Dictionary<Column, int>();
        for (var i = 0; i < header.Count; i++)
        {
            var name = StripHint(header[i]);
            for (var column = 0; column < Headers.Length; column++)
            {
                if (string.Equals(name, StripHint(Headers[column].Chinese), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, StripHint(Headers[column].English), StringComparison.OrdinalIgnoreCase))
                {
                    columns.TryAdd((Column)column, i);
                }
            }
        }

        return columns;
    }

    private static string StripHint(string header)
    {
        var index = header.AsSpan().IndexOfAny('(', '（');
        return (index < 0 ? header : header[..index]).Trim();
    }

    // 按 RFC 4180 拆分：引号内允许逗号与换行，两个引号表示一个引号
    private static List<(int Line, List<string> Fields, bool Unterminated)> ReadRecords(string text)
    {
        var records = new List<(int, List<string>, bool)>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var line = 1;
        var recordLine = 1;

        void EndRecord(bool unterminated)
        {
            fields.Add(field.ToString());
            field.Clear();
            records.Add((recordLine, fields, unterminated));
            fields = [];
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n')
            {
                line++;
            }

            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\n')
            {
                EndRecord(false);
                recordLine = line;
            }
            else if (c != '\r')
            {
                field.Append(c);
            }
        }

        if (quoted || field.Length > 0 || fields.Count > 0)
        {
            EndRecord(quoted);
        }

        return records;
    }

    #endregion
}
