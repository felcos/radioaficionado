# Sesion — RadioAficionado

## Sesion 2026-12-10 (estado y produccion)

- Carpeta huerfana `C:\c\edf\radioaficionado`: copia identica (SHA-256) de `TablasLdpc174_91.cs`, ya commiteado; nada perdido, se puede borrar. Causa en `ERRORES.md`.
- Tests (en serie): 10.453 pasan, 3 fallan: accesibilidad `AsistentePrimerArranque.axaml:43` (ComboBox sin nombre, regresion real), tiempo de FT8 gestionado bajo carga (7,1 s > 6 s) y el intermitente conocido del buzon en Web. 39 warnings, incluido NU1903 de `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 en Web.Tests.
- Produccion verificada (solo lectura): todas las migraciones aplicadas (identidad hasta `AgregarBuzonEmergenciasMovil`, principal hasta `FechasATimestamptz`); Web desplegada el 2026-12-01 14:17 UTC con buzon cifrado y pasarela de datos solares. Los docs que decian "NO aplicada" / "desplegado 99b6ec1" estaban desfasados (corregidos los de migraciones).

- Propagacion solar arreglada (NOAA cambio de formato), contrasena temporal para EA4IPV (verificado login y `/Admin/Correo` 200), accesibilidad del asistente corregida. Web DESPLEGADA 16:36 y verificada por hash (ver `DESPLIEGUE.md` 12.6a). Sin commit.

## Sesion 2026-11-30/12-01 (plan A0-A7, sin commits)

- Hecho: FT8 gestionado (81 % vs WSJT-X real), PSK/QPSK sobre nucleo comun, proxy KISS y H4, /Operacion en vivo, pellizco SDR, SDR por sub-modo, buzon cifrado, +9 specs con test, `GUIA-REVISION-FINAL.md`.
- Suite completa en verde tras el ultimo arreglo (Infraestructura 2990, Servicio 2095, Web 1144, Compartido 632...).
- Pendiente: revision humana (`GUIA-REVISION-FINAL.md`), FT4/JT65/JT9/Q65/WSPR (licencia), WebRTC/Opus, DTO unificados, ~81 escenarios de spec sin test, borrar `C:\c\edfadioaficionado\src\` (vacia). Sin commit/push/deploy hasta orden.

## Ultima sesion: 2026-11-27 (cierre de la jornada larga: marca, Web demo/cuenta/admin, seguridad y despliegues)

### Lo que se hizo
- **Commits en `feature/plataforma-completa` (subida, ultimo `04365cf`; `main` intacto, sin PR):** plataforma completa; tests; marca ETER + demo + cuenta + paneles; auditoria MEDIUM; pulido de paginas + SDR; panel Admin; arreglos de revision; formularios del movil alineados. 13 commits en total desde `a544ca3`.
- **Produccion (`ham.felcos.es`):** migraciones Postgres aplicadas el 2026-11-26 (con `pg_dump` en `~/backups`), varios despliegues de la Web; ultimo desplegado = arbol de `99b6ec1`. Drop-ins de systemd: `dataprotection.conf` (claves persistentes en `/var/lib/radioaficionado-keys`) y `propietarios.conf` (`Sitio__Propietarios__0=<Id de EA4IPV>`, por Id, no por nombre).
- **Web:** regla anonimo=demo / logado=datos propios; paginas Operacion, Logbook, Estadisticas, DXCC, Satelites, Contest, Activaciones, Roster; cambio/olvido de contrasena y verificacion de email (SMTP configurable); panel `/Admin` (SMTP cifrado sin BD, usuarios, seguridad, CSV, cierre de sesiones); 404 con marca; pagina de invitado SDR; Acerca de y privacidad.
- **Seguridad:** C1 XSS, H1-H5 de la auditoria 2026-11-26 y H1-H5 de la revision 2026-11-27, MEDIUM M1-M14, CSP con nonce y `style-src 'self'`, SameSite Lax, limites de hubs/login/PIN, ArchivoSecreto, PTT con liberacion garantizada (CR-1), `PttConcedido`.
- **Escritorio/Movil/Servicio:** paneles de 11 PRP en Escritorio, pestana "Mas" en movil (formularios alineados con `FormulariosDeFabrica`, cola cifrada AES-GCM), job object, modo portable, refresco de paneles, panadapter SDR interactivo.
- **Docs:** ADR-019 a 044, SCHEMA/ARQUITECTURA/specs al dia, 6 guias nuevas, `DESPLIEGUE.md` 12.6b con el procedimiento real, `PENDIENTES-RESUMEN.md`, `COMMITS-PROPUESTOS.md`.
- **Tests (ultima tanda completa serie):** Dominio 967, Compartido 632, Cli 42, IA 188, Aplicacion 1140, Mobile 504, Escritorio 433, Web 1134/1135, Servicio 2082, Hardware 257 (+7 omitidos), Infraestructura 2804 (+4 omitidos).

### Lo que quedo pendiente
- **Desplegar lo posterior a `99b6ec1`:** deuda de la revision (foro reasigna autor, login por IP, PIN por subred), panel Admin ampliado, movil/guias. Requiere VPN; procedimiento en `DESPLIEGUE.md` 12.6b.
- **Descargas de la portada:** los 3 botones (`/descargas/RadioAficionado-*.tar.gz`) dan 404: nunca se generaron paquetes. Plan: script de empaquetado del Escritorio (win-x64, linux-x64, macOS) + SHA-256, subida fuera del repo, y boton activo solo si el fichero existe. Movil (APK) pendiente de decision (firma).
- **Humano:** revisar la web en navegador en los 11 temas (mapas bajo CSP, SignalR bajo `connect-src 'self'`), SMTP desde `/Admin/Correo`, clave publica del actualizador (`ClavesPublicasActualizacion.Incrustadas`), textos legales (privacidad, novedades), rotar la contrasena de BD en claro en `DESPLIEGUE.md` 12.7 y la contrasena temporal de EA4IPV, hashes del manifiesto Hamlib y contacto en `NOTICES.md`, decision de privacidad antes de aplicar la migracion del buzon.
- **Migracion preparada y NO aplicada:** `postgres-buzon-emergencias-movil` (`MensajesEmergenciaMovil`). Hasta entonces el endpoint da 503.
- **Intermitente conocido:** `BuzonEmergenciasMovilIntegracionTests.Post_RafagaSuperiorAlLimite_Da429ConRetryAfter` falla solo en la suite completa de Web (ver `ERRORES.md`).
- Pruebas con hardware real, WebRTC/Opus (Art. 22), QR en heads Android/iOS, mensajes ya encolados en moviles antiguos (ids viejos), `.snapshots_tmp_baseline.sql` en la raiz (no commiteado), `git rm --cached logs/*.log`, PR a `main`.

### Lo que se vio / aprendio
- Los agentes en paralelo se pisan: compilaciones rotas transitorias y tests rojos "ajenos" eran casi siempre trabajo en curso; la tanda completa en serie al final es la unica fuente de verdad. Memoria: la tanda con ~11 proyectos mato el shell una vez por falta de RAM; ejecutar en serie, un proyecto cada vez.
- Un test que espera algo para siempre aparece como "Test host process crashed" si lo mata un `timeout`: usar `--blame-hang --blame-hang-timeout` para localizarlo (asi se encontro el test de `ColaMensajes` mal montado: canal sin activar y mensaje de ejercicio no confirmado).
- `Task.Delay` fijo en tests es una bomba bajo carga; tests con reloj fijo + `DateTimeOffset.UtcNow` en el codigo son una bomba de fecha (almacen de invitaciones, `RegistrarQsoValidador`).
- `UseStatusCodePagesWithReExecute` convierte cualquier 4xx en la pagina: la accion debe conservar el codigo original o solo actuar en 404 (rompio los 400 de antiforgery).
- El nombre de usuario es editable y se registra sin verificar: nunca usarlo como identidad de autorizacion (H1). El panel y la API de QSO comparan solo por Id.
- La herramienta Bash de este entorno colapsa las dobles barras invertidas; los scripts largos con comillas triples mejor a un fichero. `git add -A` recoge `TestResults/` (ya en `.gitignore`).
- Catalogo DXCC estaba mal numerado en su mayoria (renumerado desde ADIF 3.1.4; contrastar una muestra con arrl.org).
- `SmtpClient` no admite 465 implicito: usar 587 STARTTLS.

### Problemas encontrados
- SSH al servidor bloqueado mientras el usuario estaba en VPN (dos aplazamientos del despliegue); `scp` cortado a mitad sin efectos porque la cadena iba con `&&`.
- Fallo propio de un literal de caracter C# y de `UseStatusCodePagesWithReExecute` que convertia 400 en 404 (ambos corregidos con test).

### Siguiente paso sugerido
1. Con VPN: desplegar el arbol actual (`04365cf`) siguiendo `DESPLIEGUE.md` 12.6b y comprobar CSP, mapas y SignalR en navegador.
2. Empaquetar el Escritorio y arreglar los botones de descarga (404 hoy).
3. Resolver el test intermitente del buzon (aislar el limitador por `WebApplicationFactory`).
4. Revisar `PENDIENTES-RESUMEN.md` seccion 1 y decidir: SMTP real, privacidad del buzon, firma del APK.

## Sesion anterior: 2026-11-27 (puesta al dia de la documentacion viva)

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
