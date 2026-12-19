# 从桌面端图标生成移动端图标资源（改动 DevicePoller/Assets/Icon.png 或 app-icon.svg 后重新运行）
# 用法：.\scripts\generate-app-icons.ps1
#   Android：Resources/mipmap-*/icon.png 为各密度的传统启动器图标（Android 8 以下与系统回退使用，取自桌面端 1024 母图）；
#           根目录 Icon.png 为闪屏用的位图（Android 12 以下经 splash_screen.xml 居中显示）
#   iOS：Assets.xcassets/AppIcon.appiconset/icon-1024.png，按 app-icon.svg 的几何参数绘制成不带圆角、无透明通道的正方形
#         （iOS 由系统统一裁圆角，App Store 拒绝带 Alpha 的图标；SVG 的圆角在母图里是透明的，无法直接复用）
#   Android 8+ 的自适应图标（渐变背景 + 矢量前景）不在此生成，见 Resources/drawable/icon_background.xml 与 icon_foreground.xml
# 依赖 Windows 自带的 System.Drawing，无需额外安装
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$masterPath = Join-Path $root "DevicePoller/Assets/Icon.png"
$androidDir = Join-Path $root "DevicePoller.Android"
$iosIconDir = Join-Path $root "DevicePoller.iOS/Assets.xcassets/AppIcon.appiconset"

function New-RoundedRectPath([float]$size, [float]$radius) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = 2 * $radius
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($size - $d, 0, $d, $d, 270, 90)
    $path.AddArc($size - $d, $size - $d, $d, $d, 0, 90)
    $path.AddArc(0, $size - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

# 按 app-icon.svg（viewBox 512）的几何参数绘制：渐变底、白色脉冲折线、橙色节点
function New-IconBitmap([int]$size, [bool]$square) {
    $scale = $size / 512.0
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

    $blue = [System.Drawing.ColorTranslator]::FromHtml("#1D4ED8")
    $lightBlue = [System.Drawing.ColorTranslator]::FromHtml("#3B82F6")
    $orange = [System.Drawing.ColorTranslator]::FromHtml("#F59E0B")
    # 渐变从左上到右下，与 SVG 的 x1=0 y1=0 x2=1 y2=1 一致
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(0, 0), [System.Drawing.PointF]::new($size, $size), $blue, $lightBlue)
    if ($square) {
        $g.FillRectangle($brush, 0, 0, $size, $size)
    }
    else {
        $shape = New-RoundedRectPath $size (112 * $scale)
        $g.FillPath($brush, $shape)
        $shape.Dispose()
    }
    $brush.Dispose()

    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, 34 * $scale)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $points = [System.Drawing.PointF[]]@(foreach ($p in @(@(92, 256), @(168, 256), @(206, 172), @(258, 344), @(302, 212), @(340, 256), @(420, 256))) {
        [System.Drawing.PointF]::new($p[0] * $scale, $p[1] * $scale)
    })
    $g.DrawLines($pen, $points)
    $pen.Dispose()

    $r = 26 * $scale
    $cx = 206 * $scale
    $cy = 172 * $scale
    $nodeBrush = [System.Drawing.SolidBrush]::new($orange)
    $g.FillEllipse($nodeBrush, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
    $nodeBrush.Dispose()
    $nodePen = [System.Drawing.Pen]::new($blue, 8 * $scale)
    $g.DrawEllipse($nodePen, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
    $nodePen.Dispose()

    $g.Dispose()
    return $bmp
}

function Save-Png([System.Drawing.Bitmap]$bmp, [string]$path, [bool]$opaque) {
    New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
    if ($opaque) {
        # 转成 24 位 RGB，去掉 Alpha 通道
        $rgb = [System.Drawing.Bitmap]::new($bmp.Width, $bmp.Height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $g = [System.Drawing.Graphics]::FromImage($rgb)
        $g.DrawImageUnscaled($bmp, 0, 0)
        $g.Dispose()
        $rgb.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $rgb.Dispose()
    }
    else {
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    Write-Host "已生成：$path" -ForegroundColor Green
}

# 从桌面端母图高质量缩放（SourceCopy 避免透明边缘插值发黑）
function Resize-Master([System.Drawing.Bitmap]$master, [int]$size, [string]$path) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($master, 0, 0, $size, $size)
    $g.Dispose()
    Save-Png $bmp $path $false
    $bmp.Dispose()
}

if (-not (Test-Path $masterPath)) { Write-Error "未找到桌面端图标母图：$masterPath"; exit 1 }
$master = [System.Drawing.Bitmap]::new($masterPath)
try {
    # Android 传统启动器图标：48dp 基准 × 各密度倍数
    foreach ($dpi in @(@("mdpi", 48), @("hdpi", 72), @("xhdpi", 96), @("xxhdpi", 144), @("xxxhdpi", 192))) {
        Resize-Master $master $dpi[1] (Join-Path $androidDir "Resources/mipmap-$($dpi[0])/icon.png")
    }
    # Android 12 以下的闪屏图标（splash_screen.xml 以 120dp 居中显示，512px 足够覆盖高密度屏）
    Resize-Master $master 512 (Join-Path $androidDir "Icon.png")

    # iOS App Store 图标：1024×1024，无圆角、无 Alpha
    $square = New-IconBitmap 1024 $true
    Save-Png $square (Join-Path $iosIconDir "icon-1024.png") $true
    $square.Dispose()

    # 校验：用同样几何参数带圆角渲染一张 1024 图，与桌面端母图逐像素比对，确认两者是同一套设计
    $check = New-IconBitmap 1024 $false
    $diff = 0.0; $count = 0
    for ($y = 0; $y -lt 1024; $y += 4) {
        for ($x = 0; $x -lt 1024; $x += 4) {
            $a = $master.GetPixel($x, $y); $b = $check.GetPixel($x, $y)
            if ($a.A -eq 255 -and $b.A -eq 255) {
                $diff += [Math]::Abs($a.R - $b.R) + [Math]::Abs($a.G - $b.G) + [Math]::Abs($a.B - $b.B); $count++
            }
        }
    }
    $check.Dispose()
    Write-Host ("几何参数与桌面端母图的平均像素差：{0:N1}（越小越一致，<10 可视为同一设计）" -f ($diff / [Math]::Max(1, $count)))
}
finally {
    $master.Dispose()
}