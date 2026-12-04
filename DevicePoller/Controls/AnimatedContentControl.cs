using System.Threading;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace DevicePoller.Controls;

/// <summary>
/// 页面内容切换控件：内容变化或首次挂载时播放淡入入场动画
/// </summary>
public class AnimatedContentControl : ContentControl
{
    #region 字段与构造

    private static readonly Animation PageInAnimation = CreatePageInAnimation();

    private CancellationTokenSource? _cancellationTokenSource;

    /// <summary>默认透明背景，避免控件主题底色遮挡页面卡片分层（使用处仍可显式覆盖）</summary>
    public AnimatedContentControl()
    {
        Background = Brushes.Transparent;
    }

    #endregion

    #region 生命周期

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContentProperty)
        {
            PlayPageInAnimation();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PlayPageInAnimation();
    }

    #endregion

    #region 私有辅助

    private void PlayPageInAnimation()
    {
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource = new CancellationTokenSource();
        _ = PageInAnimation.RunAsync(this, cancellationToken: _cancellationTokenSource.Token);
    }

    private static Animation CreatePageInAnimation() => new()
    {
        Duration = TimeSpan.FromMilliseconds(280),
        Easing = new CubicEaseOut(),
        Children =
        {
            new KeyFrame
            {
                Cue = new Cue(0.0),
                Setters =
                {
                    new Setter { Property = Visual.OpacityProperty, Value = 0d },
                },
            },
            new KeyFrame
            {
                Cue = new Cue(1.0),
                Setters =
                {
                    new Setter { Property = Visual.OpacityProperty, Value = 1d },
                },
            },
        },
    };

    #endregion
}