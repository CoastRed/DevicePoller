using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels.Plc;

/// <summary>扫描结果行：从站扫描一行一个从站（无地址区间）；地址扫描一行一段连续可读地址</summary>
public sealed record ScanResultRow(byte SlaveId, ModbusFunctionCode FunctionCode, ushort? Start, ushort? End, byte? ExceptionCode)
{
    public int? Count => End - Start + 1;

    public string Note => Start is not null
        ? LangStrings.Get("Scan_Readable")
        : ExceptionCode is { } code
            ? LangStrings.Format("Scan_OnlineException", code)
            : LangStrings.Get("Scan_Online");
}
