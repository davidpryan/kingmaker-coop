@echo off
rem Kingmaker Co-op installer for Windows. Double-click to run. The work is done by payload\install.ps1.
title Kingmaker Co-op installer
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0payload\install.ps1" -Action install
echo.
pause
