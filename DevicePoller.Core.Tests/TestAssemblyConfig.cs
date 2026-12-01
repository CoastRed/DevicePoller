using Xunit;

// Avalonia 控件(NavigationPage 等)持有进程级 Dispatcher 静态状态,
// 并行测试会互相干扰导致偶发失败,故程序集级禁用并行
[assembly: CollectionBehavior(DisableTestParallelization = true)]
