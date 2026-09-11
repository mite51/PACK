@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0launch.ps1" -Mode drive -Profile "%~dp0profiles\100cc_max_grip.json"
if errorlevel 1 pause
