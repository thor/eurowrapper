@echo off
rem Starts the EuroWrapper toolbar without a console window, in PowerShell 7 when installed. No administrator rights needed.
where pwsh >nul 2>nul && (start "" pwsh -NoProfile -WindowStyle Hidden -File "%~dp0EW-Toolbar.ps1") || (start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0EW-Toolbar.ps1")
