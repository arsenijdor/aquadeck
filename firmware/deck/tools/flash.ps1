<#
    Збирання й прошивка "акваріума" через arduino-cli.

    .\tools\flash.ps1                  # тільки зібрати
    .\tools\flash.ps1 -Upload          # зібрати й залити (порт шукається сам)
    .\tools\flash.ps1 -Upload -Port COM5

    Якщо PowerShell свариться на політику запуску:
    powershell -ExecutionPolicy Bypass -File .\tools\flash.ps1 -Upload

    -Fqbn: d1_mini (Wemos D1 mini / NodeMCU з ESP-12F) за замовчуванням,
           для NodeMCU 1.0 підійде esp8266:esp8266:nodemcuv2.
    -Profile: sh1106 (1.3", за замовчуванням) або ssd1306 (0.96"); кожен профіль
           збирається у свою теку build-esp8266[-profіль].
#>
param(
    [switch]$Upload,
    [string]$Port = "",
    [string]$Fqbn = "esp8266:esp8266:d1_mini",
    [ValidateSet("sh1106", "ssd1306")]
    [string]$Profile = "sh1106"
)

# Консоль Windows за замовчуванням cp866 — кирилиця з UTF-8 у ній виглядає як каша.
# Перемикаємо кодову сторінку й кодування виводу, щоб повідомлення читалися.
try { chcp 65001 > $null } catch { }
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

# arduino-cli пише розмір прошивки в stderr, а PowerShell 5.1 на stderr
# з ErrorActionPreference=Stop падає - тому код завершення перевіряємо самі.
$ErrorActionPreference = "Continue"

$root   = Split-Path -Parent $PSScriptRoot
# у кожного профілю своя тека збирання, інакше артефакти різних екранів змішуються
$buildName = if ($Profile -eq "sh1106") { "build-esp8266" } else { "build-esp8266-$Profile" }
$build  = Join-Path $root $buildName
$libs   = Join-Path $env:USERPROFILE "Documents\Arduino\libraries"

# прапорці профілю: драйвер екрана
$extraFlags = @()
if ($Profile -eq "ssd1306") { $extraFlags += "-DDISPLAY_SSD1306=1" }

# --- шукаємо arduino-cli ---
$cliCandidates = @(
    (Join-Path $env:LOCALAPPDATA "Programs\Arduino IDE\resources\app\lib\backend\resources\arduino-cli.exe"),
    (Join-Path $env:LOCALAPPDATA "arduino-cli\arduino-cli.exe"),
    (Join-Path $env:ProgramFiles "Arduino IDE\resources\app\lib\backend\resources\arduino-cli.exe")
)
$cli = $cliCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $cli) {
    $cmd = Get-Command arduino-cli -ErrorAction SilentlyContinue
    if ($cmd) { $cli = $cmd.Source }
}
if (-not $cli) {
    Write-Host "arduino-cli не знайдено. Постав Arduino IDE 2.x або arduino-cli." -ForegroundColor Red
    exit 1
}

Write-Host "cli:    $cli"
Write-Host "sketch: $root"
Write-Host "fqbn:   $Fqbn"
Write-Host "screen: $Profile"
Write-Host ""

$compileArgs = @("compile", "--fqbn", $Fqbn, "--libraries", $libs, "--build-path", $build, $root)
if ($extraFlags.Count -gt 0) {
    $compileArgs += @("--build-property", "compiler.cpp.extra_flags=$($extraFlags -join ' ')")
}
$out = & $cli @compileArgs 2>&1
if ($LASTEXITCODE -ne 0) {
    $out | ForEach-Object { "$_" }
    Write-Host "компіляція не пройшла" -ForegroundColor Red
    exit 1
}
$out | Select-String -Pattern "used |used\s+\d+" | ForEach-Object { "  " + $_.Line }

$bin = Join-Path $build ((Split-Path -Leaf $root) + ".ino.bin")
if (Test-Path $bin) {
    $kb = [math]::Round((Get-Item $bin).Length / 1024)
    Write-Host "OK: зібрано, $kb KB" -ForegroundColor Green
}

if (-not $Upload) {
    Write-Host ""
    Write-Host "залити в плату: .\tools\flash.ps1 -Upload"
    return
}

if (-not $Port) {
    $list = & $cli board list 2>&1 | Out-String
    $m = [regex]::Match($list, "(COM\d+)")
    if (-not $m.Success) {
        Write-Host "не бачу плату в портах: підключи USB або вкажи -Port COMx" -ForegroundColor Red
        exit 1
    }
    $Port = $m.Groups[1].Value
}

Write-Host ""
Write-Host "заливаю в $Port ..."
& $cli upload -p $Port --fqbn $Fqbn --input-dir $build 2>&1 | ForEach-Object { "  $_" }
if ($LASTEXITCODE -ne 0) {
    Write-Host "прошивка не пройшла" -ForegroundColor Red
    exit 1
}
Write-Host "готово, дивись на екранчик" -ForegroundColor Green
