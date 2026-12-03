@echo off
rem Removes what "Install Kingmaker Co-op.bat" added. Never touches saves; keeps the mod's logs.
title Kingmaker Co-op uninstaller
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0payload\install.ps1" -Action uninstall
echo.
pause
