param(
    [string]$OutPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'assets\aurabar.ico'),
    [string]$PngOutPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'assets\hope_icon.png')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$rootDir = Split-Path -Parent $PSScriptRoot
$outDir = Split-Path -Parent $OutPath
if (-not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}
$pngDir = Split-Path -Parent $PngOutPath
if (-not (Test-Path -LiteralPath $pngDir)) {
    New-Item -ItemType Directory -Path $pngDir -Force | Out-Null
}

function New-SquirclePath ([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    [float]$d = $r * 2.0
    if ($d -le 1.0) {
        $rect = New-Object System.Drawing.RectangleF($x, $y, $w, $h)
        $gp.AddRectangle($rect)
        return $gp
    }
    $gp.AddArc($x, $y, $d, $d, 180, 90)
    $gp.AddArc(($x + $w - $d), $y, $d, $d, 270, 90)
    $gp.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, 0, 90)
    $gp.AddArc($x, ($y + $h - $d), $d, $d, 90, 90)
    $gp.CloseFigure()
    return $gp
}

$masterPath = Join-Path $rootDir 'assets\hope_icon_master.jpg'
$masterBmp = $null
$cropRect = $null

if (Test-Path -LiteralPath $masterPath) {
    $masterBmp = New-Object System.Drawing.Bitmap($masterPath)
    $mw = $masterBmp.Width
    $mh = $masterBmp.Height
    $cx = [int]($mw / 2)
    $cy = [int]($mh / 2)

    $minX = $cx; $maxX = $cx; $minY = $cy
    for ($x = 0; $x -lt $mw; $x++) {
        $p = $masterBmp.GetPixel($x, $cy)
        if (([int]$p.B - [int]$p.R) -gt 20 -or $p.R -lt 185) {
            if ($x -lt $minX) { $minX = $x }
            if ($x -gt $maxX) { $maxX = $x }
        }
    }
    for ($y = 0; $y -lt $cy; $y++) {
        $p = $masterBmp.GetPixel($cx, $y)
        if (([int]$p.B - [int]$p.R) -gt 20 -or $p.R -lt 185) {
            if ($y -lt $minY) { $minY = $y }
        }
    }
    $rawSpan = $maxX - $minX
    if ($rawSpan -gt [int]($mw * 0.35) -and $rawSpan -lt $mw) {
        $pad = 2
        $side = $rawSpan - ($pad * 2)
        $cropX = $minX + $pad
        $cropY = $minY + $pad
        if ($cropX + $side -le $mw -and $cropY + $side -le $mh) {
            $cropRect = New-Object System.Drawing.Rectangle($cropX, $cropY, $side, $side)
        }
    }
    if ($null -eq $cropRect) {
        $sFallback = [int]([Math]::Min($mw, $mh) * 0.60)
        $cropRect = New-Object System.Drawing.Rectangle(([int](($mw - $sFallback) / 2)), ([int](($mh - $sFallback) / 2)), $sFallback, $sFallback)
    }
}

function Render-IconBitmap ([int]$sz) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    [float]$m = $sz * 0.055
    [float]$w = $sz - 2.0 * $m
    [float]$r = $w * 0.225
    $bgPath = New-SquirclePath $m $m $w $w $r

    if ($null -ne $masterBmp -and $null -ne $cropRect) {
        $g.SetClip($bgPath)
        $dstRect = New-Object System.Drawing.RectangleF($m, $m, $w, $w)
        $g.DrawImage($masterBmp, $dstRect, [System.Drawing.RectangleF]$cropRect, [System.Drawing.GraphicsUnit]::Pixel)
        $g.ResetClip()

        if ($sz -ge 24) {
            [float]$rimW = [Math]::Max(1.0, $sz * 0.018)
            $rimPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(72, 255, 255, 255), $rimW)
            $g.DrawPath($rimPen, $bgPath)
            $rimPen.Dispose()
        }
    }
    else {
        # Fallback pure vector Linear-style overlapping frosted glass windows
        $bgRect = New-Object System.Drawing.RectangleF($m, $m, $w, $w)
        $cTop = [System.Drawing.Color]::FromArgb(255, 56, 189, 248)
        $cBot = [System.Drawing.Color]::FromArgb(255, 79, 70, 229)
        $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($bgRect, $cTop, $cBot, [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal)
        $g.FillPath($bgBrush, $bgPath)
        $bgBrush.Dispose()

        $p1 = New-SquirclePath ($m + $w * 0.18) ($m + $w * 0.18) ($w * 0.48) ($w * 0.44) ($w * 0.10)
        $b1 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(170, 240, 249, 255))
        $g.FillPath($b1, $p1); $p1.Dispose(); $b1.Dispose()

        $p2 = New-SquirclePath ($m + $w * 0.34) ($m + $w * 0.38) ($w * 0.48) ($w * 0.44) ($w * 0.10)
        $b2 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(225, 255, 255, 255))
        $g.FillPath($b2, $p2); $p2.Dispose(); $b2.Dispose()
    }

    $bgPath.Dispose()
    $g.Dispose()
    return $bmp
}

function Render-IconPngBytes ([int]$sz) {
    $bmp = Render-IconBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $bytes = $ms.ToArray()
    $ms.Dispose()
    return ,$bytes
}

# Export 256px crisp PNG for runtime WPF UI
$pngBmp = Render-IconBitmap 256
$pngBmp.Save($PngOutPath, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBmp.Dispose()

$sizes = @(16, 32, 48, 64, 256)
$images = @()
foreach ($s in $sizes) {
    $images += ,(Render-IconPngBytes $s)
}

if ($null -ne $masterBmp) { $masterBmp.Dispose() }

$fs = New-Object System.IO.FileStream($OutPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

[uint32]$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $data = $images[$i]
    $bDim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($bDim)
    $bw.Write($bDim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length)
    $bw.Write($offset)
    $offset += [uint32]$data.Length
}
for ($i = 0; $i -lt $images.Count; $i++) {
    $bw.Write($images[$i])
}
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
Write-Host "[Icon] Generated Option-B multi-res icon: $OutPath ($((Get-Item -LiteralPath $OutPath).Length) bytes) + $PngOutPath" -ForegroundColor Green
