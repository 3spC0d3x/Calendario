<p align="center">
  <img src="assets/banner.svg" alt="GHOST//CALENDARIO — calendario de bandeja con avisos e iCloud by 3spC0d3x" width="100%">
</p>

<p align="center">
  <img alt="autor" src="https://img.shields.io/badge/BY-3spC0d3x-f5e642?style=for-the-badge&labelColor=0a0c12">
  <img alt="versión" src="https://img.shields.io/badge/v1.0.0-GHOST%2F%2FIDE-ff405c?style=for-the-badge&labelColor=0a0c12">
  <img alt="plataforma" src="https://img.shields.io/badge/WINDOWS-10%20%2F%2011-55f6ff?style=for-the-badge&labelColor=0a0c12">
  <img alt="c#" src="https://img.shields.io/badge/C%23-.NET%20FRAMEWORK%204%20%C2%B7%20SIN%20PAQUETES-55f6ff?style=for-the-badge&labelColor=0a0c12">
  <a href="https://github.com/3spC0d3x/Calendario/actions/workflows/ci.yml"><img alt="build" src="https://img.shields.io/github/actions/workflow/status/3spC0d3x/Calendario/ci.yml?branch=main&label=BUILD&style=for-the-badge&labelColor=0a0c12"></a>
  <a href="https://github.com/3spC0d3x/Calendario/actions/workflows/codeql.yml"><img alt="codeql" src="https://img.shields.io/github/actions/workflow/status/3spC0d3x/Calendario/codeql.yml?branch=main&label=CODEQL&style=for-the-badge&labelColor=0a0c12"></a>
  <img alt="licencia" src="https://img.shields.io/badge/LICENCIA-MIT-f5e642?style=for-the-badge&labelColor=0a0c12">
</p>

<p align="center"><a href="README.md">English</a> · <b>Español</b></p>

<p align="center"><code>// ICONO JUNTO AL RELOJ · AVISOS PROPIOS · WEB LOCAL · SINCRONIZACIÓN CON iCLOUD //</code></p>

---

## ▌ `01` · QUÉ ES

**GHOST//CALENDARIO** es un calendario personal para Windows que vive en la **bandeja del sistema**
(junto al reloj). Junta en un sitio tus **eventos propios** y las **entregas de un curso**, te avisa el día
antes y el mismo día, y puede sincronizarse con el **Calendario del iPhone** a través de iCloud.

<p align="center">
  <img src="assets/web.png" alt="Vista mensual de GHOST//CALENDARIO con eventos de ejemplo" width="820"><br>
  <sub><code>CAPTURA CON DATOS DE EJEMPLO</code></sub>
</p>

## ▌ `02` · QUÉ TRAE

| Pieza | Qué hace |
|---|---|
| `APP DE BANDEJA` | `CalendarioApp.exe`: icono junto al reloj, mini calendario con clic y **avisos propios** (ventanas siempre encima, con sonido suave), también si Windows tiene las notificaciones apagadas. |
| `WEB LOCAL` | Vista mensual, agenda por fecha, filtros y formulario de eventos en `http://127.0.0.1:47321/`. Abierta como archivo también funciona (guarda en el navegador). |
| `ENTREGAS DEL CURSO` | Lista editable en `web/index.html` (`tasks` y `gradebook`): fechas, estados y notas. Las cerradas no avisan. |
| `iCLOUD (CalDAV)` | Sincroniza en los dos sentidos con un calendario **«Mi calendario»** de tu cuenta de Apple (también lo que añades con Siri). |
| `APP DE iPHONE` | Código fuente SwiftUI en `ios/` (opcional, se compila con [xtool](https://github.com/xtool-org/xtool) desde WSL). |

## ▌ `03` · CÓMO SE USA

Sin instalar nada: usa el compilador de C# que ya trae Windows (.NET Framework 4).

```powershell
.\build.cmd                         # compila bin\CalendarioApp.exe
.\ACTIVAR-INICIO.cmd                # arranca con Windows (solo tu usuario, sin administrador)
.\QUITAR-INICIO.cmd                 # lo quita
bin\CalendarioApp.exe --probar      # lanza un aviso de prueba
bin\CalendarioApp.exe --mini        # abre el mini calendario
```

O descarga el zip con el `.exe` ya compilado desde [**Releases**](../../releases).

**Tus entregas:** edita la lista `tasks` de `web/index.html` con el formato
`['id','Asignatura','Título','dd/mm/aaaa']` y sus estados en `gradebook`. La app la relee sola.

Cada cambio se compila solo en **GitHub Actions** (Windows) y se comprueba el JavaScript de la web; la insignia
**BUILD** de arriba muestra el resultado. Historial de versiones en [CHANGELOG.md](CHANGELOG.md).

## ▌ `04` · CONECTAR CON EL iPHONE (opcional)

1. Crea una **contraseña específica de app** en [account.apple.com](https://account.apple.com) → *Inicio de sesión y seguridad*.
2. Doble clic en **`CONECTAR-IPHONE.cmd`** y escribe tu Apple ID y esa contraseña.
3. En el iPhone, el calendario **«Mi calendario»** aparece solo en la app Calendario.

**App nativa de iPhone (avanzado):** `CONFIGURAR-XTOOL.cmd` (una vez) y luego `INSTALAR-APP-IPHONE.cmd`
con el iPhone por cable. Necesita WSL con Ubuntu, Swift y `usbipd`. Con Apple ID gratuito la firma dura 7 días.

## ▌ `05` · PRIVACIDAD Y SEGURIDAD

- La contraseña de Apple se guarda **cifrada en el Administrador de credenciales de Windows**, nunca en archivos.
- Tus eventos van a `datos\eventos.json` (con `.bak`) y el estado de sincronización a `datos\icloud.json`.
  La carpeta `datos\` está en `.gitignore`: **no la subas**.
- El servidor web solo escucha en `127.0.0.1` y comprueba `Host`/`Origin`.
- Solo habla con `caldav.icloud.com` (HTTPS) y únicamente si lo conectas.

## ▌ `06` · ESTRUCTURA

```
src\CalendarioApp.cs   app de bandeja, avisos, mini calendario y servidor local
src\Sync.cs            sincronización CalDAV con iCloud y credenciales de Windows
web\index.html         web GHOST//IDE (vista mensual, agenda, entregas del curso)
ios\                   app SwiftUI para iPhone (opcional)
build.cmd · instalar.ps1 · *.cmd   compilar, arranque con Windows, conectar iPhone
```

---

<p align="center">
  <code>© 2026 3spC0d3x · GHOST//IDE · LICENCIA MIT</code><br>
  <sub>Úsalo, cámbialo y compártelo libremente manteniendo el aviso de copyright. Ver <a href="LICENSE">LICENSE</a>.</sub>
</p>
