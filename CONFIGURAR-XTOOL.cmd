@echo off
rem Configuracion de xtool (una vez): inicias sesion con tu Apple ID y le das la ruta del Xcode .xip.
echo Elige 1 (Password), pon tu Apple ID y contrasena AQUI (no en el chat) y el codigo de verificacion.
echo Cuando pida "Path to Xcode.xip" escribe por ejemplo: /mnt/c/Users/TU_USUARIO/Downloads/Xcode_27.1.xip
wsl -d Ubuntu -- bash -lc ". ~/.local/share/swiftly/env.sh; xtool setup"
pause
