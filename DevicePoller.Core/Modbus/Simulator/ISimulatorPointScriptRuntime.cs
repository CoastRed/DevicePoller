namespace DevicePoller.Core.Modbus.Simulator;

/// <summary>脚本引擎读取点位时的类型化快照</summary>
public sealed record SimulatorScriptPointSnapshot(SimulatorPointKey Key, decimal Value);

/// <summary>脚本引擎访问虚拟 PLC 点位值的运行时桥接接口</summary>
public interface ISimulatorPointScriptRuntime
{
    /// <summary>虚拟 PLC 是否运行中</summary>
    bool IsRunning { get; }

    /// <summary>按点位键读取当前类型化值</summary>
    bool TryGetPoint(SimulatorPointKey key, out SimulatorScriptPointSnapshot point);

    /// <summary>校验目标点位存在且值可按数据类型写入</summary>
    bool CanWritePoint(SimulatorPointKey key, decimal value);

    /// <summary>写入目标点位；运行期失败返回 false</summary>
    bool TryWritePoint(SimulatorPointKey key, decimal value, out decimal oldValue, out decimal newValue);

    /// <summary>向模拟器界面报告脚本错误</summary>
    void ReportFailure(string message);

    /// <summary>通知界面刷新与工程保存</summary>
    void RaiseChanged();
}

