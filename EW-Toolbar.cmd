@echo off
rem Starts the EuroWrapper toolbar without a console window. No administrator rights needed.
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0EW-Toolbar.ps1"
