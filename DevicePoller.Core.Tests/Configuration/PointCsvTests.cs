using System.Text;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

public sealed class PointCsvTests
{
    private static readonly string[] Connections = ["PLC-A"];
    private const string Header = "连接名,名称,从站号,功能码,地址,数据类型,标签\r\n";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 导出再解析_全部字段一致(bool english)
    {
        var point = new MonitorPointConfig
        {
            Name = "炉温, \"一号\"\n备用",
            SlaveId = 3,
            FunctionCode = ModbusFunctionCode.ReadInputRegisters,
            Address = 120,
            DataType = RegisterDataType.Int16,
            Tags = ["产线A", "温度"],
            Scale = 0.1m,
            Offset = -40m,
            Unit = "℃",
            Decimals = 1,
            EnumMap = "0=停止, 1=运行",
        };
        var bit = new MonitorPointConfig { DataType = RegisterDataType.UInt16, BitIndex = 5 };

        var content = PointCsv.Write([new("PLC-A", point), new("PLC-A", bit)], english);
        var result = PointCsv.Parse(content, Connections);

        Assert.Equal(Encoding.UTF8.GetPreamble(), content[..3]);
        Assert.Empty(result.Errors);
        var loaded = result.Points[0].Point;
        Assert.Equal(point.Name, loaded.Name);
        Assert.Equal((point.SlaveId, point.FunctionCode, point.Address, point.DataType), (loaded.SlaveId, loaded.FunctionCode, loaded.Address, loaded.DataType));
        Assert.Equal(point.Tags, loaded.Tags);
        Assert.Equal(point.ToTransform(), loaded.ToTransform());
        Assert.Equal(5, result.Points[1].Point.BitIndex);
    }

    [Theory]
    [InlineData("1", ModbusFunctionCode.ReadCoils)]
    [InlineData("02", ModbusFunctionCode.ReadDiscreteInputs)]
    [InlineData("3", ModbusFunctionCode.ReadHoldingRegisters)]
    [InlineData("4", ModbusFunctionCode.ReadInputRegisters)]
    public void 功能码列_按Modbus功能码号读写(string number, ModbusFunctionCode expected)
    {
        var text = Header + "PLC-A,a,1," + number + ",0,Int16,\r\n";

        var point = Assert.Single(PointCsv.Parse(Encoding.UTF8.GetBytes(text), Connections).Points).Point;
        var exported = Encoding.UTF8.GetString(PointCsv.Write([new("PLC-A", point)], english: false));

        Assert.Equal(expected, point.FunctionCode);
        Assert.Contains($",1,{int.Parse(number)},0,", exported);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-8-bom")]
    [InlineData("gbk")]
    public void 编码_识别UTF8与GBK(string encoding)
    {
        var text = Header + "PLC-A,温度,1,3,0,short,\r\n";
        var bytes = encoding switch
        {
            "gbk" => MessageDataEncoder.GetEncoding(TextEncodingKind.Gbk).GetBytes(text),
            "utf-8-bom" => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)],
            _ => Encoding.UTF8.GetBytes(text),
        };

        var result = PointCsv.Parse(bytes, Connections);

        Assert.Equal("温度", Assert.Single(result.Points).Point.Name);
    }

    [Fact]
    public void 错误行_逐行给出行号与原因_合法行保留()
    {
        var text = Header
            + "PLC-X,a,1,3,0,Int16,\n"
            + "PLC-A,b,256,3,0,Int16,\n"
            + "PLC-A,c,1,6,0,Int16,\n"
            + "PLC-A,d,1,3,70000,Int16,\n"
            + "PLC-A,e,1,3,65535,Int32,\n"
            + "PLC-A,f,1,3,0,Bool,\n"
            + ",,,,,,\n"
            + "PLC-A,线圈,1,1,0,,\n";

        var result = PointCsv.Parse(Encoding.UTF8.GetBytes(text), Connections);

        Assert.Equal(
            [(2, "Csv_ErrConnection"), (3, "Csv_ErrSlaveId"), (4, "Csv_ErrFunction"), (5, "Csv_ErrAddress"), (6, "Csv_ErrAddress"), (7, "Csv_ErrDataType")],
            result.Errors.Select(e => (e.Line, e.ReasonKey)));
        var point = Assert.Single(result.Points).Point;
        Assert.Equal(RegisterDataType.Bool, point.DataType);
    }

    [Theory]
    [InlineData("0,,,,", "Val_Scale")]
    [InlineData("1,,,,3", "Val_BitType")]
    public void 换算列非法_记为错误行(string columns, string expected)
    {
        var text = "连接名,从站号,功能码,地址,数据类型,倍率,偏移,单位,小数位,位号\nPLC-A,1,3,0,Float32," + columns + "\n";

        var result = PointCsv.Parse(Encoding.UTF8.GetBytes(text), Connections);

        Assert.Equal(expected, Assert.Single(result.Errors).ReasonKey);
    }

    [Fact]
    public void 引号未闭合_记为错误而不是吞掉后续行()
    {
        var result = PointCsv.Parse(Encoding.UTF8.GetBytes(Header + "PLC-A,\"坏行,1,3,0,Int16,\n"), Connections);

        Assert.Equal("Csv_ErrQuote", Assert.Single(result.Errors).ReasonKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("名称,地址\nA,1\n")]
    public void 缺少必需列_整个文件不可导入(string text)
    {
        var result = PointCsv.Parse(Encoding.UTF8.GetBytes(text), Connections);

        Assert.Contains("连接名", result.MissingColumns);
        Assert.Empty(result.Points);
    }

    [Fact]
    public void 模板_只含表头()
    {
        var result = PointCsv.Parse(PointCsv.Write([], english: false), Connections);

        Assert.Empty(result.MissingColumns);
        Assert.Empty(result.Points);
        Assert.Empty(result.Errors);
    }
}
