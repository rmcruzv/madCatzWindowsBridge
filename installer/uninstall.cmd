@echo off
rem Double-click to uninstall MadCatzBridge (asks for administrator rights).
rem Doble clic para desinstalar MadCatzBridge (pedira permisos de administrador).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1"
