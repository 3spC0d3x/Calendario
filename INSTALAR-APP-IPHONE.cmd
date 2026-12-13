@echo off
rem Instala o renueva (cada 7 dias) la app Calendario en el iPhone conectado por cable.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0ios\instalar-iphone.ps1"
pause
