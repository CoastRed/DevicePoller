using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>监控点位行：点位定义、标签、实时值与行内写入同表展示</summary>
public sealed partial class MonitorPointRow : ViewModelBase
{
    private readonly List<string> _userTags = [];
    private bool _isNormalizingTags;

    /// <summary>所属连接名（作为首个标签展示，不可删除）；连接改名后由分组同步</summary>
    public string OwnerConnectionName { get; private set; }

    /// <summary>点位名称（行内可编辑，可为空）</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>从站号（点位属性，添加时确定）</summary>
    public byte SlaveId { get; }

    /// <summary>读取功能码（决定监控区与写入区）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>解码数据类型</summary>
    public RegisterDataType DataType { get; }

    /// <summary>区类型显示名（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string AreaDisplay { get; set; } = string.Empty;

    /// <summary>数据类型简称（构造时固定，如 short/int）</summary>
    public string TypeDisplay { get; }

    /// <summary>行内写入命令（由所属分组注入，寄存器区使用）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCommand { get; set; }

    /// <summary>线圈行快捷写 True 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCoilTrueCommand { get; set; }

    /// <summary>线圈行快捷写 False 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCoilFalseCommand { get; set; }

    /// <summary>寄存器行快捷写 1 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteRegisterOneCommand { get; set; }

    /// <summary>寄存器行快捷写 0 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteRegisterZeroCommand { get; set; }

    /// <summary>是否为可写线圈行（显示 True/False 快捷写入）</summary>
    public bool IsCoilWritable => FunctionCode == ModbusFunctionCode.ReadCoils;

    /// <summary>是否为可写寄存器行（保持寄存器区，显示写值输入）</summary>
    public bool IsRegisterWritable => FunctionCode == ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>行内读取一次命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? ReadOnceCommand { get; set; }

    /// <summary>行内删除命令（由所属分组注入）</summary>
    public IRelayCommand<MonitorPointRow?>? DeleteCommand { get; set; }

    /// <summary>带确认的删除命令（由所属分组注入，移动端详情页使用；桌面按钮仍绑 DeleteCommand 直接删除）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? RequestDeleteCommand { get; set; }

    /// <summary>所属分组（创建时注入；移动端详情页据此判断运行状态）</summary>
    public MonitorGroupViewModel? Owner { get; internal set; }

    /// <summary>标签变更后请求保存工程（由所属分组注入）</summary>
    public Action? SaveRequested { get; set; }

    /// <summary>监控值（未读取时为空；读取失败显示失败文案）</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    /// <summary>最近一轮读取是否失败（切换值列正常值/失败文案）</summary>
    [ObservableProperty]
    public partial bool IsValueFailed { get; set; }

    /// <summary>行内写入值输入（单值）</summary>
    [ObservableProperty]
    public partial string WriteValue { get; set; } = "0";

/// <summary>标签文本（逗号分隔；首个为连接名标签，编辑时自动保留）</summary>
    [ObservableProperty]
    public partial string TagsText { get; set; } = string.Empty;

    public MonitorPointRow(
        string ownerConnectionName,
        byte slaveId,
        string name,
        ModbusFunctionCode functionCode,
        ushort address,
        RegisterDataType dataType,
        IEnumerable<string>? userTags = null)
    {
        OwnerConnectionName = ownerConnectionName;
        SlaveId = slaveId;
        Name = name;
        FunctionCode = functionCode;
        Address = address;
        DataType = dataType;
        RefreshLocalization();
        TypeDisplay = RegisterDataTypeInfo.ShortName(dataType);
        if (userTags is not null)
        {
            _userTags.AddRange(userTags
                .Where(t => !string.IsNullOrWhiteSpace(t) && t != ownerConnectionName)
                .Distinct());
        }

        TagsText = FormatTags();
    }

    /// <summary>用户标签快照（不含连接名标签，供工程导出）</summary>
    public IReadOnlyList<string> UserTags
        => _userTags.ToArray();

    /// <summary>所属连接改名后同步归属名</summary>
    internal void RenameOwner(string connectionName) => OwnerConnectionName = connectionName;

    /// <summary>应用成功读取结果（UI 线程调用）</summary>
    public void Update(string value)
    {
        Value = value;
        IsValueFailed = false;
    }

    /// <summary>标记本轮读取失败（UI 线程调用）</summary>
    public void MarkReadFailed()
    {
        Value = LangStrings.Get("Mon_ReadFailed");
        IsValueFailed = true;
    }

    /// <summary>语言热切换后刷新区名与读取失败文案</summary>
    public void RefreshLocalization()
    {
        AreaDisplay = PollPointRow.GetAreaDisplay(FunctionCode);
        if (IsValueFailed)
        {
            Value = LangStrings.Get("Mon_ReadFailed");
        }
    }

    /// <summary>名称修改后请求保存工程（由所属分组注入）</summary>
    partial void OnNameChanged(string value)
        => SaveRequested?.Invoke();

    partial void OnTagsTextChanged(string value)
    {
        if (_isNormalizingTags)
        {
            return;
        }

        // 连接归属由分组展示，文本中剔除同名输入，只保留用户标签
        _userTags.Clear();
        _userTags.AddRange(value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != OwnerConnectionName)
            .Distinct());
        var formatted = FormatTags();
        if (formatted != value)
        {
            _isNormalizingTags = true;
            TagsText = formatted;
            _isNormalizingTags = false;
        }

        SaveRequested?.Invoke();
    }

    private string FormatTags()
        => string.Join(",", _userTags);
}
