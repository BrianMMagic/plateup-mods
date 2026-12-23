@echo off
rem Installs or updates the PlateUp mods from https://github.com/BrianMMagic/plateup-mods
rem Close PlateUp first, then double-click this file. It works even straight from inside the zip.
rem Everything below the PSSTART line is the PowerShell updater (tools\package\update-mods.ps1).
set "PUM_SELF=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$t = Get-Content -LiteralPath $env:PUM_SELF -Raw; $i = $t.IndexOf('#' + 'PSSTART'); Invoke-Expression $t.Substring($i)"
echo.
pause
exit /b
#PSSTART
