@echo off
taskkill /IM SequoiaDock.exe /F >nul 2>&1
"%~dp0SequoiaDock.exe" --restore
echo Barre des taches Windows 11 restauree avec succes.
timeout /t 2 >nul
