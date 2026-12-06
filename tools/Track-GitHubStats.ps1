[CmdletBinding()]
param(
    [string]$Repo = "hope116285-hub/HOPEdesktop",
    [switch]$Json
)

$ErrorActionPreference = "Stop"

function Resolve-GhExe {
    $cmd = Get-Command gh -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidates = @(
        "$env:ProgramFiles\GitHub CLI\gh.exe",
        "$env:LOCALAPPDATA\Programs\GitHub CLI\bin\gh.exe",
        "$env:LOCALAPPDATA\Programs\GitHub CLI\gh.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    throw "未找到 GitHub CLI (gh.exe)。请先执行 winget install --id GitHub.cli 并完成 gh auth login。"
}

$gh = Resolve-GhExe
& $gh auth status | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "GitHub CLI 尚未登录，请先运行: gh auth login --hostname github.com --git-protocol https --scopes repo,workflow"
}

$repoInfo = (& $gh api "repos/$Repo") | ConvertFrom-Json
$views = (& $gh api "repos/$Repo/traffic/views") | ConvertFrom-Json
$clones = (& $gh api "repos/$Repo/traffic/clones") | ConvertFrom-Json
$referrers = (& $gh api "repos/$Repo/traffic/popular/referrers") | ConvertFrom-Json
$paths = (& $gh api "repos/$Repo/traffic/popular/paths") | ConvertFrom-Json
$releases = (& $gh api "repos/$Repo/releases?per_page=50") | ConvertFrom-Json

$totalDownloads = 0L
$releaseSummary = @()
foreach ($rel in ($releases | Sort-Object created_at -Descending)) {
    $relSum = 0L
    $assetsOut = @()
    foreach ($asset in $rel.assets) {
        $relSum += [int64]$asset.download_count
        $assetsOut += [PSCustomObject]@{
            Name      = $asset.name
            SizeMB    = [Math]::Round(([double]$asset.size / 1MB), 2)
            Downloads = [int64]$asset.download_count
        }
    }
    $totalDownloads += $relSum
    $releaseSummary += [PSCustomObject]@{
        Tag       = $rel.tag_name
        Published = $rel.published_at
        Downloads = $relSum
        Assets    = $assetsOut
    }
}

$snapshot = [PSCustomObject]@{
    TimestampUtc     = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    Repo             = $Repo
    Stars            = $repoInfo.stargazers_count
    Forks            = $repoInfo.forks_count
    OpenIssues       = $repoInfo.open_issues_count
    TotalDownloads   = $totalDownloads
    Views14d         = $views.count
    UniqueVisitors14d = $views.uniques
    Clones14d        = $clones.count
    UniqueCloners14d = $clones.uniques
    TopReferrers     = $referrers
    TopPaths         = $paths
    Releases         = $releaseSummary
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$logCsv = Join-Path $repoRoot "analytics\local_traffic_log.csv"
if (-not (Test-Path (Split-Path -Parent $logCsv))) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $logCsv) | Out-Null
}
if (-not (Test-Path $logCsv)) {
    "timestamp_utc,stars,forks,total_downloads,views_14d,unique_visitors_14d,clones_14d,unique_cloners_14d" | Set-Content -Path $logCsv -Encoding UTF8
}
"$($snapshot.TimestampUtc),$($snapshot.Stars),$($snapshot.Forks),$($snapshot.TotalDownloads),$($snapshot.Views14d),$($snapshot.UniqueVisitors14d),$($snapshot.Clones14d),$($snapshot.UniqueCloners14d)" | Add-Content -Path $logCsv -Encoding UTF8

if ($Json) {
    $snapshot | ConvertTo-Json -Depth 6
    exit 0
}

Write-Host ""
Write-Host "================ HOPEdesktop 实时揽客与下载监控 ================" -ForegroundColor Cyan
Write-Host ("仓库地址     : https://github.com/{0}" -f $Repo)
Write-Host ("采样时间(UTC): {0}" -f $snapshot.TimestampUtc)
Write-Host ("Stars / Forks: {0} / {1} (Issues: {2})" -f $snapshot.Stars, $snapshot.Forks, $snapshot.OpenIssues) -ForegroundColor Yellow
Write-Host ("总下载量     : {0}" -f $snapshot.TotalDownloads) -ForegroundColor Green
Write-Host ("14天浏览量   : PV = {0} | 独立访客 UV = {1}" -f $snapshot.Views14d, $snapshot.UniqueVisitors14d) -ForegroundColor Green
Write-Host ("14天克隆量   : Clones = {0} | 独立克隆 = {1}" -f $snapshot.Clones14d, $snapshot.UniqueCloners14d)

Write-Host "`n--- 各版本下载统计 ---" -ForegroundColor Cyan
foreach ($r in $releaseSummary) {
    Write-Host ("[{0}] 合计下载: {1}" -f $r.Tag, $r.Downloads) -ForegroundColor White
    foreach ($a in $r.Assets) {
        Write-Host ("    - {0,-34} {1,6} MB   下载: {2}" -f $a.Name, $a.SizeMB, $a.Downloads) -ForegroundColor Gray
    }
}

Write-Host "`n--- 近 14 天每日访客明细 (PV / UV) ---" -ForegroundColor Cyan
if ($views.views.Count -eq 0) {
    Write-Host "  (暂无每日明细，刚建库通常需数分钟至数小时同步)" -ForegroundColor DarkGray
} else {
    foreach ($d in ($views.views | Sort-Object timestamp -Descending | Select-Object -First 7)) {
        Write-Host ("  {0} : PV={1,-4} UV={2}" -f $d.timestamp.Substring(0, 10), $d.count, $d.uniques)
    }
}

Write-Host "`n--- 引流来源 Top Referrers ---" -ForegroundColor Cyan
if ($referrers.Count -eq 0) {
    Write-Host "  (暂无外部引流来源记录)" -ForegroundColor DarkGray
} else {
    foreach ($ref in $referrers) {
        Write-Host ("  {0,-28} PV={1,-5} UV={2}" -f $ref.referrer, $ref.count, $ref.uniques)
    }
}
Write-Host ("`n本地快照已追加写入: {0}" -f $logCsv) -ForegroundColor DarkCyan
