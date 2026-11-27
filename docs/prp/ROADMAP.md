# ROADMAP de PRP — RadioAficionado

> Orden de trabajo (Regla 3 de `CLAUDE.md`). Regla 1: ambicion total. Un PRP por bloque; cada uno pasa por `/project:prp`, `/project:analizar` y `/project:bucle`.
> Actualizado: 2026-11-27 (estado real de cada fila tras las jornadas del 2026-11-26 y 2026-11-27: migraciones Postgres aplicadas en produccion, Web desplegada, auditorias de seguridad y de codigo, paneles de Escritorio y Movil, pagina de invitado del SDR)

## Estado

| # | PRP | Estado | Depende de | Notas |
|---|---|---|---|---|
| 1 | `prp-confirmaciones-qso` (LoTW firmado, eQSL, Club Log, estado por QSO, panel) | Fases 0-6 CONSTRUIDAS y verificadas (Dominio 515, Infraestructura 1009, Servicio 270, Escritorio 120 tests verdes, 2026-11-24); Fases 7-8 CONSTRUIDAS 2026-11-26 (estado en la Web opcional probado con doble en memoria, ADR-030, spec viva, runbook de Postgres NO ejecutado; tests nuevos verdes: Dominio, Infra 304 de confirmaciones, Web, Servicio); tabla `registros_confirmacion` creada en produccion el 2026-11-26 (la sincronizacion de estados con la Web puede activarse); PRP cerrado salvo pruebas manuales | — | Bug real: LoTW sube ADIF sin firmar y las confirmaciones nunca se leen. Prueba E2E con certificado real: manual del usuario |
| 2 | `prp-sistema-temas-ux` (tokens, 5+ temas, alto contraste, daltonismo, componentes, atajos, onboarding) | Fases 0-3 CONSTRUIDAS y verificadas (Compartido 152, Dominio 506, Servicio 198, Web 111 tests verdes, 2026-11-24); Fase 4 (Escritorio/Movil) CONSTRUIDA y verificada (Compartido 216, Escritorio 53, Mobile 17 tests; solucion compila 0 errores); Fases 5-8 CONSTRUIDAS y verificadas 2026-11-26 (componentes y estados, recorrido, 10 temas con sala nocturna y proyector, temas propios, vista previa, programacion, simulador, informe de contraste, ADR-031; Compartido 558, Servicio 70 en Apariencia/Temas, Escritorio, Movil 273 verdes; fallos ajenos en otros PRP); pendientes de PRP: aplicar los estados a todas las pantallas, Apariencia en Web/Movil (DEUDA.md) | — | Antes de las fases de UI de los PRP 1 y 3. Base: Primer (MIT) y OpenWebRX+ (solo inspiracion) |
| 3 | `prp-control-rig-hamlib` (motor Hamlib, catalogo, perfiles, Servicio unico, relay, Escritorio cliente) | Fases 0-6 CONSTRUIDAS y verificadas (Servicio 566, Escritorio 178, Web 130, Dominio 529, Infraestructura 1235 tests verdes, 2026-11-24); Fase 7 extraida a movil; Fase 8 (sin red: verificador, ADR-009/010, ARQUITECTURA.md) y revision de seguridad dirigida HECHAS 2026-11-24 (Servicio 594, Infra 1261, Web 137); falta binario oficial real | — | Fases 0 a 8. Fase 5 usa los temas del PRP 2 |
| 4 | `prp-interoperabilidad-log` (call roster tipo GridTracker/JTAlert, mapa de decodificaciones en vivo, Wavelog, N1MM UDP, Log4OM, compat con apps WSJT-X UDP) | Fases 0-8 CONSTRUIDAS y verificadas 2026-11-24 (Dominio 538, Aplicacion 219, Infra 1381, Servicio 794, Escritorio 192 tests); sin prueba con apps reales | PRP 2 (UI) | Barato y de alto valor |
| 5 | `prp-satelites-doppler-rotor` (Doppler automatico, apuntado de rotor, pasos, alertas) | Fases 0-8 CONSTRUIDAS y verificadas 2026-11-25 (Infra 1504, Servicio 945, Aplicacion 293, Escritorio 224); sin rotor ni radio reales, sin SDP4 | PRP 3 | Une TLE, rig y rotor |
| 6 | `prp-packet-kiss-direwolf` (cliente KISS/AGW, APRS por RF, packet, digipeater opcional) | Fases construibles CONSTRUIDAS y verificadas 2026-11-25 (Dominio 680, Aplicacion 546, Infra 1856, Servicio 1172); sin TNC/Direwolf real; fallo real del proxy rigctl corregido | — | Hoy solo APRS-IS |
| 7 | `prp-calidad-decodificadores` (benchmark contra WSJT-X, multi-stream, jt9/wsprd externos opcionales, ALL.TXT) | Fases construibles CONSTRUIDAS 2026-11-25 (banco, motor jt9 externo, ALL.TXT, sintetico, pantalla Calidad; Aplicacion 408, Servicio 1137); NO alcanzados: 95 % FT8/FT4 propio (falta ft8_lib), JT65/JT9/Q65/WSPR/FT2 solo detectan simbolos | — | Medir primero |
| 8 | `prp-sdr-avanzado` (demodulacion AM/FM/SSB/CW, varios receptores, IQ por TCI/HPSDR, compartir SDR por la web) | Construido (DSP, motor de receptores, fuentes IQ, grabacion, compartir) y, desde 2026-11-27, panadapter interactivo (`sdrPanadapter.js`), pagina web de invitado (`/Sdr/Invitado`) y panel de SDR en Escritorio; pendiente WebRTC/Opus, pellizco tactil, prueba en navegador y con SDR real; auditoria 2026-11 cerrada (M5, M7, M12, H-3) | PRP 3 | Estilo GQRX, SDR++, SDR Console y OpenWebRX+ |
| 9 | `prp-movil-control-remoto` (login por token, panel de radio, paridad con web) | Fases construibles CONSTRUIDAS y verificadas 2026-11-25 (Web 311, Mobile 273); migracion `dispositivos_movil` APLICADA en produccion el 2026-11-26; API movil de la Web ampliada el 2026-11-26 (estacion compartida, emergencias 501, indicativos) y pestana "Mas" del movil (Web 865 y Mobile 426 tests en la ultima ejecucion); sin telefono real, sin push real | PRP 3 (Fase 4) | Se extrae de la Fase 7 del PRP 3 si crece |
| 10 | `prp-ptt-gpio-cm108` (PTT por GPIO y tarjetas CM108) | Fases 0-6 CONSTRUIDAS y verificadas 2026-11-25 (Infra 1612, Servicio 1060, Aplicacion 343); sin hardware real | PRP 3 (Fase 3) | Paridad con WSJT-X |
| 11 | `prp-i18n-web` (i18n de Web y de textos JS) | Fases 0-8 CONSTRUIDAS y verificadas 2026-11-25 (Web 239, Servicio 826, Compartido 289); cierre 2026-11-26: nombres de modos, bandas, continentes y DXCC es/en, vistas de Escritorio (300 literales) y paneles de Movil, puerta de paridad sobre todos los `Recurso*` (Web 561, Servicio 1887, Escritorio 253, Mobile 279); quedan mensajes de ViewModels y bandas en Escritorio (parcialmente cerrados el 2026-11-27: `Esc_Msg_*`, mensajes de Movil y bandas localizadas en Web y Movil; ingles pulido; catalogo DXCC con numeros ADIF 3.1.4, ADR-040)/filtros (DEUDA.md) | PRP 2 | Pendiente en `CONTEXT.md` y `DEUDA.md` |
| 12 | `prp-pruebas-hardware-real` (E2E con radio real, SDR real, emuladores Android e iOS) | Fases construibles CONSTRUIDAS y verificadas 2026-11-26 contra dispositivos simulados (herramienta `ra-pruebas`, simuladores de radio, SDR y TNC, informes con sello y filtro de secretos, `anadir-pendientes`, matriz de supuestos, guias y scripts; Hardware.Tests 257 pasan y 7 se saltan sin hardware); NO probado con radio, SDR, TNC, emulador, telefono ni Mac reales: cada `HW-*` esta en `PENDIENTES.md` (ADR-020) | PRP 3, 8, 9 | Pendiente en `CONTEXT.md` |
| 13 | `prp-saneamiento-tecnico` (baseline EF de Postgres, timestamptz, CVE NU1903, secretos en appsettings, health checks, ARQUITECTURA.md, referencia Web a ModosDigitales) | Fases construibles HECHAS y verificadas 2026-11-24 (Servicio 816, Infra 1416, Web 142, IA 188); Postgres: linea base EF y fechas a `timestamptz` APLICADAS en produccion el 2026-11-26 (historial `__ef_historial_radioaficionado`, ADR-012; falta comparar con un `pg_dump --schema-only`); parcial: DTOs duplicados, specs 76 % con test | — | Lo listado en `DEUDA.md` |
| 14 | `prp-winlink` (correo por HF/packet, Pat o B2F propio; VARA no, es propietario) | Fases 0-5 construibles CONSTRUIDAS y verificadas 2026-11-25 (buzon SQLite cifrado, codec B2F, sesiones por Internet/packet/ARDOP con Pat externo y servidor simulado, API y pantalla es/en; Infraestructura 117, Aplicacion 24, Servicio 37 y Web 7 tests propios en verde); falta Pat/cuenta/TNC/modem reales (`PENDIENTES.md`); panel de Escritorio (estado, bandeja, redactar con plantillas y contactos) CONSTRUIDO el 2026-11-26; endurecida la pasarela (M1, M2, H-5) | PRP 6 | El mas grande |
| 15 | `prp-herramientas-extra` (memorias tipo CHIRP, calculadoras de antena, integracion SatDump) | Construido y verificado 2026-11-25 (motor de calculo y 14 calculadoras, libreta de memorias con CHIRP y formato propio, ejecutor externo con circuito, SatDump, simulador NEC opcional, calculadoras publicas en la Web; Dominio 121, Aplicacion 37, Infra 76, Servicio 41, Web 11 tests de esta funcion); paneles de Escritorio (14 calculadoras y libreta de memorias con importar y exportar) CONSTRUIDOS el 2026-11-26; pendiente: boton dentro de la lista de pasos, contraste con CHIRP/SatDump/nec2c reales; lista cerrada de ejecutables y rutas fuera de paquetes (H3) | — | Descartado: EchoLink (protocolo propietario) |
| 16 | `prp-plataforma-accesibilidad` (exportar/importar config, API OpenAPI y CLI, paquete de diagnostico, atajos, extensiones, actualizador seguro, accesibilidad total, telemetria opcional) | CONSTRUIDO y verificado 2026-11-26 sin red, servidor ni hardware reales (Servicio 1887, Cli 40 y Plataforma de Infraestructura 201 tests verdes): Fase 6 (accesibilidad transversal) y atajos de la Fase 5 (ADR-029); Fases 0-4 y 7-9 y webhooks de la Fase 5: paquetes de configuracion con secretos cifrados y reversion, copias con sumas, restaurar y retencion, carpeta de datos configurable, credenciales locales con permisos y proteccion de escrituras, OpenAPI y visor local, CLI, diagnostico y salud, extensiones con permisos, actualizador firmado ECDSA con reversion, telemetria opt-in y webhooks firmados (ADR-032 a ADR-034, `docs/specs/plataforma.md`). Actualizador y telemetria con dobles locales, desactivados y sin destino. Auditoria 2026-11: clave publica del actualizador incrustada (VACIA hasta publicarla, H2), lista cerrada de ejecutables (H3), `ArchivoSecreto` para los secretos locales (ADR-042), CLI sin token a URL remota (M9). Pendiente: Lanzador y confirmacion de arranque, servidor y clave de actualizaciones, revision con lector y visual, asistente de equipo nuevo (ver `PENDIENTES.md` y `DEUDA.md`). ADR-029 | PRP 2 | Ampliacion triple del maestro |
| 17 | `prp-estacion-compartida-roles` (invitado, solo escucha, operador; cuotas; multioperador) | CONSTRUIDO y verificado 2026-11-26 (roles y permisos, invitaciones, GestorParesWebRtc, arbitro de turnos; migracion Postgres APLICADA en produccion el 2026-11-26, ADR-025/026; panel de Escritorio y pestana de estacion en el movil CONSTRUIDOS el 2026-11-26; cuota desde `PttConcedido` (ADR-038); pendiente audio de invitados sin fuente y prueba real) | PRP 3 (dependencia suave: PRP 9 movil y PRP 20 push) | Ampliacion triple del maestro |
| 18 | `prp-emergencias` (formularios EmComm, mensajes sin conexion, plantillas) | Fases 0-6 CONSTRUIDAS y verificadas 2026-11-26 (formularios como datos y 9 de fabrica, cola con reenvio y canales manuales y automaticos, registro de red e ICS-309, modo emergencia y ejercicio, acceso por PIN con lista cerrada, exportar e importar, cifrado, retencion y copia; Aplicacion 61, Infraestructura 79, Servicio 77, Web 7 tests de emergencias); sin tablet, impresora, organizacion ni Winlink/APRS reales (`PENDIENTES.md`); panel de Escritorio (formularios y red de emergencia) CONSTRUIDO el 2026-11-26; acceso remoto y cola endurecidos en la auditoria 2026-11 (M3, M10, M11, H-4, M-8); falta fase 2 (ADR-023) | PRP 14 (parcial) | Ampliacion triple del maestro |
| 19 | `prp-modo-demo-grabacion` (radio simulada, grabar y reproducir sesiones) | Construido y verificado 2026-11-26 (radio, audio y libro simulados con conmutadores, banda sintetica determinista, estaciones virtuales, aislamiento con inventario de salidas, grabacion con recuperacion, formato `.rasesion` v1, reproduccion con reloj propio, exportacion y anonimizacion, sesiones doradas, kiosco, pantalla es/en y aviso permanente; Aplicacion 64, Infraestructura 78, Servicio 36 y Compartido 1 tests de esta funcion); la Web reutiliza el motor de escenarios para su demostracion (ADR-039); pendiente: panel de Escritorio, adopcion de `TimeProvider` en los servicios existentes, audio sintetico con `ft8code` real y medicion de rendimiento (`PENDIENTES.md`, `DEUDA.md`) | PRP 3 | Ampliacion triple del maestro |
| 20 | `prp-servicios-en-linea` (QRZ/HamQTH, calendario de concursos, spots POTA/SOTA, premios IOTA y WPX, alertas push) | Construido y verificado 2026-11-26 con servidores falsos (Dominio 86, Aplicacion 306, Infraestructura 87, Servicio 44 pruebas del bloque); paneles de Escritorio (servicios en linea) y de Movil (consulta rapida, spots y calendario) CONSTRUIDOS el 2026-11-26; pendiente: push real (FCM/APNs), migracion EF de cache y referencias (hoy JSON) y verificacion contra las fuentes oficiales | PRP 9 (push) | Ver `PENDIENTES.md` y `DEUDA.md` |
| 21 | Trabajo transversal sin PRP propio: **paridad Web/app con demostracion** (`docs/analisis/paridad-web-app.md`, ADR-039) | CONSTRUIDO 2026-11-26 (`/Operacion`, `/Dxcc`, `/Satelites`, `/Contest`, `/Activaciones`, `/Roster`, regla anonimo = demostracion y sesion = propios) y DESPLEGADO el 2026-11-27; pendiente: DX Cluster y waterfall reales del propietario en `/Operacion` (`prp-web-dxcluster-waterfall-real`) | PRP 9 | Equivale al futuro `prp-paridad-web-dxcc-satelites` |
| 22 | Trabajo transversal sin PRP propio: **marca ETER y pulido de paginas** (ADR-036) en Web y Servicio, **seguridad de cuenta** (cambiar contrasena, verificar correo, restablecer) y **auditorias de seguridad y de codigo del 2026-11-26** (`docs/auditoria/`; ADR-037, ADR-038, ADR-041, ADR-042) | CONSTRUIDO 2026-11-26 y 2026-11-27 (C1 solo comprobado en `dxcluster.js`, H1 a H5, M1 a M14 de seguridad y CR-1, H-1 a H-5, M-1 a M-12 de codigo corregidos con tests de regresion; LOW sin tratar; deuda restante en `DEUDA.md`); revision visual pendiente (`PENDIENTES.md`) | PRP 2 | Sin commit |

**Plan maestro:** `prp-maestro-plataforma.md` (orquesta todo lo anterior, sin frenar, sin commits hasta el final).

## Orden recomendado

```
1 confirmaciones ──┐
2 temas ───────────┼─► 3 hamlib (Fases 0-8) ─► 5 doppler/rotor ─► 8 SDR avanzado
                   │                          ─► 9 movil ─► 12 hardware real
                   ├─► 4 interoperabilidad
                   └─► 11 i18n
En paralelo, sin dependencias: 6 packet, 7 decodificadores, 13 saneamiento
Al final: 10 PTT GPIO, 14 Winlink, 15 extras
```

## Reglas de paso

- Un PRP no empieza el bucle si `/project:analizar` da algun CRITICAL.
- Cada PRP archivado actualiza `docs/specs/{area}.md` y `ARQUITECTURA.md` (bucle Paso 5).
- Los huecos de cada PRP van a `DEUDA.md`; lo que se descarta con motivo se anota aqui.


## PRP futuros propuestos por la ampliacion triple (sin abrir)

> Ideas recomendadas que no caben en su PRP de origen. Se abren cuando toque, por orden de valor. Fuente: informes de redaccion del 2026-11-23.

| PRP futuro | Origen | Idea |
|---|---|---|
| `prp-extensiones-codigo` | plataforma-accesibilidad | Extensiones en proceso (DLL) con aislamiento y permisos |
| `prp-utilidades-enlace` | plataforma-accesibilidad y herramientas-extra | Presupuesto de enlace, PMR y calculos de propagacion de enlace |
| `prp-voz-escritorio-movil` | plataforma-accesibilidad | Voz: dictado y lectura de pantalla propia |
| `prp-glosario-radioaficion` | plataforma-accesibilidad | Glosario y ayuda contextual del hobby |
| `prp-temas-comunidad` | plataforma-accesibilidad y sistema-temas-ux | Temas compartidos por la comunidad |
| `prp-kiosco-solo-lectura` | plataforma-accesibilidad | Modo kiosco y de solo lectura (clubes, demostraciones) |
| `prp-perfil-rendimiento` | plataforma-accesibilidad | Perfil de rendimiento y medidor de recursos |
| `prp-comparador-configuraciones` | plataforma-accesibilidad | Comparar y fusionar configuraciones entre equipos |
| `prp-winlink-protocolo-propio` | winlink | Sesion B2F propia, P2P y pasarela propia |
| `prp-winlink-fase-2` | winlink | Panel de Escritorio (Avalonia), etiquetas y reglas del buzon, correo a Internet y listas de distribucion, informes de posicion hacia APRS y Winlink, objeto de trabajo de Windows para la pasarela, verificacion contra Pat real |
| `prp-packet-modem-afsk` | packet | Modem AFSK propio sin Direwolf |
| `prp-interoperabilidad-fase-2` | interoperabilidad | Segunda tanda de integraciones de log |
| `prp-emergencias-fase-2` | emergencias | Segunda tanda de formularios y canales |
| `prp-movil-logbook-offline` | movil | Logbook sin conexion en el movil |
| `prp-movil-voz-remota` | movil | Voz remota y audio por red en el movil |
| `prp-seguridad-avanzada` | movil | Dispositivos de confianza, doble factor y auditoria ampliada |
| `prp-ptt-heredado` | ptt | PTT para equipos antiguos (puerto paralelo, interfaces raras) |
| `prp-ptt-por-red` | ptt | PTT por red entre equipos |
| `prp-ptt-hombre-muerto` | ptt | Pulsador de seguridad (hombre muerto) |
| `prp-despliegue-reproducible` | saneamiento | Despliegue reproducible y entornos |
| `prp-otros-proveedores-bd` | saneamiento | Otros proveedores de base de datos |
| `prp-resiliencia-web` | saneamiento | Resiliencia y degradacion de la Web |


## Contratos compartidos y duenos (resolucion de solapes entre PRP)

> Regla: cada pieza compartida tiene UN dueno que la crea; los demas PRP la reutilizan o la amplian, nunca la redefinen. Si al construir un bloque falta la pieza del dueno, ese bloque crea el minimo y lo anota en `PENDIENTES.md`. Actualizado: 2026-11-23.

| Pieza | Dueno | Quien la reutiliza o amplia |
|---|---|---|
| `IAlmacenCredenciales`, `AlmacenCredencialesProtegido` y el enum `ServicioExterno` | `confirmaciones-qso` (Fase 1) | interoperabilidad (amplia el enum con `Wavelog`), packet (`AprsIs`), winlink (`Winlink`), servicios-en-linea, plataforma-accesibilidad y saneamiento (clave `Remoto:ClaveApi`) reutilizan la misma interfaz |
| `IProtectorDatosLocales` (cifrado en reposo con Data Protection) | `confirmaciones-qso` (Fase 1, mismo mecanismo) | winlink (`CifradorBuzon`), emergencias (`CifradorEmergencias`), plataforma-accesibilidad (`CifradorFrasePaso`) |
| `ICoordinadorPtt` (arbitro y limite de 180 s) | `control-rig-hamlib` (Fase 4, version minima) | `ptt-gpio-cm108` anade proveedores CM108/GPIO y DTR/RTS reales; packet y winlink usan `IReservaTransmision` |
| `IReservaTransmision` | `packet-kiss-direwolf` | winlink (pausar baliza y digipeater), emergencias |
| `IEnlaceTnc` | `packet-kiss-direwolf` | winlink, emergencias, movil-control-remoto (TNC Bluetooth) |
| Middleware de credencial local con permisos (API local del Servicio) | `plataforma-accesibilidad` | emergencias (permiso `emergencias` con lista cerrada de rutas y PIN como tipo de credencial), control-rig-hamlib (ruta local de aprobacion de perfiles) |
| `ServicioBackup` y su punto de extension de "fuentes de copia" | `plataforma-accesibilidad` | emergencias y winlink anaden fuentes; tests de caracterizacion compartidos |
| `ServidorUdpWsjtx` (emisor y receptor) | `interoperabilidad-log` | modo-demo-grabacion usa su gancho de demo (se construye DESPUES de interoperabilidad); `GrabadorUdp` (trafico UDP) es distinto de `GrabadorSesion` (eventos de sesion) |
| `ControladorTimeoutPtt` de la Web | `control-rig-hamlib` | Se conserva como segunda barrera y se conecta (hoy nadie llama `RegistrarPttActivo`) |
| Tipos de confirmacion | `confirmaciones-qso` | Hay 3 tipos con nombre parecido: el record `ConfirmacionQso` de `Dominio/Dxcc` (premios), el de `Dominio/Interfaces` y la entidad `RegistroConfirmacion`; no reutilizar el nombre `ConfirmacionQso` para nada nuevo |
| Numeracion de ADR | Siguiente numero libre de `docs/adr` AL ARCHIVAR cada PRP | Los numeros que citan los PRP (011 a 017) son orientativos; ADR-009 y ADR-010 son de Hamlib |
| Orden de construccion con solape de ficheros | Serie, nunca paralelo | interoperabilidad antes que modo-demo; confirmaciones antes que servicios-en-linea, winlink y emergencias |

PRP futuros adicionales citados por los PRP: `prp-concursos`, `prp-winlink-fase-2`, `prp-packet-fase-2`, `prp-emergencias-fase-2` e `prp-interoperabilidad-fase-2` (fldigi).

### Piezas compartidas anadidas tras el analisis del lote 4

| Pieza | Dueno | Quien la reutiliza o amplia |
|---|---|---|
| Limitador de ritmo y circuit breaker (Art. 19) como componentes comunes reutilizables | `confirmaciones-qso` (Fase 3) | interoperabilidad (Wavelog y entrada UDP), packet, winlink, servicios-en-linea. Revisar donde los ubica el constructor antes de usarlos |
| `IProveedorPush` y la tabla `dispositivos_movil` (token push) | El primero en construirse entre `movil-control-remoto` y `servicios-en-linea` crea el contrato | El otro lo reutiliza. La implementacion real de FCM/APNs vive en `servicios-en-linea`; movil solo la deja preparada |
| `IArbitroTurnos` (turnos) | `estacion-compartida-roles` | El PTT lo ejecuta SIEMPRE `ICoordinadorPtt` |
| `ptt-gpio-cm108` | Depende de la **Fase 4** de control-rig (no de la 3) | Extiende `ICoordinadorPtt`; mantiene `IControladorPtt` como proveedor y no redefine el arbitro |

### PRP futuros anadidos por el lote 4

| PRP futuro | Origen | Idea |
|---|---|---|
| `prp-confirmaciones-fase-2` | confirmaciones | Credito DXCC por contacto, Club Log en tiempo real, autenticidad de eQSL, etiquetas de buro, salud del log, historial auditable, ventana programable, aviso de caducidad, subida de Cabrillo y de logbook a QRZ |
| `prp-estacion-chat` | estacion-compartida | Chat de estacion |
| `prp-estacion-club-custodios` | estacion-compartida | Club con custodios |
| `prp-estacion-multi-radio` | estacion-compartida | Varios radios por estacion |
| `prp-estacion-escucha-anonima` | estacion-compartida | Escucha anonima |
| `prp-servicios-expediciones-dx` | servicios-en-linea | Expediciones DX |
| `prp-servicios-spots-propios` | servicios-en-linea | Spots propios |
| `prp-servicios-concursos-traducidos` | servicios-en-linea | Nombres de concursos traducidos |
| `prp-servicios-cache-publica` | servicios-en-linea | Cache publica |
| `prp-servicios-subida-cabrillo-qrz` | servicios-en-linea | Subida de Cabrillo a los organizadores y del logbook a QRZ (con `prp-confirmaciones-fase-2`) |
| `prp-servicios-alertas-accesibles` | servicios-en-linea | Voz sintetizada y vibracion en las alertas del movil (con el PRP de accesibilidad) |
| `prp-servicios-conexion-medida-movil` | servicios-en-linea | Reduccion de consultas en conexiones medidas del movil (el Servicio ya duplica el intervalo con "conexion medida") |
| `prp-servicios-tiempo-real-y-paneles` | servicios-en-linea | Spots unificados por SignalR en tiempo real, paneles de Avalonia y vistas de Mobile, tabla EF de cache y referencias (ver `DEUDA.md`) |

### Decisiones de coordinacion tras los analisis de los lotes 1 y 3

- **Mecanismo unico de credencial local del Servicio:** el middleware de `plataforma-accesibilidad` (permisos `control`, `emergencias`...). El token local de aprobacion de perfiles de Hamlib, el PIN de emergencias y los endpoints locales de PTT lo usan; nadie crea otro.
- **Movil:** el PRP `movil-control-remoto` es dueno del esquema de token de la Web, del cliente SignalR de Mobile, del registro de telefonos (`dispositivos_movil`) y de verificar y persistir el anillo de claves de Data Protection de la Web; `servicios-en-linea` lo reutiliza. La Fase 7 de Hamlib queda extraida a ese PRP. Dependencias: movil Fase 4 depende de Hamlib Fase 4; PTT Fase 1 depende de Hamlib Fases 3 y 4; movil usa los temas (Fase 4 de temas antes de la Fase 4 de movil, o referencia a Compartido primero).
- **`ServicioExterno` / `IAlmacenCredenciales`:** se amplian con valores al FINAL del enum (`QslPapel`, `Wavelog`, `AprsIs`, `Winlink`, `RelayWeb`); nunca se reordena ni se renumera.
- **Emisor de webhooks:** el de `plataforma-accesibilidad` (`EmisorWebhooks`); `servicios-en-linea` lo reutiliza para `ProveedorPushWebhook`.
- **Fechas en tablas nuevas:** texto ISO "O" (ADR-008) hasta que saneamiento convierta; cada PRP avisa a saneamiento de sus columnas de fecha.
- **`MemoriasRadio` (herramientas-extra):** la entidad se excluye de Npgsql (`Ignore`), para que la baseline EF de Postgres de saneamiento no la incluya.
- **Idiomas cargables en caliente (extensiones de plataforma):** `i18n-web` define una capa de superposicion JSON, porque los `.resx` no se cargan en caliente.
- **`ARQUITECTURA.md` y specs:** cada PRP las crea si no existen y las AMPLIA si existen; nunca sobrescribe. `ci.yml` y `.gitignore` los tocan saneamiento y pruebas-hardware: ampliar, no sobrescribir.
- **Memorias:** `memorias-sdr.json` (frecuencias SDR) y `MemoriasRadio` (canales de radio) son conceptos distintos; unificar solo la pantalla al implementar.

### PRP futuros anadidos por los lotes 1 y 3

| PRP futuro | Origen | Idea |
|---|---|---|
| `prp-estadisticas-en-bd` | saneamiento | Estadisticas calculadas en la base de datos |
| `prp-temas-extra` | sistema-temas-ux | Fuente para dislexia, modo anti-quemado OLED, captura con datos difuminados |
| `prp-herramientas-extra-fase-2` | herramientas-extra | Repetidores desde directorios, caducidad de memorias, modo campo, cuaderno de antenas |
| `prp-i18n-comunidad` | i18n-web | Paquetes de idioma de la comunidad y avisos legales por pais |

### Decisiones de coordinacion tras el analisis del lote 5

- **Pares WebRTC e invitaciones:** un unico `GestorParesWebRtc` y UNA tabla de invitaciones (`invitaciones_estacion`), dueno `estacion-compartida-roles`; `sdr-avanzado` (Fase 7) los usa mediante `IProveedorInvitacionesSdr`. Roles anade un permiso `EscucharSdr` y deja de decir que el acceso anonimo "pasa al PRP de SDR".
- **Rotor y seguimiento:** el rotor y los VFO en seguimiento NO son controlables por un operador o invitado remoto; solo el propietario puede detenerlos (parada de emergencia via `ICoordinadorPtt`). Roles lo declara.
- **Modo demo:** `interoperabilidad-log` registra su emisor, receptor y clientes (Wavelog, N1MM) en el registro de salidas de demo y respeta "cerrado por defecto"; su `GrabadorUdp` es una pista de `.rasesion`, no un reproductor aparte. `movil-control-remoto` reutiliza `ControlRigSimulado` (Infraestructura, dueno `modo-demo-grabacion`) y no define su propia `RadioSimulada`.
- **Kiosco:** el kiosco automatico es de `modo-demo-grabacion`; el futuro `prp-kiosco-solo-lectura` queda solo para "solo lectura". El paquete de diagnostico de plataforma acepta la sesion anonimizada de la demo.
- **Comparador unico:** `ComparadorDecodificaciones` (casos dorados y sesiones doradas son lo mismo), dueno `calidad-decodificadores`; la demo lo reutiliza.
- **Comprobador de reloj:** `IComprobadorRelojSistema` compartido, dueno `satelites-doppler-rotor`; `servicios-en-linea` y `winlink` lo reutilizan (no cada uno su propia comprobacion de hora).
- **Hamlib:** debe confirmar que su distribucion trae `rotctld.exe` (Fase 8) y que `ICoordinadorPtt` esta en la Fase 4.
- **Pruebas de hardware:** las capturas de referencia de SDR las cubre parcialmente `calidad-decodificadores`; `pruebas-hardware-real` las reutiliza.

### PRP futuros anadidos por el lote 5

| PRP futuro | Origen | Idea |
|---|---|---|
| `prp-concursos-escenarios` | satelites, demo | Escenarios de concurso simulados para practicar |
| `prp-modo-clase` | demo | Modo clase para ensenanza |
| `prp-skimmer` | sdr-avanzado | Skimmer de CW y digital sobre SDR |
| `prp-sdr-sensor` | sdr-avanzado | SDR como sensor (balizas, ruido, propagacion) |
| `prp-calibracion-automatica` | sdr-avanzado | Calibracion automatica del SDR y del radio |
| `prp-escenario-satelite-demo` | demo | Paso de satelite simulado coordinado con `satelites-doppler-rotor` |
| `prp-firma-integridad-sesiones` | demo | Firmar la integridad de una sesion como evidencia de operacion (concursos) |
| `prp-compartir-sesion-enlace` | demo | Compartir una sesion por enlace desde la web con permisos de solo lectura |
| `prp-seudonimizar-terceros` | demo | Seudonimizar indicativos de terceros al compartir sesiones publicamente |
| `prp-paridad-web-dxcc-satelites` | web | **CONSTRUIDO 2026-11-26 sin PRP** (fila 21 del estado): DXCC/premios, pases de satelite, contest, activaciones y roster en la Web con demo y propios (ver `docs/analisis/paridad-web-app.md`) |
| `prp-web-dxcluster-waterfall-real` | web | DX Cluster y waterfall reales del propietario en `/Operacion` (relay del servicio local, solo lectura) |
