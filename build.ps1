$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'

if (-not (Test-Path -LiteralPath $csc)) {
    throw "未找到 .NET 4.8 编译器: $csc"
}

Write-Host '[1/5] Generating Gezhi AuraBar Studio icon (assets\aurabar.ico)...' -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\Make-BrandIcon.ps1') -OutPath (Join-Path $root 'assets\aurabar.ico')
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed' }

Write-Host '[2/5] Stopping running HOPEdesktop / AuraBarStudio & compiling (.NET 4.8 x64, C# 5.0)...' -ForegroundColor Cyan
Stop-Process -Name HOPEdesktop -Force -ErrorAction SilentlyContinue
Stop-Process -Name AuraBarStudio -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250

$srcFiles = @(
    'src\AssemblyInfo.cs',
    'src\OsCompatEngine.cs',
    'src\SecurityGuard.cs',
    'src\ThemeSystem.cs',
    'src\MonetizationEngine.cs',
    'src\VectorIcons.cs',
    'src\TaskbarEngine.cs',
    'src\MusicEngine.cs',
    'src\MusicPlayerPickerWindow.cs',
    'src\FocusManager.cs',
    'src\FocusLockWindow.cs',
    'src\WallpaperEngine.cs',
    'src\WallpaperStudioView.cs',
    'src\CommunityEngine.cs',
    'src\CommunityBoardView.cs',
    'src\SupportSponsorWindow.cs',
    'src\MouseFeedbackOverlay.cs',
    'src\DesktopZenEngine.cs',
    'src\WindowFxEngine.cs',
    'src\DesktopAmbientWidget.cs',
    'src\ImeHintOverlay.cs',
    'src\DesktopInitWindow.cs',
    'src\AuraDockWindow.cs',
    'src\UpdateManager.cs',
    'src\DontClickEasterEgg.cs',
    'src\MainWindow.cs',
    'src\Program.cs'
) | ForEach-Object { "`"$(Join-Path $root $_)`"" }

$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs = @(
    "`"$wpf\PresentationCore.dll`"",
    "`"$wpf\PresentationFramework.dll`"",
    "`"$wpf\WindowsBase.dll`"",
    'System.Xaml.dll',
    'System.Drawing.dll',
    'System.Security.dll',
    'System.Windows.Forms.dll',
    'System.Web.Extensions.dll',
    'System.Net.Http.dll',
    'System.IO.Compression.dll',
    'System.IO.Compression.FileSystem.dll',
    "`"$fw\System.Runtime.dll`"",
    "`"$fw\System.Runtime.WindowsRuntime.dll`"",
    "`"$fw\System.Runtime.InteropServices.WindowsRuntime.dll`"",
    '"C:\Windows\System32\WinMetadata\Windows.Foundation.winmd"',
    '"C:\Windows\System32\WinMetadata\Windows.Media.winmd"'
) | ForEach-Object { "/r:$_" }

$outExe = Join-Path $root 'HOPEdesktop.exe'
$icoPath = Join-Path $root 'assets\aurabar.ico'
$manifestPath = Join-Path $root 'assets\app.manifest'
$qrPath = Join-Path $root 'assets\alipay_qr.png'
$wxQrPath = Join-Path $root 'assets\wechat_qr.png'
if (-not (Test-Path -LiteralPath $qrPath)) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\Make-PlaceholderQR.ps1') -OutPath $qrPath
}

function Invoke-BuildExe([string]$TargetOut, [string[]]$ExtraDefines) {
    $args = @(
        '/nologo',
        '/target:winexe',
        '/platform:x64',
        '/optimize+',
        '/debug-',
        '/codepage:65001',
        "/win32icon:`"$icoPath`"",
        "/win32manifest:`"$manifestPath`"",
        "/out:`"$TargetOut`""
    )
    if ($ExtraDefines -and $ExtraDefines.Count -gt 0) {
        $args += ($ExtraDefines | ForEach-Object { "/define:$_" })
    }
    $args += $refs
    $args += $srcFiles
    $p = Start-Process -FilePath $csc -ArgumentList ($args -join ' ') -WorkingDirectory $root -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) {
        throw "csc.exe failed for $TargetOut with exit code $($p.ExitCode)"
    }
}

Invoke-BuildExe -TargetOut $outExe -ExtraDefines @()
$exeKb = [Math]::Round((Get-Item -LiteralPath $outExe).Length / 1KB, 1)
Write-Host "[2/5] Built HOPEdesktop.exe ($exeKb KB)" -ForegroundColor Green

Write-Host '[3/5] Generating demo update feed (demo_release\latest.json v3.0.1)...' -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\Publish-Release.ps1') -Version '3.0.1' -OutDir (Join-Path $root 'demo_release')
if ($LASTEXITCODE -ne 0) { throw 'Demo release generation failed' }

Write-Host '[4/5] Building Win11 & Win10 dedicated editions + SHA256SUMS...' -ForegroundColor Cyan
$distDir = Join-Path $root 'dist'
$stageWin11 = Join-Path $distDir '_stage_win11'
$stageWin10 = Join-Path $distDir '_stage_win10'
$zipWin11 = Join-Path $distDir 'HOPEdesktop_v3.0.0_Win11_x64.zip'
$zipWin10 = Join-Path $distDir 'HOPEdesktop_v3.0.0_Win10_x64.zip'

foreach ($d in @($stageWin11, $stageWin10)) {
    if (Test-Path -LiteralPath $d) { Remove-Item -Recurse -Force $d }
    New-Item -ItemType Directory -Path (Join-Path $d 'assets') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $d 'demo_release') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $d 'tools') -Force | Out-Null
    Copy-Item -LiteralPath $icoPath -Destination (Join-Path $d 'assets\aurabar.ico') -Force
    $hopePng = Join-Path $root 'assets\hope_icon.png'
    if (Test-Path -LiteralPath $hopePng) {
        Copy-Item -LiteralPath $hopePng -Destination (Join-Path $d 'assets\hope_icon.png') -Force
    }
    Copy-Item -LiteralPath $qrPath -Destination (Join-Path $d 'assets\alipay_qr.png') -Force
    if (Test-Path -LiteralPath $wxQrPath) {
        Copy-Item -LiteralPath $wxQrPath -Destination (Join-Path $d 'assets\wechat_qr.png') -Force
    }
    Copy-Item -LiteralPath (Join-Path $root 'tools\Install-AuraBar.bat') -Destination (Join-Path $d '安装HOPEdesktop.bat') -Force
    Copy-Item -LiteralPath (Join-Path $root 'tools\Uninstall-AuraBar.bat') -Destination (Join-Path $d '卸载HOPEdesktop.bat') -Force
    Copy-Item -Path (Join-Path $root 'demo_release\*') -Destination (Join-Path $d 'demo_release') -Force
    Copy-Item -LiteralPath (Join-Path $root 'tools\Publish-Release.ps1') -Destination (Join-Path $d 'tools\Publish-Release.ps1') -Force
}

Invoke-BuildExe -TargetOut (Join-Path $stageWin11 'HOPEdesktop.exe') -ExtraDefines @('TARGET_WIN11')
Invoke-BuildExe -TargetOut (Join-Path $stageWin10 'HOPEdesktop.exe') -ExtraDefines @('TARGET_WIN10')

if (Test-Path -LiteralPath $zipWin11) { Remove-Item -Force $zipWin11 }
if (Test-Path -LiteralPath $zipWin10) { Remove-Item -Force $zipWin10 }
Compress-Archive -Path "$stageWin11\*" -DestinationPath $zipWin11 -Force
Compress-Archive -Path "$stageWin10\*" -DestinationPath $zipWin10 -Force

$h11 = (Get-FileHash -LiteralPath $zipWin11 -Algorithm SHA256).Hash.ToLowerInvariant()
$h10 = (Get-FileHash -LiteralPath $zipWin10 -Algorithm SHA256).Hash.ToLowerInvariant()
$hExe = (Get-FileHash -LiteralPath $outExe -Algorithm SHA256).Hash.ToLowerInvariant()
$sumLines = @(
    "$h11  HOPEdesktop_v3.0.0_Win11_x64.zip",
    "$h10  HOPEdesktop_v3.0.0_Win10_x64.zip",
    "$hExe  HOPEdesktop.exe"
)
Set-Content -LiteralPath (Join-Path $distDir 'SHA256SUMS.txt') -Value $sumLines -Encoding UTF8
Write-Host "[4/5] Built Win11 + Win10 packages and dist\SHA256SUMS.txt" -ForegroundColor Green

Write-Host '[5/5] Running headless self-check & landing Desktop shortcut...' -ForegroundColor Cyan
$pCheck = Start-Process -FilePath $outExe -ArgumentList '--self-check' -WorkingDirectory $root -Wait -PassThru
if ($pCheck.ExitCode -ne 0) { throw "Self-check failed with exit code $($pCheck.ExitCode)" }

$pSc = Start-Process -FilePath $outExe -ArgumentList '--create-shortcut' -WorkingDirectory $root -Wait -PassThru
if ($pSc.ExitCode -ne 0) { throw "Shortcut creation failed with exit code $($pSc.ExitCode)" }

Get-Content -LiteralPath (Join-Path $root 'aurabar_self_check.log')
