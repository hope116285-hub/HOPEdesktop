param(
    [Parameter(Mandatory=$true)][string]$SourceImage,
    [switch]$Rebuild
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $SourceImage)) {
    throw "Source image not found: $SourceImage"
}

$root = Split-Path -Parent $PSScriptRoot
$dst = Join-Path $root 'assets\alipay_qr.png'
$dir = Split-Path -Parent $dst
if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

Add-Type -AssemblyName System.Drawing
$img = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath $SourceImage))
try {
    $img.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $img.Dispose()
}

Write-Host "[Alipay QR] Saved real QR to $dst" -ForegroundColor Green
if ($Rebuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
}
