param(
    [string]$Version = '1.0.1',
    [string]$Title = '光感微交互与内存优化升级',
    [string[]]$Notes = @(
        '优化光标追踪镜面高光响应速度与顺滑度',
        '新增 Apple Squircle 与 Google 多色几何矢量图标',
        '进一步降低系统托盘静默常驻工作集占用'
    ),
    [string]$BaseUrl = '',
    [string]$OutDir = (Join-Path (Split-Path -Parent $PSScriptRoot) 'demo_release')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'HOPEdesktop.exe'
$ico = Join-Path $root 'assets\aurabar.ico'

if (-not (Test-Path -LiteralPath $exe)) {
    throw "未找到 $exe，请先执行 build.ps1 编译程序。"
}

if (-not (Test-Path -LiteralPath $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
}
Get-ChildItem -LiteralPath $OutDir -Filter '*.zip' -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

$stage = Join-Path $OutDir '_pkg_stage'
if (Test-Path -LiteralPath $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Path (Join-Path $stage 'assets') -Force | Out-Null

Copy-Item -LiteralPath $exe -Destination (Join-Path $stage 'HOPEdesktop.exe') -Force
if (Test-Path -LiteralPath $ico) {
    Copy-Item -LiteralPath $ico -Destination (Join-Path $stage 'assets\aurabar.ico') -Force
}
$hopePng = Join-Path $root 'assets\hope_icon.png'
if (Test-Path -LiteralPath $hopePng) {
    Copy-Item -LiteralPath $hopePng -Destination (Join-Path $stage 'assets\hope_icon.png') -Force
}

$zipName = "HOPEdesktop_v$Version.zip"
$zipPath = Join-Path $OutDir $zipName
if (Test-Path -LiteralPath $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path "$stage\*" -DestinationPath $zipPath -Force
Remove-Item -Recurse -Force $stage

$sha = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$downloadUrl = if ([string]::IsNullOrWhiteSpace($BaseUrl)) { $zipName } else { ($BaseUrl.TrimEnd('/') + '/' + $zipName) }

$manifest = [ordered]@{
    version     = $Version
    releaseDate = (Get-Date -Format 'yyyy-MM-dd')
    title       = $Title
    changelog   = @($Notes)
    downloadUrl = $downloadUrl
    sha256      = $sha
    mandatory   = $false
}

$json = $manifest | ConvertTo-Json -Depth 4
$jsonPath = Join-Path $OutDir 'latest.json'
[System.IO.File]::WriteAllText($jsonPath, $json, (New-Object System.Text.UTF8Encoding $false))

Write-Host "[Release] Generated $zipPath" -ForegroundColor Green
Write-Host "[Release] SHA256: $sha" -ForegroundColor Cyan
Write-Host "[Release] Manifest: $jsonPath" -ForegroundColor Green
