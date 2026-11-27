# Sesion — RadioAficionado

## Ultima sesion: 2026-11-27 (puesta al dia de la documentacion viva)

- Documentacion alineada con lo construido desde el 2026-11-26: `SCHEMA.md` (migraciones Postgres aplicadas en produccion el 2026-11-26, historial `__ef_historial_radioaficionado`, permisos de `radioaficionado_app`, diagrama ER), `ARQUITECTURA.md` (Web con demostracion y cuenta, API movil, CSP y cabeceras, proxies reenviados, `ArchivoSecreto`, `PttConcedido` y `LiberacionPendiente`, invitado SDR), specs vivas (web-identidad, estacion-compartida, sdr, emergencias, plataforma, ptt, dxcc-diplomas, movil-control-remoto), ADR-037 a ADR-042, `ESTRUCTURA.md`, `CONTEXT.md`, `PENDIENTES-RESUMEN.md` y `docs/prp/ROADMAP.md`. `lint_specs.py`: 0 errores.
- Construido en las jornadas del 2026-11-26 y 2026-11-27 (ver `CHANGELOG.md`): paridad Web/app con demostracion para anonimos, seguridad de cuenta, API movil de la Web, auditoria de seguridad (C1, H1 a H5, M1 a M14) y de codigo (CR-1, H-1 a H-5, M-1 a M-12), marca ETER en Web y Servicio, pulido de paginas, panadapter y pagina de invitado del SDR, paneles de Escritorio y Movil, catalogo DXCC con numeros oficiales, i18n restante.
- Tests (ultima ejecucion): Dominio 967, Compartido 620, Cli 42, IA 188, Aplicacion 1135, Mobile 426, Escritorio 404, Web 865, Servicio 2005, Hardware 257 (+7 omitidos), Infraestructura 2773 (+4 omitidos). 0 fallos propios.
- Produccion: https://ham.felcos.es; migraciones Postgres del 2026-11-26 y despliegue de la Web del 2026-11-27.
- Pendiente: revision humana de `PENDIENTES.md`/`PENDIENTES-RESUMEN.md`, `git commit`/`push`/PR (Regla 4: nada hasta el final), pruebas con hardware real.

## Ultima sesion: 2026-11-25 (PRP `prp-ptt-gpio-cm108`)

- Construidas las fases 0 a 6 construibles del PRP de PTT: metodos tarjeta CM108 (HID) y pin GPIO, coordinador unico ampliado (limite 10 a 180 s, retardo, cola, bloqueo persistente, arranque seguro, aviso al 60 %, PTT pegado opcional, registro), estado seguro al arrancar y al parar, liberacion por suspension, corte de audio, API local con token de sesion, pantalla de radio (es/en), historial y guia de montaje y permisos.
- Causa raiz del test intermitente `GetOperacionLogbook_RetornaOk` encontrada y corregida (configuracion real compartida en pruebas de integracion).
- Pendiente: pruebas con hardware real (`HW-PTT-01` a `03` en `PENDIENTES.md`); sin `git commit`, `git push` ni despliegue (Regla 4).

## Ultima sesion: 2026-05-26

### Lo que se hizo

#### Fase 14: Filtros DX Cluster + alertas + alarma (2026-05-26)
- Filtro por modo en escritorio (ComboBox 13 modos) y filtro por indicativo en web
- Sistema de alertas completo: AlertaDxCluster (dominio), IServicioAlertas, ServicioAlertas (5 tipos de alerta)
- Integracion SignalR para alertas web con toasts y sonido (Web Audio API)
- Alarma configurable (0-60 min) en panel activaciones
- 21 tests para ServicioAlertas

#### Fase 15: Sistema de awards/diplomas (2026-05-26)
- EstadisticasAwards: WAC (6 continentes), WAZ (40 zonas CQ), WAS (50 estados USA), VUCC (grids VHF+)
- CatalogoEstadosUsa con 50 estados
- 24 tests unitarios cubriendo todos los diplomas

#### Fase 16: Control avanzado rig — SWR/ALC (2026-05-26)
- Lectura SWR (`l SWR`) y ALC (`l ALC`) desde rigctld, solo durante TX
- EstadoRig, EstadoRigDto, EstadoRigRemotoDto: propiedades Swr y Alc
- Medidores visuales en barra rig web (ocultos cuando no TX, gradiente verde/amarillo/rojo)
- operacion.js: renderizado dinamico SWR (1.0-3.0:1) y ALC (0-100%)
- Tests actualizados para DTOs con Swr/Alc

#### Fase 17: Calidad de vida (2026-05-26)
- Formato de fecha configurable (dd/MM/yyyy, MM/dd/yyyy, yyyy-MM-dd) en ConfiguracionGeneral
- Notas de estacion (texto libre) en ConfiguracionEstacion
- Backup automatico: IServicioBackup + ServicioBackup (copia config + BD SQLite, retencion configurable)
- API configuracion: GET/POST /api/configuracion/preferencias, POST /api/configuracion/backup
- Busqueda global: API GET /api/busqueda?q= (logbook + DXCC), campo en sidebar con dropdown
- Modal configuracion: selector formato fecha, textarea notas, checkbox backup, boton backup manual
- 17 tests nuevos (9 backup + 8 configuracion)

#### Fase 18: Modos digitales adicionales (2026-05-26)
- 5 nuevos decodificadores: PSK250 (BPSK 250 baud), MFSK128 (128 tonos Goertzel), THOR (IFK+FEC), DominoEX (IFK), FSQ (MFSK conversacional)
- ModoOperacion.FSQ + 12 nuevos submodos (PSK250, MFSK128, THOR4/8/16, DOMINOEX4/8/16, FSQ2/3/4_5/6)
- Registro DI completo en ConfiguracionServiciosModosDigitales
- 30 tests unitarios (propiedades, ciclo de vida, audio, dispose, submodos)
- 1480 tests totales, 0 fallos

#### Tareas de infraestructura (2026-05-26)
- Merge feature/fase-1-rig-waterfall-ft8 a main (fast-forward, 23 commits)
- WebRTC real con SIPSorcery: AdaptadorWebRtcAudio reescrito, RTCPeerConnection, G.711 mu-law, 9 tests
- Verificacion migracion claves_api: ya incluida en migracion inicial, no se necesita nueva
- 1489 tests totales, 0 fallos propios (1 fallo preexistente en IA.Tests: umbral ML.NET)

### Que quedo pendiente
- i18n web (internacionalizacion RadioAficionado.Web)
- Test end-to-end con radio real conectada via rigctld + control remoto web
- SDR hardware testing con RTL-SDR reales
- Mobile testing en emuladores Android/iOS
- Fix test IA: SfiAlto_BandaAlta_ProbabilidadAlta (umbral 0.3 vs 0.254)

### Siguiente paso sugerido
- Push a origin/main
- i18n de RadioAficionado.Web

---

#### Despliegue produccion + utilidades publicas web + descargas corregidas (2026-05-17)

**Despliegue en ham.felcos.es:**
- Publicacion completa en servidor Ubuntu ARM64 (rivendel) con PostgreSQL, Nginx, SSL
- Servicio systemd `radioaficionado` en puerto 5700
- Migracion Identity PostgreSQL (idempotent SQL) + tablas dominio manuales (Qsos, Activaciones)
- Permisos BD: GRANT ALL + ALTER DEFAULT PRIVILEGES para radioaficionado_app
- Credenciales guardadas en DESPLIEGUE.md (local, excluido de git)

**Paginas publicas (sin autenticacion):**
- Estadisticas, Foro (lectura), Mapa — movidos fuera del bloque [Authorize]
- Solo Control Remoto permanece privado

**Utilidades publicas nuevas (UtilidadesController):**
- Herramientas: conversor potencia, calculadora distancia grid, conversor Maidenhead, plan bandas IARU, RST, alfabeto NATO
- Espectro: tabla del espectro radioelectrico (58+ entradas, 8 categorias, filtros)
- Propagacion Solar: dashboard NOAA en tiempo real con Chart.js (SFI, Kp, viento solar, escalas, alertas)
- Satelites: tabla de 13 satelites amateur con frecuencias y modos

**Descargas app corregidas:**
- Cambiado de RadioAficionado.Escritorio (app vieja Avalonia) a RadioAficionado.Servicio (app web local correcta)
- PublishSingleFile: un solo ejecutable por plataforma (~55-69 MB)
- Eliminados BuildHost-net472, createdump.exe, .pdb y otros artefactos de build
- Windows: RadioAficionado.Servicio.exe + wwwroot
- Linux/macOS: RadioAficionado.Servicio + wwwroot

**Otros:**
- Favicon SVG (antena con ondas, gradiente verde/azul)
- Layout: dropdown "Descargar App" con Windows/Linux/macOS, dropdown "Utilidades"
- .gitignore actualizado: excluye DESPLIEGUE.md, conexion_vm.txt, *.key, *.tar.gz, publish-*, logs

**ADR-005 Fases 1-5 completas: Control remoto del rig (2026-05-16 — 2026-05-17)**

- DTOs compartidos: ComandoRemotoRig, RespuestaRemotoRig, EstadoRigRemotoDto, TipoComandoRig
- ClaveApi + ServicioApiKeys + ApiKeyAuthenticationHandler
- HubTunelServicio (auth ApiKey) + HubRelayRig (auth cookie)
- ClienteRelaySignalR (IHostedService, reconexion exponencial)
- ControlRemotoController + controlRemoto.js (LCD, S-meter, PTT)
- Relay waterfall/decodificaciones con throttle
- WebRTC audio stub (AdaptadorWebRtcAudio)
- RateLimitingMiddleware, ControladorTimeoutPtt, MetricasConexion
- Tests: control remoto, PTT timeout, metricas, rate limiting

**Bugs corregidos:**
- ApiKeysController: using incorrecto
- AdaptadorWebRtcAudio: logger type mismatch
- ControladorTimeoutPtt: metodo inexistente + sync-over-async
- Vista ApiKeys: UltimoUso -> FechaUltimoUso
- Serilog.ILogger DI para decodificadores
- PostgreSQL: permisos tablas, columna Potencia faltante

**Push a GitHub:** commit c65d5e2 en feature/fase-1-rig-waterfall-ft8 (116 archivos, 12,820 lineas)

### Pendiente
- Migracion EF para tabla claves_api en PostgreSQL
- Implementacion real WebRTC con SIPSorcery (actualmente stub)
- i18n RadioAficionado.Web (solo Servicio esta internacionalizado)
- Test end-to-end con radio real conectada via rigctld + control remoto web
- Merge feature branch a develop/main

### Siguiente paso sugerido
- Merge feature/fase-1-rig-waterfall-ft8 a main (crear PR)
- Migracion EF para tabla claves_api
- Integrar SIPSorcery para audio WebRTC real

## 2026-11-25 — prp-i18n-web (fases construibles 0 a 8)
- Infraestructura de idiomas en Compartido, Web localizada (30 vistas, validaciones, selector, cookie y perfil), diccionario seguro de scripts en Servicio y Web, 34 vistas del Servicio y 17 scripts migrados, selector real en Escritorio. Tests: Compartido 289, Web 239, Servicio 826, Escritorio 200, Mobile 17, Infraestructura 1416 (4 saltados), todos en verde. Ver `PENDIENTES.md` ("prp-i18n-web") y `DEUDA.md`.

## 2026-11-25 — prp-satelites-doppler-rotor (fases construibles 0 a 8)
- SGP4 completo propio validado con vectores publicos, velocidad radial analitica, pasos refinados, TLE guardados con suma de verificacion y reintentos, ubicacion real (adios al Madrid fijo), Doppler con relacion directa/invertida, rotor con limites y parada de emergencia (<1 s), servicio de seguimiento con maquina de estados, vigilante, simulacion y solo mostrar, alertas y seguimiento automatico, panel en Servicio y Escritorio y tarjeta de solo lectura en la Web (unica orden remota: DetenerSeguimiento). ADR-014 y `docs/specs/satelites.md`.
- Pendiente: probar con radio y rotor reales y contrastar el catalogo con AMSAT (PENDIENTES.md); SDP4, dos radios/SDR y modo satelite de radio (DEUDA.md). Sin commit, push ni despliegue.

## 2026-11-25 — prp-calidad-decodificadores (fases construibles)
- Banco de pruebas reproducible (`BancoDePruebas`, herramienta `RadioAficionado.Benchmark`, pantalla "Calidad" del Servicio con es y en y tokens de tema), motor externo opcional de WSJT-X como proceso aparte (`MotorExternoWsjtx`), importacion idempotente de `ALL.TXT`, generador de FT8 sintetico con ruido calibrado, umbrales y casos dorados, multiflujo (`CanalDecodificacion`, `PoliticaCarga`), salud en vivo y reloj, WAV sueltos y exportacion CSV, Markdown y HTML. ADR-017 y `docs/specs/decodificadores.md`.
- Hallazgos: `ft8_lib` ausente (FT8 y FT4 propios no decodifican), JT65, JT9, Q65, WSPR y FT2 solo detectan simbolos, y el "0 decodificaciones" de `jt9` era por 231 WAV truncados. Medido con `jt9` 2.7.0: 92,6 % del historial real y umbral del 50 % en -20,6 dB sobre sintetico.
- Pendiente: medicion larga, prueba de 4 flujos 30 minutos, decodificadores propios completos y panel del Escritorio (`DEUDA.md`, `PENDIENTES.md`). Sin commit, push ni despliegue.
