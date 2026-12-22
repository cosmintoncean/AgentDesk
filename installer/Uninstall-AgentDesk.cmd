@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall-AgentDesk.ps1"
if errorlevel 1 pause
