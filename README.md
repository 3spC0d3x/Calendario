<p align="center">
  <img src="assets/banner.svg" alt="GHOST//CALENDARIO — tray calendar with reminders and iCloud by 3spC0d3x" width="100%">
</p>

<p align="center">
  <img alt="author" src="https://img.shields.io/badge/BY-3spC0d3x-f5e642?style=for-the-badge&labelColor=0a0c12">
  <img alt="version" src="https://img.shields.io/badge/v1.0.0-GHOST%2F%2FIDE-ff405c?style=for-the-badge&labelColor=0a0c12">
  <img alt="platform" src="https://img.shields.io/badge/WINDOWS-10%20%2F%2011-55f6ff?style=for-the-badge&labelColor=0a0c12">
  <img alt="c#" src="https://img.shields.io/badge/C%23-.NET%20FRAMEWORK%204%20%C2%B7%20NO%20PACKAGES-55f6ff?style=for-the-badge&labelColor=0a0c12">
  <a href="https://github.com/3spC0d3x/Calendario/actions/workflows/ci.yml"><img alt="build" src="https://img.shields.io/github/actions/workflow/status/3spC0d3x/Calendario/ci.yml?branch=main&label=BUILD&style=for-the-badge&labelColor=0a0c12"></a>
  <a href="https://github.com/3spC0d3x/Calendario/actions/workflows/codeql.yml"><img alt="codeql" src="https://img.shields.io/github/actions/workflow/status/3spC0d3x/Calendario/codeql.yml?branch=main&label=CODEQL&style=for-the-badge&labelColor=0a0c12"></a>
  <img alt="license" src="https://img.shields.io/badge/LICENSE-MIT-f5e642?style=for-the-badge&labelColor=0a0c12">
</p>

<p align="center"><b>English</b> · <a href="README.es.md">Español</a></p>

<p align="center"><code>// ICON NEXT TO THE CLOCK · OWN REMINDERS · LOCAL WEB PAGE · iCLOUD SYNC //</code></p>

---

## ▌ `01` · WHAT IT IS

**GHOST//CALENDARIO** is a personal calendar for Windows that lives in the **system tray** (next to
the clock). It brings your **own events** and a **course's deadlines** together, reminds you the day
before and on the day, and can sync with the **iPhone Calendar** through iCloud.

<p align="center">
  <img src="assets/web.png" alt="GHOST//CALENDARIO month view with sample events" width="820"><br>
  <sub><code>SCREENSHOT WITH SAMPLE DATA</code></sub>
</p>

> The interface is in Spanish.

## ▌ `02` · WHAT'S INCLUDED

| Part | What it does |
|---|---|
| `TRAY APP` | `CalendarioApp.exe`: icon next to the clock, mini calendar on click and **its own reminders** (always-on-top windows with a soft sound), even when Windows notifications are turned off. |
| `LOCAL WEB PAGE` | Month view, agenda by date, filters and event form at `http://127.0.0.1:47321/`. Opened as a file it also works (saves in the browser). |
| `COURSE DEADLINES` | Editable list in `web/index.html` (`tasks` and `gradebook`): dates, states and grades. Closed ones don't remind you. |
| `iCLOUD (CalDAV)` | Two-way sync with a **"Mi calendario"** calendar in your Apple account (including what you add with Siri). |
| `iPHONE APP` | SwiftUI source code in `ios/` (optional, built with [xtool](https://github.com/xtool-org/xtool) from WSL). |

## ▌ `03` · HOW TO USE IT

Nothing to install: it uses the C# compiler that already ships with Windows (.NET Framework 4).

```powershell
.\build.cmd                         # builds bin\CalendarioApp.exe
.\ACTIVAR-INICIO.cmd                # start with Windows (your user only, no admin)
.\QUITAR-INICIO.cmd                 # remove it
bin\CalendarioApp.exe --probar      # shows a test reminder
bin\CalendarioApp.exe --mini        # opens the mini calendar
```

Or download the zip with the ready-built `.exe` from [**Releases**](../../releases).

**Your deadlines:** edit the `tasks` list in `web/index.html` using the format
`['id','Subject','Title','dd/mm/yyyy']` and their states in `gradebook`. The app reloads it by itself.

Every change is built automatically on **GitHub Actions** (Windows) and the page's JavaScript is checked; the
**BUILD** badge above shows the result. **CodeQL** scans the C# code. Version history in [CHANGELOG.md](CHANGELOG.md).

## ▌ `04` · CONNECT TO THE iPHONE (optional)

1. Create an **app-specific password** at [account.apple.com](https://account.apple.com) → *Sign-In and Security*.
2. Double-click **`CONECTAR-IPHONE.cmd`** and type your Apple ID and that password.
3. On the iPhone, the **"Mi calendario"** calendar shows up in the Calendar app by itself.

**Native iPhone app (advanced):** `CONFIGURAR-XTOOL.cmd` (once) and then `INSTALAR-APP-IPHONE.cmd`
with the iPhone plugged in. Needs WSL with Ubuntu, Swift and `usbipd`. With a free Apple ID the signature lasts 7 days.

## ▌ `05` · PRIVACY AND SECURITY

- The Apple password is stored **encrypted in Windows Credential Manager**, never in files.
- Your events go to `datos\eventos.json` (with a `.bak`) and the sync state to `datos\icloud.json`.
  The `datos\` folder is in `.gitignore`: **don't upload it**.
- The web server only listens on `127.0.0.1` and checks `Host`/`Origin`.
- It only talks to `caldav.icloud.com` (HTTPS), and only if you connect it.

## ▌ `06` · STRUCTURE

```
src\CalendarioApp.cs   tray app, reminders, mini calendar and local server
src\Sync.cs            CalDAV sync with iCloud and Windows credentials
web\index.html         GHOST//IDE page (month view, agenda, course deadlines)
ios\                   SwiftUI iPhone app (optional)
build.cmd · instalar.ps1 · *.cmd   build, start with Windows, connect iPhone
```

---

<p align="center">
  <code>© 2026 3spC0d3x · GHOST//IDE · MIT LICENSE</code><br>
  <sub>Use it, change it and share it freely, keeping the copyright notice. See <a href="LICENSE">LICENSE</a>.</sub>
</p>
