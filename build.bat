@echo off
cd /d "%~dp0"
taskkill /im Relay.exe /f >nul 2>&1
taskkill /im VibeBridge.exe /f >nul 2>&1
timeout /t 1 >nul
if not exist Relay.ico (
    powershell -NoProfile -ExecutionPolicy Bypass -File make_icon.ps1
)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set ICON_FLAG=
if exist Relay.ico set ICON_FLAG=/win32icon:Relay.ico
"%CSC%" /nologo /codepage:65001 /target:winexe /out:Relay.exe %ICON_FLAG% /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll *.cs
if errorlevel 1 (pause & exit /b 1)
start "" Relay.exe
