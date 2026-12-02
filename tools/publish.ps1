param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notes = ""
)

# Збирає реліз AquaDeck: publish -> Velopack-пакет + Setup.exe у dist\.
#
#   .\tools\publish.ps1 1.0.1
#
# Версію треба піднімати і в app\AquaDeck.App\AquaDeck.App.csproj (Version),
# інакше файл у застосунку показує стару версію.

$ErrorActionPreference = "Stop"
try { chcp 65001 > $null } catch { }
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "app\AquaDeck.App\AquaDeck.App.csproj"
$publish = Join-Path $root "publish"
$dist = Join-Path $root "dist"

$env:PATH = "$env:PATH;$env:USERPROFILE\.dotnet\tools"
$vpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $vpk) {
    Write-Host "vpk не знайдено. Постав: dotnet tool install -g vpk" -ForegroundColor Red
    exit 1
}

# версія в csproj має збігатися з тією, що пакуємо
$csprojVersion = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($csprojVersion -ne $Version) {
    Write-Host "у csproj Version=$csprojVersion, а пакуємо $Version — виправ csproj" -ForegroundColor Red
    exit 1
}

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

Write-Host "публікую $Version ..." -ForegroundColor Cyan
& dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $publish
if ($LASTEXITCODE -ne 0) {
    Write-Host "publish не пройшов" -ForegroundColor Red
    exit 1
}

if (-not (Test-Path (Join-Path $publish "Resources\firmware\sh1106\manifest.json"))) {
    Write-Host "у publish немає Resources\firmware\sh1106 — прошивка не поїде з застосунком" -ForegroundColor Red
    exit 1
}

Write-Host "пакую Velopack ..." -ForegroundColor Cyan
$vpkArgs = @(
    "pack", "--packId", "AquaDeck", "--packVersion", $Version, "--packDir", $publish,
    "--mainExe", "AquaDeck.App.exe", "--packTitle", "AquaDeck", "--packAuthors", "AquaDeck",
    "--outputDir", $dist, "--channel", "win"
)
# --releaseNotes приймає файл, а не текст: додаємо лише коли файл реально є
if ($Notes -and (Test-Path $Notes)) { $vpkArgs += @("--releaseNotes", $Notes) }

& vpk @vpkArgs
if ($LASTEXITCODE -ne 0) {
    Write-Host "vpk pack не пройшов" -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "готово: $dist" -ForegroundColor Green
Get-ChildItem $dist | Where-Object { $_.Name -match 'Setup|nupkg|json' } | ForEach-Object {
    "  {0,-42} {1,10:N1} МБ" -f $_.Name, ($_.Length / 1MB)
}
