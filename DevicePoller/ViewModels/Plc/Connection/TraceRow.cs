using DevicePoller.Core.Logging;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels.Plc;

/// <summary>通讯记录表格行；文案在构造时按当前语言生成</summary>
public sealed class TraceRow(CommunicationRecord record)
{
    public CommunicationRecord Record { get; } = record;

    public string TimeText { get; } = record.Timestamp.ToString("HH:mm:ss.fff");

    public string DirectionText { get; } = LangStrings.Get(record.IsWrite ? "Trace_Write" : "Trace_Read");

    public int SlaveId => Record.SlaveId;

    public string FunctionText => Record.Function.ToString("D2");

    public int Address => Record.Address;

    public int Count => Record.Count;

    public long ElapsedMilliseconds => Record.ElapsedMilliseconds;

    public bool IsFailed => Record.Error is not null;

    public string ResultText { get; } = record.Error is null
        ? LangStrings.Get("Trace_Ok")
        : record.ExceptionCode is { } code
            ? LangStrings.Format("Trace_Exception", code, record.Error)
            : record.Error;
}
