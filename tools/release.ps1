param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notes = ""
)

# Один крок для релізу: зібрати пакет і викласти його в GitHub Releases.
#
#   .\tools\release.ps1 1.0.5
#
# Версію спершу підніми в app\AquaDeck.App\AquaDeck.App.csproj (Version/AssemblyVersion/FileVersion).
# Токен береться з `gh auth token` — окремо зберігати не треба.

$ErrorActionPreference = "Stop"
try { chcp 65001 > $null } catch { }
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$root = Split-Path -Parent $PSScriptRoot
$repo = "https://github.com/arsenijdor/aquadeck"

& (Join-Path $PSScriptRoot "publish.ps1") $Version
if ($LASTEXITCODE -ne 0) { exit 1 }

$env:PATH = "$env:PATH;$env:USERPROFILE\.dotnet\tools"
$vpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $vpk) {
    Write-Host "vpk не знайдено. Постав: dotnet tool install -g vpk" -ForegroundColor Red
    exit 1
}

$gh = Get-Command gh -ErrorAction SilentlyContinue
if (-not $gh -and (Test-Path "C:\tools\gh\bin\gh.exe")) { $gh = Get-Item "C:\tools\gh\bin\gh.exe" }
if (-not $gh) {
    Write-Host "gh не знайдено — потрібен для токена GitHub" -ForegroundColor Red
    exit 1
}

$token = & $gh.Source auth token
if (-not $token) {
    Write-Host "gh не залогований: gh auth login" -ForegroundColor Red
    exit 1
}

Write-Host "викладаю $Version у GitHub Releases ..." -ForegroundColor Cyan
$args = @(
    "upload", "github", "-o", (Join-Path $root "dist"),
    "--repoUrl", $repo, "--token", $token,
    "--publish", "--releaseName", "AquaDeck $Version", "--tag", "v$Version"
)
if ($Notes -and (Test-Path $Notes)) { $args += @("--releaseNotes", $Notes) }

& vpk @args
if ($LASTEXITCODE -ne 0) {
    Write-Host "викласти не вдалося" -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "готово: $repo/releases/tag/v$Version" -ForegroundColor Green
