@echo off
powershell.exe -NoProfile -File "%~dp0Register.ps1"
if errorlevel 1 pause