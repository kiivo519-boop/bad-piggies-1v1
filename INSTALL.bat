@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\Install.ps1" %*
pause
