using System.Globalization;
using System.Text;
using DevicePoller.Core.Configuration;

namespace DevicePoller.Core.History;

/// <summary>历史数据导出：一行一个采样，带 BOM 的 UTF-8；读取失败的采样值为空</summary>
public static class HistoryCsv
{
    private static readonly string[] ChineseHeader = ["时间", "连接名", "名称", "从站号", "功能码", "地址", "位号", "值", "单位"];
    private static readonly string[] EnglishHeader = ["Time", "Connection", "Name", "SlaveId", "FunctionCode", "Address", "Bit", "Value", "Unit"];

    /// <summary>边读边写，返回写出的采样数</summary>
    public static int Write(Stream stream, IEnumerable<HistorySample> samples, bool english)
    {
        using var writer = new StreamWriter(stream, new UTF8Encoding(true), 65536, leaveOpen: true);
        writer.Write(PointCsv.JoinRecord(english ? EnglishHeader : ChineseHeader));
        var count = 0;
        foreach (var (series, time, value) in samples)
        {
            writer.Write(PointCsv.JoinRecord(
            [
                time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                series.ConnectionName,
                series.Name,
                series.SlaveId.ToString(CultureInfo.InvariantCulture),
                PointCsv.FunctionNumber(series.FunctionCode).ToString(CultureInfo.InvariantCulture),
                series.Address.ToString(CultureInfo.InvariantCulture),
                series.BitIndex?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
                series.Unit,
            ]));
            count++;
        }

        return count;
    }
}
