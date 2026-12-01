# PRP — Instaladores, asistente de primer arranque y WSJT-X guiado

> Estado: decidido (Regla 1 y Regla 4; el usuario lo pidio el 2026-12-01). Veredicto: GO.
> Decisiones adoptadas sin esperar (recomendadas): Windows = Inno Setup 6.7; Linux = AppImage + .deb; macOS = .app + .dmg; asistente de primer arranque dentro de la app, comun a las tres plataformas.

## PARTE A — QUE

**Problema.** Las descargas de la portada (`/descargas/RadioAficionado-*.tar.gz`) dan 404 y, aunque existieran, un tar.gz no es una experiencia de instalacion. Ademas el usuario no sabe que para FT4, JT65, JT9, Q65 y WSPR necesita WSJT-X (ADR-017: motor externo, no se puede redistribuir por GPL-3.0).

**Objetivos.**
1. Un instalador por plataforma, tipo wizard, bonito e intuitivo, es/en, con tema claro/oscuro/dinamico.
2. El instalador y la app detectan WSJT-X; si falta, lo recomiendan y, con consentimiento, lo descargan del sitio oficial con verificacion SHA-256 y lanzan su instalador oficial.
3. Asistente de primer arranque en la app: idioma, tema, indicativo y locator, audio, radio (Hamlib), WSJT-X, modo demo.
4. Mejorar la decodificacion propia de FT8 por encima del 81 % medido frente a WSJT-X, con banco reproducible.
5. La web ofrece la descarga correcta segun el sistema del visitante, con SHA-256 y firma.

**Escenarios (CUANDO / ENTONCES).**
- CUANDO el usuario ejecuta el instalador de Windows ENTONCES ve bienvenida, licencia, ruta, componentes (Escritorio, Servicio local, Hamlib, accesos directos, WSJT-X opcional) y resumen, en su idioma y tema.
- CUANDO WSJT-X ya esta instalado ENTONCES el instalador guarda la ruta de `jt9`, `wsprd` y `ft8code` en la configuracion y no ofrece descargarlo.
- CUANDO WSJT-X falta y el usuario marca la casilla (desmarcada por defecto) ENTONCES se descarga, se verifica el SHA-256 y se lanza el instalador oficial; si el hash no coincide, se rechaza y se ofrece abrir la pagina oficial.
- CUANDO la descarga falla o no hay red ENTONCES la instalacion de nuestra app continua y la app avisa de que los modos externos no estan disponibles (Art. 19).
- CUANDO se abre la app por primera vez ENTONCES se muestra el asistente; cada paso es omisible y repetible desde Ajustes.
- CUANDO el sistema es Linux ENTONCES la app detecta `jt9` con `which` y muestra el comando de instalacion de la distro; nunca instala sin que el usuario lo ejecute.
- CUANDO la portada se abre en macOS, Windows o Linux ENTONCES el boton principal ofrece el instalador de ese sistema y el resto quedan visibles.
- CUANDO se desinstala ENTONCES se pregunta si conservar logbook y ajustes; WSJT-X no se toca.

**Fuera de alcance.** Redistribuir `jt9`/`wsprd` dentro de nuestros paquetes (GPL-3.0); reescribir JT65/JT9/Q65/WSPR (ADR-017).

## Ampliaciones propuestas (3 rondas)

**Ronda 1 — lo que falta:** instalacion silenciosa (`/SILENT`, `/VERYSILENT`, parametros de componentes) para clubes; instalacion portable en ZIP con el modo portable ya existente; actualizacion desde el actualizador propio sin reinstalar; comprobacion de requisitos (version de Windows, espacio, audio); registro de instalacion en un log local.
**Ronda 2 — lo que se escapa a otros:** instalar drivers de interfaces habituales (CP210x, FTDI, CH340) como paso opcional con consentimiento, tras confirmar licencia de redistribucion; asociacion de ficheros `.adi`, `.adif`, `.rasesion`; detectar interfaces SignaLink y radios USB conectadas; paquete `.deb` con `Recommends: wsjtx`; version de 32 bits descartada; instalador accesible con lector de pantalla.
**Ronda 3 — lo que nadie ha pensado:** pagina de comprobacion final que ejecuta el modo demo para verificar audio y decodificacion antes de abrir la app; manifiesto de WSJT-X firmado por nosotros (URL + SHA-256) descargable, para actualizar la version recomendada sin tocar el instalador; reporte de fallos del instalador opcional y anonimo; espejo propio de las descargas con cabecera de integridad; barra de rendimiento (benchmark de CPU) para recomendar multi-stream de decodificacion.

Lo que no cabe ahora (firma Authenticode/EV, cuenta Apple Developer y notarizacion, drivers sin licencia confirmada, construir en Mac) va a `PENDIENTES.md`.

## PARTE B — COMO

**Fase 0 — Herramientas.** Inno Setup 6.7.3 (instalado con winget 2026-12-01). WSL2 o runner Linux para AppImage; runner macOS para .dmg (pendiente de Mac).
**Fase 1 — Instalador de Windows.** `instaladores/windows/RadioAficionado.iss`: `WizardStyle=modern dynamic`, es/en, `[Components]`, paginas Pascal para tema, deteccion de WSJT-X y descarga con `CreateDownloadPage` + SHA-256 y consentimiento. Script `scripts/empaquetar.ps1` que publica y compila.
**Fase 2 — Manifiesto de WSJT-X.** `instaladores/wsjtx-manifiesto.json` con version, URL oficial y SHA-256 verificados al construir; el script falla si no coinciden.
**Fase 3 — Asistente de primer arranque (Avalonia).** Servicio `IAsistentePrimerArranque` con pasos (idioma, tema, perfil, audio, radio, WSJT-X, demo), i18n es/en, tests de ViewModel. Reutiliza `InstalacionWsjtx`.
**Fase 4 — Linux.** `instaladores/linux/`: AppImage y .deb; deteccion con `which`.
**Fase 5 — macOS.** Estructura `.app` + `create-dmg`; firma y notarizacion a `PENDIENTES.md`.
**Fase 6 — Web.** Descargas por sistema, SHA-256, tamano y version en la portada; sin botones muertos (si no hay paquete, el boton no aparece).
**Fase 7 — Calidad FT8.** Estudio de las perdidas del 81 % con el banco `Benchmark` (sincronizacion, multi-pasada con resta de senal, OSD de LDPC), objetivo medible y reproducible.
**Delta de arquitectura.** Nuevo bloque "Distribucion" en `ARQUITECTURA.md`; spec viva `docs/specs/instalacion.md`.

## Riesgos (pre-mortem)
- SmartScreen y antivirus por falta de firma: `PENDIENTES.md`.
- URL o hash de WSJT-X cambian: plan B abre la pagina oficial; el manifiesto se actualiza sin tocar el instalador.
- Modo oscuro de Inno 6.6+ reciente: probar en Windows 10 y 11, con y sin imagen de fondo.
