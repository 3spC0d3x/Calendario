# Arranque con Windows de "Mi calendario" (solo tu usuario, sin administrador).
#   instalar.ps1          -> crea el acceso directo en la carpeta Inicio y abre la app
#   instalar.ps1 -Quitar  -> quita el acceso directo y cierra la app
param([switch]$Quitar)
$exe = Join-Path $PSScriptRoot 'bin\CalendarioApp.exe'
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'Mi calendario.lnk'
if ($Quitar) {
    Remove-Item $lnk -ErrorAction SilentlyContinue
    Get-Process CalendarioApp -ErrorAction SilentlyContinue | Stop-Process
    Write-Host 'Quitado: ya no arranca con Windows.'
    return
}
if (-not (Test-Path $exe)) { & (Join-Path $PSScriptRoot 'build.cmd') }
$s = New-Object -ComObject WScript.Shell
$l = $s.CreateShortcut($lnk)
$l.TargetPath = $exe; $l.WorkingDirectory = Split-Path $exe; $l.Description = 'Mi calendario: icono junto al reloj y avisos'
$l.Save()
if (-not (Get-Process CalendarioApp -ErrorAction SilentlyContinue)) { Start-Process $exe }
Write-Host "Listo. Arranca con Windows: $(Test-Path $lnk). Busca el icono del calendario junto al reloj (flecha ^)."
