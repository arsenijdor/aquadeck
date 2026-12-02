@echo off
rem Збирання й прошивка плати однією командою:
rem     firmware.cmd                       — тільки зібрати
rem     firmware.cmd -Upload               — зібрати й залити (порт шукається сам)
rem     firmware.cmd -Upload -Port COM4    — залити в конкретний порт
rem
rem Запускає firmware\deck\tools\flash.ps1 у PowerShell 7, якщо його встановлено,
rem інакше відкочується на вбудований Windows PowerShell 5.1. Скрипт працює в обох.
setlocal
rem UTF-8 у консолі: за замовчуванням тут cp866, і кирилиця з pwsh виглядає як «?????».
chcp 65001 >nul
set "PS=pwsh"
where pwsh >nul 2>nul || set "PS=powershell"
%PS% -NoProfile -ExecutionPolicy Bypass -File "%~dp0firmware\deck\tools\flash.ps1" %*
