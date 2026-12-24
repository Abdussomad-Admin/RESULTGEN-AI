@echo off
rem Double-click this file to start ResultGen AI (API and web app).
rem Windows blocks .ps1 files by default; this allows only this one script, and only for this run.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-dev.ps1"
pause
