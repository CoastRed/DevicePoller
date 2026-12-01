# DevicePoller

## 多语言

- 资源底座：`DevicePoller/Localization/Strings.resx`（中文中性资源）与 `Strings.en.resx`
- XAML 使用 `{l:Localize {x:Static loc:StringsKeys.KeyName}}`
- C# 兼容查询继续使用 `LangStrings.Get/Format`，已跟随 ResXLocalization 当前文化
- 语言切换入口在「设置」页，选择后写入工程文件并在下次启动前恢复
- 功能码与数据类型枚举使用 `{l:LocalizeEnum}`，枚举键规则见 `LocalizationEnumKeys`

## 验证

```shell
dotnet build ./DevicePoller.Desktop/DevicePoller.Desktop.csproj
dotnet test ./DevicePoller.Core.Tests/DevicePoller.Core.Tests.csproj
dotnet build ./DevicePoller.Browser/DevicePoller.Browser.csproj
```