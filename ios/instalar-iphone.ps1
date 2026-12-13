# Compila la app "Calendario" para el iPhone con xtool (en Ubuntu/WSL) y la instala por cable.
# Con Apple ID gratis la firma dura 7 días: vuelve a ejecutar INSTALAR-APP-IPHONE.cmd para renovarla.
# Al terminar añade al calendario del PC un recordatorio para renovarla a los 6 días.
$ErrorActionPreference = 'Stop'
$env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')
function Get-IphoneBus { (usbipd list) | Where-Object { $_ -match '^\s*(\S+)\s+05ac:' } | ForEach-Object { ($_ -split '\s+')[0] } | Select-Object -First 1 }

Write-Host '1/4  Buscando el iPhone conectado por cable...'
$bus = Get-IphoneBus
if (-not $bus) { Write-Host 'No veo el iPhone. Conéctalo por cable, desbloquéalo y pulsa "Confiar" si te lo pregunta.'; exit 1 }
if ((usbipd list) -match "^\s*$([regex]::Escape($bus))\s.*Not shared") {
    Write-Host '     Primera vez: Windows pedirá permiso de administrador para compartir el iPhone con Ubuntu.'
    Start-Process usbipd -ArgumentList "bind --busid $bus" -Verb RunAs -Wait
}
Write-Host '2/4  Pasando el iPhone a Ubuntu...'
usbipd attach --wsl --busid $bus
Start-Sleep 3
wsl -d Ubuntu -u root -- bash -c 'pgrep -x usbmuxd >/dev/null || usbmuxd'
Start-Sleep 2

Write-Host '3/4  Compilando e instalando (la primera vez tarda varios minutos)...'
$ok = $true
try {
    $ios = (wsl -d Ubuntu -- wslpath -a ($PSScriptRoot -replace '\\','/')).Trim()   # esta carpeta vista desde Ubuntu
    wsl -d Ubuntu -- bash -lc ". ~/.local/share/swiftly/env.sh; mkdir -p ~/MiCalendario/Sources/MiCalendario; cp '$ios'/{Package.swift,xtool.yml,Info.plist} ~/MiCalendario/; rm -f ~/MiCalendario/Sources/MiCalendario/*.swift; cp '$ios'/Sources/MiCalendario/*.swift ~/MiCalendario/Sources/MiCalendario/; cd ~/MiCalendario && xtool dev"
    if ($LASTEXITCODE -ne 0) { $ok = $false }
} finally {
    usbipd detach --busid $bus 2>$null
}
if (-not $ok) { Write-Host 'Falló la instalación. Mira el mensaje de arriba.'; exit 1 }

Write-Host '4/4  Recordatorio para renovar en 6 días...'
try {
    $url = 'http://127.0.0.1:47321/api/eventos'
    $lista = @(Invoke-RestMethod $url) | Where-Object { $_.id -ne 'renovar-app-iphone' }
    $lista += [pscustomobject]@{ id='renovar-app-iphone'; title='Renovar la app Calendario del iPhone'; date=(Get-Date).AddDays(6).ToString('yyyy-MM-dd'); time='20:00'; category='Otro'; notes=('Conecta el iPhone y abre ' + (Join-Path (Split-Path $PSScriptRoot) 'INSTALAR-APP-IPHONE.cmd')) }
    Invoke-RestMethod $url -Method Put -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json @($lista) -Depth 3))) | Out-Null
} catch { Write-Host "No pude añadir el recordatorio (¿está abierta la app del calendario?): $($_.Exception.Message)" }
Write-Host 'Listo. En el iPhone: Ajustes > General > VPN y gestión de dispositivos > confía en tu Apple ID (solo la primera vez).'
