namespace DevicePoller.Services;

/// <summary>剪贴板服务接口（复制日志内容等即时操作）</summary>
public interface IClipboardService
{
    /// <summary>写入文本到系统剪贴板</summary>
    /// <param name="text">文本内容</param>
    void SetText(string text);
}