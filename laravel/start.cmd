@echo off
rem CrossCrease, Laravel edition: opens the app in its own window (builds the window the first time).
cd /d "%~dp0"
if not exist desktop\bin\CrossCreaseApp.exe powershell -NoProfile -ExecutionPolicy Bypass -File desktop\build.ps1 || exit /b 1
start "" desktop\bin\CrossCreaseApp.exe
