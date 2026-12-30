@echo off
setlocal
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-app.ps1" %*
if errorlevel 1 pause
endlocal
