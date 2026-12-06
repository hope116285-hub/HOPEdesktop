param(
    [Parameter(Mandatory=$true)][string]$OutPath
)

$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutPath) {
    Write-Host "[QR] Existing Alipay QR preserved: $OutPath"
    exit 0
}

$dir = Split-Path -Parent $OutPath
if (-not (Test-Path -LiteralPath $dir)) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
}

Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 360, 360
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::White)

$aliBlue = [System.Drawing.Color]::FromArgb(22, 119, 255)
$pen = New-Object System.Drawing.Pen $aliBlue, 6
$g.DrawRectangle($pen, 12, 12, 336, 336)

$brushBlue = New-Object System.Drawing.SolidBrush $aliBlue
$g.FillRectangle($brushBlue, 12, 12, 336, 54)

$fHeader = New-Object System.Drawing.Font 'Microsoft YaHei UI', 15, ([System.Drawing.FontStyle]::Bold)
$fSub = New-Object System.Drawing.Font 'Microsoft YaHei UI', 10.5, ([System.Drawing.FontStyle]::Regular)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center

$lblTitle = -join @([char]0x652F,[char]0x4ED8,[char]0x5B9D,[char]0x6536,[char]0x6B3E,[char]0x7801,[char]0x5360,[char]0x4F4D,[char]0x56FE)
$g.DrawString($lblTitle, $fHeader, [System.Drawing.Brushes]::White, (New-Object System.Drawing.PointF 180, 26), $sf)

# Decorative finder squares
$darkBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(30, 41, 59))
foreach ($pt in @(@(54,96), @(254,96), @(54,236))) {
    $g.FillRectangle($darkBrush, $pt[0], $pt[1], 52, 52)
    $g.FillRectangle([System.Drawing.Brushes]::White, ($pt[0]+10), ($pt[1]+10), 32, 32)
    $g.FillRectangle($brushBlue, ($pt[0]+18), ($pt[1]+18), 16, 16)
}

$lblBody = (-join @([char]0x8BF7,[char]0x66FF,[char]0x6362,[char]0x4E3A,[char]0x4F5C,[char]0x8005,[char]0x771F,[char]0x5B9E,[char]0x652F,[char]0x4ED8,[char]0x5B9D,[char]0x6536,[char]0x6B3E,[char]0x7801)) + "`nassets\alipay_qr.png"
$g.DrawString($lblBody, $fSub, $darkBrush, (New-Object System.Drawing.RectangleF 40, 174, 280, 62), $sf)

$bmp.Save($OutPath, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
Write-Host "[QR] Generated placeholder Alipay QR: $OutPath"
