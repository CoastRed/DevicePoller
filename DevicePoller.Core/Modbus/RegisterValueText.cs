using System.Globalization;

namespace DevicePoller.Core.Modbus;

/// <summary>寄存器写入值文本解析：按数据类型解析逗号分隔的数值文本（Bool 由调用方按位值处理）</summary>
public static class RegisterValueText
{
    /// <summary>解析逗号分隔的写值；解析结果按数据类型给出强类型数组（整数十进制，浮点用不变区域性）</summary>
    public static bool TryParse(string text, RegisterDataType dataType, out Array values)
    {
        values = Array.Empty<ushort>();
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        switch (dataType)
        {
            case RegisterDataType.Int16:
                {
                    var result = new short[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!short.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.UInt16:
                {
                    var result = new ushort[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!ushort.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Int32:
                {
                    var result = new int[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!int.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.UInt32:
                {
                    var result = new uint[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!uint.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Int64:
                {
                    var result = new long[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!long.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.UInt64:
                {
                    var result = new ulong[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!ulong.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Float32:
                {
                    var result = new float[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Float64:
                {
                    var result = new double[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            default:
                return false;
        }
    }
}