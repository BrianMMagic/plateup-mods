@echo off
rem Installs or updates the PlateUp mods. Close PlateUp before running.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0update-mods.ps1"
echo.
pause
