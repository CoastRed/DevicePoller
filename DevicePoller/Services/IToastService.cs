namespace DevicePoller.Services;

/// <summary>Toast 提示服务接口（即时反馈类提示，不写入接收区日志）</summary>
public interface IToastService
{
    /// <summary>显示错误提示</summary>
    /// <param name="message">提示内容</param>
    void ShowError(string message);

    /// <summary>显示成功提示</summary>
    /// <param name="message">提示内容</param>
    void ShowSuccess(string message);
}