# Cambios

Todos los cambios importantes de GHOST//CALENDARIO. Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/); versiones según [SemVer](https://semver.org/lang/es/).

## [Sin publicar]

### Añadido
- GitHub Actions: compila `CalendarioApp.exe` en Windows y comprueba el JavaScript de la web en cada cambio, con insignia en el README.
- README en inglés (la versión en español pasa a `README.es.md`).
- Análisis de seguridad con CodeQL y avisos de Dependabot para las dependencias.

## [1.0.0] - 2026-12-13

### Añadido
- App de bandeja para Windows con el número del día en el icono, mini calendario y próximos eventos.
- Eventos propios con categorías y avisos emergentes propios el día antes y el mismo día.
- Calendario grande en web local (`127.0.0.1`), compartiendo datos con la app.
- Sincronización en dos sentidos con iCloud (CalDAV), credenciales guardadas cifradas.
- Arranque con Windows (`ACTIVAR-INICIO.cmd` / `QUITAR-INICIO.cmd`) y código de una app SwiftUI opcional para iPhone.

[Sin publicar]: https://github.com/3spC0d3x/Calendario/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/3spC0d3x/Calendario/releases/tag/v1.0.0
