@echo off
rem Double-click this file to stop ResultGen AI.
rem Windows blocks .ps1 files by default; this allows only this one script, and only for this run.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0stop-dev.ps1"
pause
