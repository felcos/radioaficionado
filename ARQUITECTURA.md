# Arquitectura: RadioAficionado

> **Fuente de verdad de la arquitectura VIGENTE.** Describe COMO esta montado el sistema hoy: capas, modulos, dependencias permitidas, integraciones y stack real. No describe el historial de decisiones (eso vive en `docs/adr/`).
>
> **Regla de actualizacion:** este archivo NO se edita a mano durante el desarrollo. Se actualiza SOLO en el Paso 5 de `/project:bucle`, cuando el PRP incluye un **Delta de arquitectura**. Asi nunca se desincroniza del codigo.
>
> Es el gemelo estructural de `SCHEMA.md` (datos, Art. 21) y de `docs/specs/` (comportamiento): tres fuentes de verdad vivas, una por dimension.
>
> **Origen de este archivo:** creado el 2026-11-24 (Fase 8 de `control-rig-hamlib`) a partir de los `.csproj` reales y de ADR-001 a ADR-010. Las dependencias de la tabla salen de las referencias de proyecto del repositorio, no de la intencion.

**Estilo:** Clean Architecture compartida entre dos presentaciones ASP.NET (Servicio local y Web publica), una de escritorio (Avalonia) y una movil (ver ADR-001, ADR-007)
**Ultima actualizacion:** 2026-11-27 (puesta al dia documental: Web con demo y cuenta, API movil de la Web, cabeceras de seguridad y CSP con nonce, proxies reenviados, `ArchivoSecreto`, `PttConcedido` y `LiberacionPendiente` del coordinador de PTT, pagina de invitado del SDR, Postgres de produccion con migraciones aplicadas el 2026-11-26; antes 2026-11-25, PRP: herramientas-extra, fases 0 a 5 y 7 y la 6 opcional; antes packet-kiss-direwolf, fases construibles; antes calidad-decodificadores, fases construibles; antes ptt-gpio-cm108, fases construibles 0 a 6; antes satelites-doppler-rotor, fases construibles 0 a 8; antes i18n-web, fases construibles 0 a 8; antes 2026-11-24, saneamiento-tecnico, fases construibles; antes interoperabilidad-log, Fases 0 a 7; antes control-rig-hamlib, Fases 0 a 6 y 8; la Fase 7 de Hamlib, movil, es del PRP `movil-control-remoto`)

---

## Diagrama

```mermaid
flowchart LR
    subgraph Casa["PC de casa (usuario)"]
        Esc["Escritorio (Avalonia)"]
        Lan["Lanzador (WebView2)"]
        Srv["Servicio local ASP.NET :5200\nHubs SignalR + API local"]
        Rigd["rigctld (proceso hijo, GPL)\n127.0.0.1, puerto dinamico"]
        Rotd["rotctld (proceso hijo opcional, GPL)\n127.0.0.1:4533"]
        Rot[("Rotor de antena")]
        Prox["Proxy rigctl local\n127.0.0.1:4533 (opt-in)"]
        Apps["WSJT-X, GridTracker, JTAlert, N1MM+, loggers"]
        Udp["Emisor UDP (puerto efimero)\nReceptor UDP 127.0.0.1 (opt-in)\nN1MM+ 12060 (opt-in)"]
        Radio[("Radio
(CAT serie / red)")]
        Tnc[("TNC fisico o Direwolf (proceso aparte, GPL)\nKISS TCP/serie, AGW")]
        Ptt[("PTT por hardware propio\n(tarjeta CM108 por HID o pin GPIO)")]
        Esc -- "SignalR /hubs/rig" --> Srv
        Lan -- "WebView localhost" --> Srv
        Srv -- "TCP loopback" --> Rigd
        Srv -- "TCP loopback (seguimiento de satelites)" --> Rotd
        Srv -- "ArgumentList, carpeta temporal propia (calidad de decodificadores)" --> Jt9
        Rotd --> Rot
        Srv -- "CAT nativo (respaldo)" --> Radio
        Srv -- "informe HID / nivel del pin (coordinador unico de PTT)" --> Ptt
        Ptt --> Radio
        Rigd --> Radio
        Srv -- "KISS o AGW, transmision opt-in por ICoordinadorPtt" --> Tnc
        Tnc --> Radio
        Apps -- "rigctl texto" --> Prox
        Prox --> Srv
        Srv <-- "UDP WSJT-X, XML N1MM+" --> Udp
        Udp <--> Apps
    end
    subgraph Nube["Servidor publico (ham.felcos.es)"]
        Web["Web ASP.NET :5700\nIdentity + foro + relay"]
        PG[("PostgreSQL")]
        Web --> PG
    end
    Wave["Wavelog / Cloudlog (instancia del usuario)"]
    Aprsis["APRS-IS (iGate opcional)"]
    Srv -- "TCP, codigo de acceso cifrado" --> Aprsis
    Srv -- "HTTPS POST /api/qso (clave cifrada, opt-in)" --> Wave
    Navegador["Navegador / Movil"] -- "WSS, cookie Identity" --> Web
    Srv -- "WSS tunel, clave API (estado de solo lectura del seguimiento)" --> Web
    Navegador -. "unica orden: DetenerSeguimiento (propietario)" .-> Web
```

```mermaid
flowchart TB
    Compartido --> Dominio
    Dominio --> Aplicacion
    Dominio --> Infraestructura
    Aplicacion --> Infraestructura
    Infraestructura --> Sqlite[Infraestructura.Sqlite]
    Infraestructura --> Postgres[Infraestructura.Postgres]
    Dominio --> NativoRig[Nativo.Rig]
    Dominio --> NativoPacket["Nativo.Packet (KISS, AGW, Direwolf)"]
    NativoPacket --> Servicio
    Dominio --> NativoOtros["Nativo.Dsp / Audio / ModosDigitales / Rotador / Sdr"]
    Sqlite --> Servicio
    Sqlite --> Escritorio
    NativoRig --> Servicio
    NativoOtros --> Servicio
    Postgres --> Web
    NativoRig --> Herramientas[Herramientas.Hamlib]
    Aplicacion --> Benchmark["Benchmark (consola)"]
    Infraestructura --> Benchmark
    NativoOtros --> Benchmark
```

## Capas y dependencias permitidas

Las flechas de "Puede depender de" son las referencias de proyecto reales (verificadas en los `.csproj`).

| Capa / proyecto | Responsabilidad | Puede depender de | NO puede depender de |
|------|-----------------|-------------------|----------------------|
| `Compartido` | Excepciones, constantes, contratos del relay (`ComandoRemotoRig`, `RespuestaRemotoRig`, `TipoComandoRig`, DTO de estado), catalogo de temas y sus recursos web, comandos de interfaz, **seguridad HTTP y de ficheros** (`Seguridad/`: `PoliticaCabecerasSeguridad` con CSP y nonce, `ArchivoSecreto` con permisos 0600 o ACL del usuario desde el primer byte), **registro de idiomas y utilidades de i18n** (`Idiomas/`: `IdiomasDisponibles`, `RegistroIdiomas`, `DiccionarioJs`, `ReglasPlural`, `ValidadorMarcadores`, `PseudoLocalizador`, `FormatosRegionales`, `PreferenciaIdioma`, `NombresRadio`: modos, bandas, continentes y entidades DXCC es/en, ADR-035) y `ra-i18n.js` y `nombres-radio-{es,en}.json` embebidos | nada | cualquier otro proyecto |
| `Dominio` | **Packet y APRS (`Packet/`, `Aprs/`):** `IEnlaceTnc` y `ConfiguracionTnc`, codificacion pura de KISS (`CodificadorKiss`, `DecodificadorKiss`) y de AX.25 (`TramaAx25`, `DireccionAx25`, `ConversorAx25` a texto TNC2 y de vuelta), `IdentificadorAprs`, `FuentePaquete`, `InterpreteAprs` (mensajes con ack y rej, Mic-E, meteorologia, telemetria, estado), `IControladorTransmision`, `IReservaTransmision`, `IEmisorAprs`, `IRegistroTramas`, `IPasarelaAprsIs`, `IGestorProcesoTnc` y la configuracion (`ConfiguracionPacket`) con su validador; `ServicioExterno.AprsIs`. **Calidad de decodificadores (`Calidad/`):** `MotorDecodificacion`, `CapacidadDecodificacion`, `IDecodificadorAutodescrito`, `MensajeReferencia`, `IMotorDecodificacionExterno`, `ICodificadorTonos`, `IGeneradorMaterialSintetico`, `IAlmacenHistorialWsjtx`, `LineaHistorial` y `FormatoWav` (lectura y escritura de WAV PCM de 16 bits). Entidades, objetos de valor, interfaces (repositorios, `IControlRig`, `ICoordinadorPtt`, `ICatalogoRadios`, `IGestorMotorRig`...), `PerfilRadio` (con `ConfiguracionPtt`), **contratos de PTT** (`IControladorPtt`, `IDispositivoHid`/`IProveedorHid`, `IPuertoGpio`/`IProveedorGpio`, `ICatalogoDispositivosPtt`, `IRegistroTransmisiones`, `IAlmacenBloqueoPtt`; sin ninguna biblioteca de HID ni de GPIO) | Compartido | Aplicacion, Infraestructura, Nativo.*, presentaciones |
| `Aplicacion` | **Packet y APRS (`Packet/`):** `ControladorTransmision` (activacion expresa, aviso legal, plan de bandas, reserva, PTT por `ICoordinadorPtt`, limite por minuto y registro auditado), `ConcentradorAprs`, `GestorMensajesAprs`, `ServicioBaliza`, `ServicioDigipeater`, `ServicioIgate`, `EmisorAprsRf`, `ConstructorPaquetesAprs`, `PresetsFrecuenciaAprs`, `ReproductorTramas`, `LimitadorPorVentana`: logica pura sin red. **Calidad de decodificadores (`Calidad/`):** `BancoDePruebas`, `ComparadorDecodificaciones`, `CalculadorSensibilidad`, `FusionadorDecodificaciones`, `PoliticaCarga`, `InformeCalidad` y su exportador (CSV, Markdown, HTML local), `ComparadorInformes`, `VerificadorUmbrales`, `SugeridorMotor` y `MonitorSaludDecodificacion`. Casos de uso (MediatR), validadores, gestion de perfiles de radio (`GestorPerfilesRadio`, `ValidadorPerfilRadio`, `ValidadorConfiguracionPtt`, `DerivadorValoresPerfil`, `ExportadorPerfilesRadio`), ****calculos del seguimiento de satelites** (`Satelites/`: `CalculadorDoppler`, `ReglaRelacionTranspondedor`, `LimitadorRotor`, `PlanificadorSeguimiento`, `EvaluadorAlertasPasos`, `FiltroPasos`, `GeneradorCalendarioIcs`, `PortabilidadAjustesSeguimiento`: logica pura), **motor de necesidades de interoperabilidad** (`IndiceLogbook`, `EvaluadorNecesidades`, `RosterEnVivo`, `DetectorDuplicados`, `AnalizadorMensajeCq`, resolucion de entidades y tabla de prefijos): logica pura, sin red ni presentacion | Dominio, Compartido | Infraestructura, Nativo.*, presentaciones |
| `Infraestructura` | **Packet y APRS:** `InterpretePaqueteAprs`, `ClienteAprsRf` (misma interfaz que Internet), `GrabadorTramas` (registro rotativo) y `AlmacenMensajesAprsJson`; `ParserAprs` y `ClienteAprsIs` (ahora `IPasarelaAprsIs`). **Calidad (`Calidad/`):** `EjecutorProcesos` (sin shell, tiempo maximo, arbol de procesos), `DetectorInstalacionWsjtx`, `ValidadorRutaMotor`, `MotorExternoWsjtx` (jt9 y wsprd), `CodificadorTonosFt8Externo` (ft8code), `ParserHistorialWsjtx`, `ImportadorHistorialWsjtx`, `AlmacenHistorialWsjtxJson` y `AlmacenInformes`. EF Core, repositorios, **comprobaciones de salud** (`ComprobacionBaseDeDatos`, `ComprobacionServicioOpcional`), ADIF (generador, lector, perfiles por programa, campos desconocidos), APRS, DX Cluster, confirmaciones (LoTW, eQSL, Club Log), propagacion, **satelites** (`PropagadorSgp4` SGP4 completo, `GeometriaObservador`, `CalculadorOrbital` con suma de verificacion y predictor refinado, `ServicioSatelites` con copia en disco y reintentos, `AlmacenTleEnDisco`), **comprobador de hora SNTP** (`Reloj/`), QSL, **interoperabilidad** (`ClienteWavelog`, `ServicioEntregaWavelog`, `ServicioImportacionContactos`, `ParserN1mmXml`, `FormateadorN1mm`, `CargadorPrefijos`), **PTT** (`Ptt/`: `RegistroTransmisionesJsonl` en `transmisiones.jsonl`, `AlmacenBloqueoPttJson` en `bloqueo-ptt.json`) | Dominio, Aplicacion, Compartido | Nativo.*, presentaciones |
| `Infraestructura.Sqlite` | BD local (Servicio, Escritorio, Mobile) | Infraestructura | Postgres, presentaciones |
| `Infraestructura.Postgres` | BD publica (Web) con snake_case solo aqui (ADR-008); **migraciones del contexto principal** (`Migraciones/`: linea base y fechas `timestamptz`, historial propio `__ef_historial_radioaficionado`, ADR-012) y fabrica de diseno sin conexion | Dominio, Infraestructura | Sqlite, presentaciones |
| `Nativo.Rig` | Control de radio: catalogo de Hamlib, gestor del proceso `rigctld`, clientes (`ClienteRigctld`, `ClienteCatSerial` de respaldo), decoradores (split, transverter, metodo de PTT), puertos, **empaquetado y verificacion de Hamlib**, **PTT con hardware propio** (`Ptt/`: `ControladorPttCm108` por HID con `HidSharp`, `ControladorPttGpio` con `System.Device.Gpio` y respaldo sysfs, controladores de orden, lineas serie y VOX, `CatalogoDispositivosHid`, `FabricaControladoresPtt`, `InformeCm108`) | Compartido, Dominio | Aplicacion, Infraestructura, presentaciones |
| `Nativo.Dsp`, `Nativo.Audio`, `Nativo.ModosDigitales` | FFT, audio, decodificadores (`ModosDigitales` incluye ademas el generador de material sintetico `GeneradorMaterialSintetico`, el sintetizador `SintetizadorFt8` y los canales de decodificacion `CanalDecodificacion`; los decodificadores propios declaran su capacidad real con `IDecodificadorAutodescrito`) | Compartido, Dominio | Aplicacion, Infraestructura, presentaciones |
| `Nativo.Rotador` | Cliente de `rotctld` (`ClienteRotctld`, tambien recorrido extendido y parada confirmada) y gestor del proceso (`GestorProcesoRotctld`: solo `127.0.0.1`, `ArgumentList`, PID huerfano, degradacion si falta el ejecutable) | Compartido, Dominio | Aplicacion, Infraestructura, presentaciones |
| `Nativo.Packet` | Enlaces con el TNC: base comun (`EnlaceTncBase`: estados, reconexion 1, 2, 4, 8 s con tope de 15 s, disyuntor, limites de tamano y de frecuencia), `ClienteKissTcp`, `ClienteKissSerie` (`System.IO.Ports`), `ClienteAgw` (cabecera de 36 bytes, puertos y sesiones conectadas), `EnlaceTncConmutable` y `GestorProcesoDirewolf` (`ArgumentList`, objeto de trabajo de Windows, PID huerfano, disyuntor de reinicios) | Compartido, Dominio | Aplicacion, Infraestructura, presentaciones |
| `Nativo.Sdr` | Radios SDR: `MotorReceptores` (varios receptores virtuales sobre un mismo IQ con cola acotada, carga y perdidas), `CanalReceptorDsp` (cadena de demodulacion), `FuenteIqSintetica`, `FuenteIqSoapy` y la capa SoapySDR conservada (ADR-019) | Dominio, Nativo.Dsp | Aplicacion, Infraestructura, presentaciones |
| `IA` | ML.NET (propagacion) | Compartido, Dominio | capas superiores |
| `Servicio` (ASP.NET) | **Packet y APRS por radio (ADR-018):** `ServicioPacket` (orquestador y tareas de fondo: baliza, reintentos de mensajes, reconexion del iGate), `RepositorioConfiguracionPacket` (`packet.json`), `ProveedorEstacionPacket`, `PacketApiController` (`/api/packet/*`, loopback y cabecera `X-Panel-Rig`), `HubPacket` (`/hubs/packet`, solo servidor a cliente) y la pantalla Packet y APRS. **Calidad de decodificadores:** `ServicioCalidad` (motor externo, mediciones en segundo plano de una en una, informes, ajustes, casos dorados), `ServicioSaludDecodificacion`, `CalidadApiController` (`/api/calidad/*`, loopback y cabecera del panel) y la pantalla "Calidad". **Unico dueno del hardware del radio** (ADR-010) y **de los sockets de interoperabilidad** (ADR-011): hubs SignalR (incluido `/hubs/roster`), API local (`/api/roster`, `/api/interop`), arbitro de PTT (**`CoordinadorPtt`: unico punto de PTT con limite configurable, bloqueo, registro y avisos**), **estado seguro** (`ServicioEstadoSeguroPtt`, `VigilanteEnergiaPtt`, `CorteDeAudioPorPtt`, `BufferAvisosPtt`), API local `/api/control-rig/ptt/*` (token de sesion local), proxy rigctl, relay hacia la Web, seguridad local, `EmisorUdpWsjtx`, `ReceptorUdpWsjtx`, `ServicioN1mm`, `ProcesadorMensajesUdp`, `GrabadorUdp`, `ReproductorUdp`, `VigilanteCarpetaAdif`; **seguimiento de satelites** (ADR-014; `Satelites/`: `ServicioSeguimientoSatelite` con maquina de estados, vigilante de latido y parada de emergencia, `ServicioAlertasPasos`, `AutodiagnosticoSeguimiento`, `ConexionRotorRotctld`, ajustes y resumenes en JSON, `HubSeguimiento` `/hubs/seguimiento` de solo lectura, API local `/api/seguimiento-satelites` y `/api/satelites`); **localizacion con prefijo de cultura derivada del registro de idiomas** (`Idiomas/`: `ConfiguracionIdiomasServicio`, `LocalizadorConRespaldo`, `FiltroIdiomaGuardado`; `/i18n/*`) | Dominio, Aplicacion, Infraestructura, Infraestructura.Sqlite, todos los Nativo.*, IA, Compartido | Infraestructura.Postgres, Web |
| `Web` (ASP.NET) | Usuarios (Identity), foro, claves API, **relay** navegador a Servicio (incluye el estado de solo lectura del seguimiento de satelites y la unica orden `DetenerSeguimiento`), `IUnidadDeTrabajoIdentidad` (una sola puerta de escritura de identidad), `/health*`, **Web con demo y datos propios** (`Servicios/Demo/`: `ServicioDatosWeb` y `ProveedorDatosDemoWeb`; paginas de paridad en `Servicios/Paridad/`; `/Operacion`, `/Dxcc`, `/Satelites`, `/Contest`, `/Activaciones`, `/Roster`), **cuenta** (`CuentaController`, `LimitadorEnviosCorreo`, `IEnviadorCorreo`), **API movil** (`/api/movil/*`, `Servicios/Movil/`), **pagina de invitado del SDR** (`SdrController`), **cabeceras de seguridad** (`CabecerasSeguridadMiddleware`) y **proxies reenviados** (`ProxiesReenviados`), **localizacion sin prefijo** (cookie, navegador, perfil; `Servicios/Idiomas/`, `IdiomaController`: cambio de idioma y `/i18n/*`). No toca hardware (ADR-007) | Dominio, Aplicacion, Infraestructura, Infraestructura.Postgres, Compartido, IA | todos los `Nativo.*` (retirado `Nativo.ModosDigitales` el 2026-11-24, ADR-006), Servicio |
| `Escritorio` (Avalonia) | Interfaz de escritorio; cliente del Servicio para el radio (`ClienteRigServicio`) y para el seguimiento de satelites (`ClienteSeguimientoServicio`, `TextosSeguimiento`); textos de las vistas en `TextosEscritorio` + `Recursos/textos-escritorio-{es,en}.json` (ADR-035); audio y decodificacion locales | como Servicio | Infraestructura.Postgres, Web |
| `Lanzador` (WinForms/WebView2) | Arranca y muestra el Servicio | nada de la solucion | — |
| `Mobile`, `Mobile.Android`, `Mobile.iOS` | Aplicacion movil; control del radio solo remoto via Web | Dominio, Aplicacion, Infraestructura, Infraestructura.Sqlite, Nativo.Dsp, Nativo.ModosDigitales, IA, Compartido | Nativo.Rig, Servicio |
| `Herramientas.Hamlib` | Herramienta de linea de comandos del publish: verifica y copia los binarios oficiales de Hamlib | Nativo.Rig | todo lo demas |
| `Benchmark` | Herramienta de consola del banco de pruebas de decodificadores (`medir`, `importar`, `comparar`, `verificar`, `subir-umbrales`): raiz de composicion; usa `jt9`, `wsprd` y `ft8code` del usuario solo como programas aparte | Dominio, Aplicacion, Infraestructura, Nativo.ModosDigitales | Servicio, Web, Escritorio, otros nativos |
| `Cli` | Herramienta de linea de comandos `radioaficionado-cli` (estado, contactos, ADIF, copias, configuracion, diagnostico, credenciales y herramientas del mantenedor del actualizador): cliente HTTP de la interfaz local documentada, nunca accede a la base de datos | Compartido (firma de manifiestos) | Dominio, Aplicacion, Infraestructura, Servicio, todos los nativos |

## Modulos

| Modulo | Responsabilidad | Spec viva | Notas |
|--------|-----------------|-----------|-------|
| Control de radio | Catalogo Hamlib, perfiles, motor `rigctld`, pruebas de CAT/PTT, arbitro de PTT, radio compartido, relay remoto y su seguridad, pantalla de configuracion | `docs/specs/control-rig.md` | Dueno: Servicio (ADR-009, ADR-010) |
| PTT | Metodos de PTT (orden, DTR, RTS, VOX, tarjeta CM108, pin GPIO), coordinador unico con liberacion garantizada, estado seguro al arrancar, modo bloqueo, historial, prueba y prueba en seco | `docs/specs/ptt.md` | ADR-015; guia `docs/guias/ptt-montaje-y-permisos.md`; dueno: Servicio (ADR-010) |
| Confirmaciones de QSO | LoTW (firmado con TQSL externo), eQSL, Club Log, QSL en papel: envio, descarga, cruce, estado por contacto y servicio, automatizacion opcional y estado opcional en la Web (solo estado) | `docs/specs/confirmaciones.md` | ADR-030; panel en Servicio y Escritorio; credenciales cifradas solo en casa (ADR-007) |
| Interfaz y temas | Tokens semanticos, 10 temas (con sala nocturna y proyector), temas propios de solo datos, programacion, componentes comunes, accesibilidad (ADR-029, ADR-031) | `docs/specs/interfaz-temas.md` | Catalogo unico en `Compartido` |
| Logbook y ADIF | Registro, listado, importacion y exportacion | `docs/specs/logbook-adif.md` | |
| DX Cluster y alertas | Spots y avisos | `docs/specs/dx-cluster.md`, `docs/specs/alertas.md` | |
| Compliance de bandas | Limites regulatorios por pais | `docs/specs/compliance-bandas.md` | ADR-003 |
| Contests, activaciones, DXCC y diplomas | Funciones de operacion | `docs/specs/contests.md`, `docs/specs/activaciones.md`, `docs/specs/dxcc-diplomas.md` | |
| Propagacion, IA, tarjetas QSL | Prediccion y generacion | `docs/specs/propagacion.md`, `docs/specs/ia.md`, `docs/specs/tarjetas-qsl.md` | |
| Waterfall y audio | Espectro y pipeline de audio (el SDR lo cubre `sdr.md`) | `docs/specs/waterfall-audio.md` | |
| Sincronizacion, Web (identidad y foro), configuracion y copias | Datos del usuario y la web publica | `docs/specs/sincronizacion.md`, `docs/specs/web-identidad.md`, `docs/specs/web-foro.md`, `docs/specs/configuracion-copias.md` | |
| Calidad de la plataforma | Esquema versionado, dependencias, secretos, salud, contratos, pruebas deterministas | `docs/specs/calidad-plataforma.md` | ADR-012 |
| App movil de control remoto | Sesion por dispositivo (token corto, renovacion rotada, revocacion inmediata), ticket del hub, suscripciones de espectro y decodificaciones, panel de radio, PTT seguro con latido, perfiles (solo activar), espectro, decodificaciones, bajo consumo, demostracion, alertas, i18n es/en | `docs/specs/movil-control-remoto.md` | ADR-016; dueno de la autenticacion movil de la Web y del cliente SignalR de Mobile; la migracion `dispositivos_movil` esta APLICADA en produccion (2026-11-26) |
| Seguimiento de satelites | Pasos con la ubicacion real, Doppler automatico (SGP4), apuntado del rotor con limites, elementos orbitales guardados, alertas, panel en Servicio y Escritorio y vista de solo lectura en la Web | `docs/specs/satelites.md` | ADR-014; dueno: Servicio (ADR-010) |
| Packet y APRS | TNC por KISS (TCP o serie) y AGW, APRS por radio y por Internet unificado, Mic-E y meteorologia, mensajes con confirmacion y reintentos, baliza con ambiguedad, digipeater e iGate opcionales, transmision controlada y auditada con reserva, monitor y registro rotativo, Direwolf opcional, reproduccion de capturas | `docs/specs/packet-aprs.md` | ADR-018; dueno de `IEnlaceTnc` e `IReservaTransmision`; panel en Servicio |
| SDR | Fuentes IQ (SoapySDR, rtl_tcp, programa externo, TCI, HPSDR, archivo, sintetica), espectro de la senal compleja, demodulacion AM, FM, banda lateral y CW, varios receptores virtuales, grabacion SigMF y WAV, historial circular, exploracion, memorias, perfiles y comparticion con invitados (solo recepcion) | `docs/specs/sdr.md` | ADR-019; dueno: Servicio (ADR-010); la Web solo enruta (ADR-007) |
| Calidad de decodificadores | Banco de pruebas reproducible (material real y sintetico, referencia historica y viva), motor externo opcional de WSJT-X, eleccion de motor por modo, historial de WSJT-X, WAV sueltos, umbrales y casos dorados, multiflujo, salud en vivo | `docs/specs/decodificadores.md` | ADR-017; herramienta `Benchmark` y pantalla "Calidad" del Servicio |
| Remoto (Web) | Relay navegador/movil a Servicio, claves API, WebRTC de audio | `docs/specs/control-rig.md` (parte de seguridad remota) | ADR-005 |
| Interoperabilidad del log | Roster con necesidades, mapa en vivo, UDP de WSJT-X (emisor y receptor), N1MM+, Wavelog, ADIF, carpeta vigilada, prefijos, grabar y reproducir UDP | `docs/specs/interoperabilidad.md` | Dueno de `ServidorUdpWsjtx` y sucesores; panel en Servicio (web) y Escritorio (ADR-011) |
| Correo de radio (Winlink) | Buzon local (carpetas, borradores con autoguardado, cola de salida, papelera, busqueda), formato B2F, plantillas y libreta, sesiones por Internet, packet y ARDOP a traves de una pasarela externa (Pat) o del servidor simulado, credenciales protegidas, cifrado en reposo, bitacora, sesiones programadas y copia de seguridad opcional | `docs/specs/winlink.md` | Dueno: Servicio (solo local). Contexto propio solo SQLite (`ContextoCorreoRadio`); no existe en la Web. ADR-022 |
| Emergencias (EmComm) | Formularios normalizados definidos por datos (9 de fabrica, adaptables y cargables, validados con linea y motivo), mensajes con numeracion por incidente, borrador automatico y cola con reenvio solo por canales automaticos (Winlink por `IEncoladorCorreo`, APRS por `GestorMensajesAprs`) y canales manuales (fichero, impresion, voz), registro de red con check-ins y ICS-309 derivado, modo emergencia (alto contraste, tareas secundarias suspendidas) y modo ejercicio, acceso desde la red local con PIN y lista cerrada de rutas, exportar e importar (JSON, CSV, HTML), cifrado en reposo, retencion y purga, copia de seguridad | `docs/specs/emergencias.md` | Dueno: Servicio. Contexto propio solo SQLite (`ContextoEmergencias`); no existe en la Web. ADR-023 |
| Herramientas extra | Motor unico de calculo en Dominio (dipolo, vertical, yagi, balun, perdidas de linea y ROE, acoplador, radiales, horizonte, trazador de ROE, comparador de cables, catalogo de cables editable), libreta de memorias de radio con CSV de CHIRP y formato propio, calculos guardados en JSON, ejecutor de herramientas externas con interruptor de circuito, SatDump y simulador NEC opcionales; calculadoras publicas en la Web | `docs/specs/herramientas-extra.md` | ADR-021; las memorias solo existen en SQLite |
| Internacionalizacion | Registro unico de idiomas, recursos `.resx` por aplicacion con respaldo al espanol, diccionario de scripts, selector y formatos por cultura, puertas automaticas de calidad | `docs/specs/i18n.md` | ADR-013; guia `docs/guias/anadir-idioma.md` |
| Estacion compartida | Invitaciones (tabla unica), roles y permisos, limites efectivos por licencia, turnos y cola, cuotas, reservas, corte, modo estricto con aprobacion local, registro encadenado por hash, audio de invitados (gestor unico de pares WebRTC) | `docs/specs/estacion-compartida.md` | ADR-025, ADR-026; la estacion de casa es la autoridad de seguridad |
| Servicios en linea | Consulta de indicativos (QRZ, HamQTH, prefijo) con cache y modo estricto, calendario de concursos con favoritos, recordatorios e iCalendar, spots de POTA y SOTA unificados con el cluster (deduplicados, necesidades, rumbo, CSV), premios adicionales declarativos (IOTA, WPX, Marathon, parques y cumbres, reglas no verificadas), referencias por contacto con ADIF, alertas ampliadas (silencio, limite por hora, resumen, webhook, push), paquete sin conexion, panel de estado y transparencia | `docs/specs/servicios-en-linea.md` | ADR-027, ADR-028; dueno: Servicio (`PuertaDeSalida` unica; todo desactivado por defecto); cache y referencias en JSON (migracion EF diferida); push real sin construir |

## Integraciones

| Sistema | Direccion | Mecanismo | Autenticacion | Notas |
|---------|-----------|-----------|---------------|-------|
| `rigctld` (Hamlib) | Servicio a proceso hijo | TCP en 127.0.0.1, puerto dinamico, protocolo de texto | Ninguna (el motor no autentica): `-T 127.0.0.1` obligatorio y probado | Proceso aparte (GPL-2.0, ADR-009); objeto de trabajo de Windows y archivo de PID; circuit breaker 5 fallos en 60 s |
| `rotctld` (Hamlib) | Servicio a proceso hijo | TCP en 127.0.0.1 (puerto 4533 por defecto), protocolo de texto | Ninguna: `-T 127.0.0.1` fijo (el perfil no puede cambiarlo); sin limites confirmados no se mueve | Opcional (si falta el ejecutable, solo Doppler); PID huerfano limpiado al arrancar; parada de emergencia confirmada |
| CelesTrak (elementos orbitales) | Servicio a Internet | HTTPS GET, 4 MB y 20 s maximo, validacion con suma de verificacion, copia local con fecha | Ninguna | Solo la fuente ya usada; reintentos con espera creciente; desactivable; sin red se usa la ultima copia |
| Servidor de hora (SNTP) | Servicio a Internet | UDP 123, paquete estandar de hora | Ninguna | Vacio por defecto (desactivado); no envia datos de la estacion |
| SatDump (opcional) | Servicio a proceso hijo | Ejecutable elegido por el usuario, `ArgumentList` sin shell, carpeta de salida propia, tiempo maximo (paso mas 120 s), salida acotada a 64 KB | Ninguna (proceso local) | GPL-3.0, NO se incluye ni se enlaza; licencia aceptada por el usuario; interruptor de circuito a los 3 fallos; linea de comandos sin verificar |
| Simulador NEC, por ejemplo `nec2c` (opcional) | Servicio a proceso hijo | Ejecutable elegido por el usuario, `-i entrada -o salida` en una carpeta temporal privada que se borra siempre, 60 s por defecto | Ninguna (proceso local) | Licencia propia de cada implementacion, NO se incluye; misma proteccion que SatDump; linea de comandos sin verificar |
| Radio | Servicio a hardware | Puerto serie (CAT) o red, via `rigctld` o CAT nativo de respaldo | — | Un solo dueno; deteccion de puerto ocupado |
| QRZ.com y HamQTH (indicativos) | Servicio a Internet | HTTPS GET con clave de sesion (`xmldata.qrz.com`, `www.hamqth.com`), 6 s maximo, sin registradores de peticiones | Usuario y contrasena del usuario en `IAlmacenCredenciales` (`ServicioExterno.Qrz` y `HamQth`); solo viajan a su propio servicio | Solo si el usuario activa el servicio; 1 peticion por segundo, tope diario, circuito de 5 fallos; formato no verificado (ADR-027) |
| Calendario WA7BNM, POTA y SOTA | Servicio a Internet | HTTPS GET de solo lectura (RSS y JSON), direcciones fijas, ultima copia en disco | Ninguna; `User-Agent` `RadioAficionado/1.0` sin datos personales | Solo si se activa cada fuente; atribucion visible; formato y terminos sin verificar |
| Webhook de alertas | Servicio a Internet o red local | HTTP POST JSON a la direccion del usuario (cifrada en el almacen) | La propia direccion (puede llevar un token) | Contenido minimo configurable; nunca por la Web |
| API local de servicios en linea (`/api/servicios-linea/*`) | Pantalla local a Servicio | REST | Loopback + cabecera `X-Panel-Confirmaciones` en todo lo que cambia estado | 400, 403, 404, 409 enriquecimiento en curso, 429 tope o ritmo, 502 credenciales rechazadas, 503 servicio caido |
| Estado de confirmaciones hacia la Web (`POST /api/confirmaciones/sincronizar`) | App de casa a Web | HTTPS (o localhost), lotes de hasta 200 estados en JSON, cabecera `X-Api-Key` con la clave del relay | Clave de API de la Web; solo se acepta un estado si el contacto es del dueno de la clave | 400 lote vacio o grande o sin indicativo, 401 sin clave, 500 si la tabla no existe (la app de casa lo reintenta); opcional, desactivado por defecto y cerrado en demo |
| API local de sincronizacion del estado (`/api/confirmaciones/web/*`) | Pantalla local a Servicio | REST | Loopback + cabecera `X-Panel-Confirmaciones` en lo que cambia estado | 400 direccion no HTTPS o intervalo menor de 5 minutos, 403 sin cabecera |
| Tarjeta de sonido con chip CM108 (HID) | Servicio a hardware | Informe HID de salida de 5 bytes con `HidSharp` (Windows, Linux por hidraw, macOS) | Permisos del sistema (regla udev en Linux, permiso de entrada en macOS) | Solo la abre el coordinador; la app no instala reglas |
| Pin GPIO de la placa | Servicio a hardware | libgpiod por `System.Device.Gpio` y, si falta, `/sys/class/gpio` | Grupo `gpio` en Linux | Solo Linux; la linea nace en reposo |
| `jt9`, `wsprd` y `ft8code` (WSJT-X) | Servicio y Benchmark a proceso hijo opcional | Un proceso por WAV con `ArgumentList` (sin shell), carpeta temporal propia que se borra siempre, tiempo maximo de 90 s y terminacion del arbol de procesos; hasta 2 simultaneos en el Servicio | Ninguna (programa local del usuario); ruta validada: nombre exacto, local y absoluta | Proceso aparte (GPL-3.0, ADR-017); nunca se enlaza, copia ni redistribuye (probado); opcional: sin el, el banco usa el historial y marca "no disponible" |
| API local de calidad (`/api/calidad/*`) | Pantalla "Calidad" local a Servicio | REST | Loopback + cabecera `X-Panel-Rig`; ficheros de hasta 64 MB (historial) y 12 MB (WAV); identificadores validados | 400 parametros, 403, 404, 409 medicion en curso, 422 fichero no valido, 503 motor no disponible |
| API local de PTT (`/api/control-rig/ptt/*`) | Pantalla de radio local a Servicio | REST | Loopback + cabecera `X-Panel-Rig` + Host y Origin; probar, bloquear, confirmar arranque y listar dispositivos exigen ademas el token de sesion local | Aprobar y transmitir no los puede invocar el relay |
| Proxy rigctl local ("compartir radio") | Aplicaciones locales a Servicio | TCP en 127.0.0.1:4533 (opt-in, desactivado por defecto) | Solo loopback; conjunto cerrado de ordenes | PTT por `ICoordinadorPtt`; sin `\dump_state` todavia |
| Hubs locales (`/hubs/rig`, waterfall, decodificaciones, estado) | Escritorio, Lanzador, paginas locales a Servicio | SignalR | Loopback + `ProteccionLocalMiddleware` (Host y Origin) | Aprobar perfiles exige ademas token de sesion local (permiso `control`) |
| API local `/api/control-rig` | Pantalla de radio local a Servicio | REST | Loopback + cabecera `X-Panel-Rig` (fuerza preflight CORS) + Host y Origin | |
| Tunel Servicio a Web (`/hubs/tunel-servicio`) | Servicio a Web | SignalR sobre WSS | Clave API (`X-Api-Key`, hash en PostgreSQL) | La Web comunica el propietario; el Servicio rechaza comandos de otro usuario |
| Navegador a Web (`/hubs/relay-rig`) | Navegador a Web | SignalR sobre WSS | Cookie de Identity (`HttpOnly`, `Secure`, SameSite por defecto) | El servidor web pone la identidad del cliente remoto; el navegador no puede suplantarla |
| App movil a Web (`/api/movil/*`) | Movil a Web | REST sobre HTTPS | Credencial de renovacion opaca (hash SHA-256 en BD) y token Bearer de 15 min protegido con Data Protection; nunca cookie | Login con politica de bloqueo de Identity y limite por direccion; renovacion rotada con ventana de 60 s; revocacion inmediata |
| Movil a Web (`/hubs/relay-rig`) | Movil a Web | SignalR sobre WSS, solo WebSockets y sin negociacion | Ticket de un solo uso (30 s) pedido con el Bearer | El token nunca va en la URL; la identidad del cliente de PTT (`movil:<dispositivo>`) la pone el servidor; cada comando comprueba que el dispositivo sigue vigente |
| Almacen seguro del telefono | Movil a SO | Android Keystore (AES-GCM, clave no exportable) / iOS Keychain (`WhenUnlockedThisDeviceOnly`) | Del sistema operativo | Sin almacen no se guarda la sesion; la contrasena nunca se guarda |
| Audio remoto | Navegador a Servicio | WebRTC (SIPSorcery, Opus), senalizacion por SignalR | Via relay autenticado | ADR-005 |
| PostgreSQL | Web a BD | Npgsql / EF Core | Cadena de conexion fuera del repositorio: `appsettings.Production.json`, variable `ConnectionStrings__RadioAficionado` o User Secrets (la Web no arranca sin ella) | `radioaficionado_db`; las migraciones se aplican a mano (ADR-012), la Web no llama a `Migrate()` |
| Comprobaciones de salud | Lanzador, monitores y orquestadores a Servicio y Web | HTTP `GET /health`, `/health/live`, `/health/ready` | Ninguna; cuerpo minimo (`Healthy`, `Degraded` o `Unhealthy`) sin cadenas de conexion ni rutas | Solo la base de datos da 503; DX Cluster, relay y motor de radio caidos dan `Degraded` (200) |
| Integracion continua | GitHub Actions | `ci.yml`: build, tests (incluye categoria `Postgres`), puerta de vulnerabilidades, SBOM; Dependabot semanal | — | `scripts/comprobar_vulnerabilidades.py` y excepciones con fecha en `docs/seguridad/` |
| SQLite | Servicio, Escritorio, Mobile a BD local | EF Core | — | Datos del usuario en su equipo |
| DX Cluster (Telnet), PSK Reporter, APRS-IS, LoTW (TQSL), eQSL, Club Log | Servicio hacia/desde servicios externos | TCP / HTTP | Credenciales cifradas con DataProtection | Degradacion elegante (Art. 19) |
| TNC fisico o Direwolf (KISS) | Servicio a hardware o proceso local | KISS por TCP (Direwolf: 8001) o por puerto serie (exclusivo; ocupado se explica); FEND y escapes, puerto KISS 0 a 15 | Ninguna (red local o puerto del equipo); trama maxima 1024 bytes y 50 por segundo, validadas | Un solo dueno (Servicio); reconexion con espera creciente y disyuntor; sin transmision activada solo escucha |
| TNC compatible con AGW | Servicio a proceso local | TCP (Direwolf: 8000), cabecera de 36 bytes, tramas crudas `K`, puertos `G` y sesiones `X`, `C`, `D`, `d` | Ninguna | Tiempo limite configurable: sin respuesta se explica |
| Direwolf (proceso opcional) | Servicio a proceso hijo | `ArgumentList` (sin shell) con configuracion generada; salida vigilada | Ruta elegida por el usuario y validada | No se incluye ni se descarga (GPL, ADR-017/018); muere con la app (objeto de trabajo) |
| API local `/api/packet/*` y hub `/hubs/packet` | Pantalla local a Servicio | REST y SignalR (solo servidor a cliente) | Loopback + cabecera `X-Panel-Rig` + Host y Origin | 400 configuracion invalida con campo y motivo, 403 transmision no permitida, 409 reserva, 429 limite, 502 credenciales rechazadas, 503 TNC sin conexion |
| APRS-IS del iGate | Servicio a Internet | TCP (14580), conexion propia aparte de la de Escritorio; solo si el iGate esta activo | Codigo de acceso en `IAlmacenCredenciales` (`AprsIs`), nunca en registros ni respuestas | Radio a Internet solo tramas pasables con `qAR`; Internet a radio solo mensajes para estaciones oidas en 30 min |
| UDP de WSJT-X, emisor | Servicio a GridTracker, JTAlert, loggers | UDP desde un puerto efimero a los destinos configurados (por defecto 127.0.0.1:2237); multicast opcional | Origen de las ordenes por IP (loopback autorizado; la red solo con permiso expreso) | Esquemas 2 y 3 de `NetworkMessage.hpp`; reintenta con espera creciente; no ocupa el 2237 |
| UDP de WSJT-X, receptor | WSJT-X, JTDX y MSHV a Servicio | UDP, **desactivado por defecto**, 127.0.0.1 salvo decision expresa | Lector estricto, 2048 bytes y 100 datagramas por segundo | Contactos al logbook sin duplicados; los de una grabacion reproducida no se guardan |
| N1MM Logger+ | Servicio a/desde N1MM+ | XML por UDP (puerto 12060), desactivado por defecto | XML sin DTD ni entidades externas, tamano y frecuencia limitados | Un contacto borrado o editado en N1MM+ se marca, nunca se elimina |
| Wavelog o Cloudlog | Servicio a la instancia del usuario | HTTPS `POST /index.php/api/qso` con clave en el cuerpo, desactivado por defecto | Clave en `IAlmacenCredenciales` (cifrada); sin registradores de peticiones | Estado por contacto (`EntregasQso`), reintentos y disyuntor |
| Pat (cliente de Winlink, MIT) | Servicio a proceso hijo opcional, elegido por el usuario | Un proceso por sesion con `ArgumentList` (sin shell), carpeta de sesion privada con la estructura de buzon de Pat (`mbox/INDICATIVO/{in,out,sent,archive}`), tiempo maximo y arbol terminado al cancelar o cerrar la app | Contrasena en un fichero de configuracion que solo existe durante la sesion (ACL del usuario o 0700/0600), nunca en la linea de comandos; huella SHA-256 del ejecutable confirmada | No incluido ni descargado; solo `pat` o `pat.exe`; packet y ARDOP exigen aviso legal, transmision activada en Packet y reserva de transmision; formato y opciones sin verificar con el programa real (`PENDIENTES.md`) |
| API local `/api/correo/*`, pagina `/{cultura}/Correo` y hub `/hubs/correo` | Pantalla local a Servicio | REST y SignalR (solo servidor a cliente) | Loopback sin cabeceras de reenvio + cabecera `X-Panel-Rig`; el acceso por PIN de la red local NO incluye estas rutas | El buzon y las credenciales no existen en la Web publica (probado) |
| API `/api/emergencias/*`, pagina `/{cultura}/Emergencias` y hub `/hubs/emergencias` | Pantalla local (y, con el acceso activado, un dispositivo de la red local con PIN) a Servicio | REST y SignalR (solo servidor a cliente) | `AccesoEmergenciasMiddleware` antes de la proteccion local: loopback pasa; desde la red, 403 con el acceso desactivado (por defecto); con el acceso activado solo la lista cerrada de rutas de emergencias con cookie de sesion de un dispositivo con PIN (PBKDF2 con sal, caducidad, revocacion, bloqueo tras 5 fallos); administracion solo local; cabecera `X-Panel-Rig` en las peticiones que modifican | HTTP en la red local salvo que se configure HTTPS (avisado); nunca control del radio, PTT, configuracion ni buzon de Winlink; los datos no existen en la Web publica (probado) |
| Roster y mapa en vivo | Navegador y Escritorio a Servicio | SignalR `/hubs/roster` (solo servidor a cliente) y API local | Loopback + `ProteccionLocalMiddleware`; las operaciones que cambian estado exigen `X-Panel-Interop: 1` | Fondo de mapa local (Natural Earth); teselas en linea solo como excepcion explicita |
| API movil de la estacion compartida (`/api/movil/estacion/*`) | Movil a Web | REST sobre HTTPS, solo Bearer del movil | Token Bearer de 15 min; 404 uniforme para no miembros y propietario; aviso legal y reglas obligatorios al unirse; 10 intentos por 10 min | La Web no guarda el turno: `CacheEstadoEstacion` (alimentada por `HubTunelServicio.ReportarEstadoEstacion`) y `EmisorOrdenesEstacionMovil`; la estacion de casa decide (ADR-025) |
| `api/movil/emergencias/mensajes` y `api/movil/servicios/indicativo/{x}` | Movil a Web | REST | Bearer del movil | Emergencias: 501 `emergencias_no_disponibles` (la Web no guarda emergencias, ADR-007/023). Indicativo: solo datos deducidos del prefijo (`aproximado`), sin direccion ni correo, 120 consultas por minuto |
| Cabeceras de seguridad HTTP | Servicio y Web a navegador | `CabecerasSeguridadMiddleware` en cada respuesta | — | CSP con nonce por peticion (scripts sin `unsafe-inline`, estilos con `unsafe-inline` como deuda), `frame-ancestors 'none'`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, `Cross-Origin-Opener-Policy`; `img-src` ampliado a las teselas de mapa (ADR-037) |
| Proxy inverso (nginx) a Web | nginx a Web | HTTP en loopback, `X-Forwarded-For` | `ProxiesReenviados`: solo `X-Forwarded-For`, un salto, proxies conocidos = loopback + `Proxy:Confiables` | Sin esto todos los usuarios compartirian 127.0.0.1; el limitador de peticiones va tras la autenticacion y limita por usuario (`u:`) o IP (`ip:`) |
| API de QSO de la Web (`/api/qsos`) | Servicio, navegador y terceros a Web | REST | Lectura anonima sin `Notas`; crear, sincronizar y eliminar exigen la politica `PropietarioDelSitio` (`Sitio:Propietarios`, vacia por defecto: nadie escribe); tope de 500 QSO por lote (ADR-041) | La sincronizacion del Servicio usa `Bearer`, no `X-Api-Key` (contrato roto conocido en `DEUDA.md`) |
| Correo de cuenta (SMTP) | Web a servidor SMTP | `IEnviadorCorreo`: `EnviadorCorreoSmtp` (`Email:Smtp`) o `EnviadorCorreoRegistro` (solo log) | Usuario y contrasena SMTP por entorno (`Email__Smtp__Contrasena`) | Verificacion de correo y restablecimiento con tokens de Identity de un solo uso; envio en segundo plano con tope (`IEjecutorSegundoPlano`); `LimitadorEnviosCorreo` por IP y por usuario o correo

## Stack real

| Aspecto | Eleccion | Version |
|---------|----------|---------|
| Lenguaje y runtime | C# / .NET | 10 LTS |
| ORM | EF Core (+ Dapper en consultas complejas) | 10.0.0 / Dapper 2.1.35 |
| Base de datos | SQLite (local; motor nativo `SQLitePCLRaw.lib.e_sqlite3` 2.1.14) y PostgreSQL (Web, 17 en Docker) | Npgsql EF 10.0.0, EFCore.NamingConventions 10.0.1 |
| Escritorio | Avalonia + CommunityToolkit.Mvvm | 11.2.7 / 8.4.0 |
| Frontend web | Razor Views + vanilla JS (IIFE), Bootstrap, Chart.js y Leaflet locales | Bootstrap 5.3.3 |
| Tiempo real | SignalR | 10.0.x |
| Audio y senales | NAudio, SIPSorcery (WebRTC), FFT propia (real y compleja para IQ) y FFTW3 opcional | NAudio 2.2.1, SIPSorcery 10.0.17 |
| PTT por hardware | `HidSharp` (HID), `System.Device.Gpio` (libgpiod, solo Linux), `Microsoft.Win32.SystemEvents` (suspension en Windows) | HidSharp 2.6.4, System.Device.Gpio 4.2.0, SystemEvents 10.0.0 |
| Control de radio | Hamlib (`rigctld`, proceso aparte) + CAT nativo de respaldo | 4.6.x (4.6.1 validada; version definitiva en `empaquetado/hamlib/hamlib-manifiesto.json`) |
| TNC y APRS por radio | KISS y AGW propios sobre sockets y `System.IO.Ports` (mismo paquete que `Nativo.Rig`); sin paquetes nuevos | System.IO.Ports 10.0.0 |
| Casos de uso | MediatR + FluentValidation | MediatR 12.4.1 |
| Interoperabilidad | UDP, XML, HTTP y JSON nativos de .NET (sin paquetes nuevos); Leaflet local con fondo GeoJSON de Natural Earth 1:110m; ADIF 3.1.6 | ADIF 3.1.6 (2025-09-15) |
| Logging | Serilog con correlation ID (Art. 17) | Serilog.AspNetCore 9.0.0 |
| Tests | xUnit + FluentAssertions + Moq (+ WebApplicationFactory con BD InMemory) | xunit 2.9.3, FluentAssertions 8.0.1, Moq 4.20.72 |
| Despliegue | Web: systemd en Ubuntu ARM64 (Kestrel); Servicio y Escritorio: publish autocontenido; contenedor Docker (`sdk:10.0` y `aspnet:10.0` con digest) + PostgreSQL | — |
| Empaquetado de Hamlib | `Herramientas.Hamlib` en el publish de Windows (`-p:HamlibDir`) | — |

## Restricciones e invariantes

- Las capas internas no dependen de las externas (Compartido, Dominio, Aplicacion, Infraestructura); `Nativo.*` solo depende de Compartido y Dominio (y `Nativo.Sdr` de `Nativo.Dsp`).
- **La Web nunca accede a hardware** y no referencia `Nativo.Rig` ni `Nativo.Audio` (ADR-007). Solo reenvia comandos al Servicio.
- **El Servicio es el unico dueno del hardware del radio** (ADR-010): ningun otro proyecto abre el puerto serie del radio ni lanza `rigctld` (el Escritorio y los servicios internos pasan por `IControlRig`).
- **Todo PTT pasa por `ICoordinadorPtt`:** un titular, limite de 10 a 180 s por perfil (nunca mayor, no se amplia repitiendo la orden), bloqueo persistente, registro de cada transmision con su causa, liberacion al perder al titular (latido de 500 ms, corte a 2 s para clientes remotos), al cerrar, al suspender el sistema, al desconectarse el dispositivo y al fallar. La prueba de PTT tambien pasa por el. La Web conserva `ControladorTimeoutPtt` como segunda barrera. **El titular no se borra hasta confirmar la liberacion** (si la orden de soltar falla queda `LiberacionPendiente`: reintento en cada tick del vigilante, aviso `TipoAvisoPtt.LiberacionPendiente` y ningun PTT nuevo hasta confirmar), `Vincular` suelta el PTT del control anterior y `ICoordinadorPtt.PttConcedido` (`ConcesionPtt`, implementacion por defecto vacia) se dispara solo cuando el PTT se concede de verdad: de ahi arranca la cuota de un tercero en `GuardiaTerceros` (ADR-038).
- **Hardware de PTT solo en `Nativo.Rig`** (HID y GPIO): `Dominio`, `Aplicacion`, `Infraestructura` y `Web` no referencian `HidSharp` ni `System.Device.Gpio` (probado por `InvariantesHardwarePttTests`). Tarjeta y pin los activa la aplicacion, no Hamlib (`rigctld` con `-P None`); nunca se sustituyen por la orden generica.
- **Estado seguro:** al arrancar se libera la salida de cada perfil con tarjeta o pin antes de que el servidor escuche (probado con el host real); si falla, 423 hasta que el usuario lo confirme. El PTT por tarjeta o pin solo se configura en el PC de casa.
- **`rigctld` solo escucha en 127.0.0.1** (`-T 127.0.0.1` siempre; probado con el motor real). Argumentos con `ArgumentList`, nunca por shell; ejecutable de una lista fija.
- **Los perfiles de radio que llegan de fuera** (web, movil, archivo) se validan con listas blancas y quedan **siempre pendientes**; **solo se aprueban en el PC de casa**, por una ruta local con loopback y token de sesion que el relay no puede invocar.
- **El Servicio solo atiende peticiones cuyo `Host` es localhost, 127.0.0.1 o [::1] y cuyo `Origin` (si existe) es el propio Servicio** (`ProteccionLocalMiddleware`): protege frente a reasignacion de DNS y secuestro de WebSocket entre sitios.
- Los binarios de Hamlib **no se versionan**: entran en el publish desde una carpeta local tras verificar version y SHA-256 contra el manifiesto.
- Assets locales en los frontends (sin CDN, Art. 4); interfaces para todo servicio (Art. 18); nombres de BD por proveedor (ADR-008).
- **Las referencias entre proyectos de `src/` las vigila una prueba** (`ArquitecturaDeDependenciasTests`): una referencia nueva no permitida por la tabla de arriba la hace fallar.
- **El esquema de produccion solo cambia con scripts revisados y aplicados a mano** (ADR-012): la Web no llama a `Migrate()` y el codigo que escribe `timestamptz` va junto con su script. Las fechas son `timestamptz` solo en PostgreSQL y texto ISO en SQLite.
- **Ningun secreto en ficheros versionados** (probado en cada `dotnet test`); la clave de la app de casa hacia la Web vive cifrada (`ServicioExterno.RelayWeb`).
- **Las escrituras de identidad (foro y claves de API) se confirman por `IUnidadDeTrabajoIdentidad`** (probado); las de usuarios las hace `UserManager`.
- **Las comprobaciones de salud nunca devuelven detalles internos**; solo la base de datos puede dejar el servicio en `Unhealthy`.
- **Toda entrada de red de interoperabilidad es no confiable** (ADR-011): el UDP de WSJT-X y los mensajes de N1MM+ se validan campo a campo, con limite de tamano y de frecuencia, y nunca se ejecuta nada a partir de su contenido; el receptor y la recepcion de N1MM+ estan desactivados por defecto y escuchan solo en el propio equipo salvo decision expresa del usuario.
- **El emisor UDP nunca ocupa el puerto de otras aplicaciones** (puerto efimero) y las ordenes que transmiten (Reply, FreeText con envio) exigen origen autorizado.
- **Los datos del usuario no se borran por mensajes externos:** un borrado o edicion en N1MM+ se marca con una nota; los contactos de una grabacion reproducida no se guardan.
- **Las claves de Wavelog solo viven en `IAlmacenCredenciales`** y nunca llegan a la Web publica, a los registros ni a las respuestas de la API.
- **Ningun texto de usuario fijo en vistas ni scripts migrados** (probado: `EscanerLiteralesTests`, `ParidadIdiomasTests`): todo sale de recursos o de `RA.i18n.t`; una clave sin traduccion cae al espanol y nunca se muestra; los textos de usuario llegan a los scripts solo por el diccionario serializado con el framework (nunca concatenados en la pagina).
- **Autenticacion del movil (ADR-016):** la contrasena solo viaja en la peticion de login; en BD solo hay hashes de credenciales; el token vive 15 min pero cada peticion y comando comprueban la vigencia del dispositivo; revocar, caducar o cambiar la contrasena cierra las conexiones abiertas en menos de 10 s; el hub se conecta con un ticket de un solo uso (el token no va en la URL). El estado de tickets, revocados y limitador esta en memoria (una sola instancia de la Web).
- **El anillo de claves de Data Protection de la Web debe persistir** (`DataProtection:RutaClaves`, fuera del repositorio): los tokens del movil y el identificador push dependen de el; `VerificadorAnilloClaves` avisa en el arranque si no lo es. No se toca `appsettings.Production.json` desde el codigo.
- **El movil solo opera de forma remota** (`RadioAficionado.Mobile` no referencia `Nativo.Rig`, `Nativo.Audio` ni `Escritorio`, probado); no puede aprobar perfiles (no existe el comando); el PTT exige armar, mantener pulsado y latido de 500 ms, y se libera al pasar a segundo plano o al perder la conexion sin reanudarse.
- **El motor de WSJT-X es siempre un proceso aparte** (ADR-017): `EjecutorProcesos` sin shell, tiempo maximo, carpeta temporal propia borrada siempre y sin procesos huerfanos al cerrar; ningun binario de WSJT-X en el repositorio ni en el empaquetado (probado por `LicenciasYBenchmarkTests`); la ruta se valida (local, absoluta, nombre exacto).
- **Un decodificador sin biblioteca, sin motor o que solo detecta simbolos nunca cuenta como cero:** el informe lo marca `no_disponible`, `solo_simbolos` o `sin_referencia` con su motivo.
- **El informe de calidad es determinista en lo funcional** (`HuellaFuncional`); fecha, equipo y costes de CPU, memoria y retardo van aparte. Las grabaciones del usuario se leen sin modificarse y no salen del equipo.
- **Nada transmite por el TNC sin pasar por `IControladorTransmision`** (ADR-018): transmision desactivada por defecto y no activable desde la configuracion, aviso legal confirmado de la region, indicativo, plan de bandas, limite por minuto, PTT por `ICoordinadorPtt` (`interno:packet`) soltado siempre y registro auditado de cada trama. Baliza, digipeater e iGate arrancan desactivados, la baliza nunca emite antes del intervalo minimo (10 min por defecto) y una reserva de transmision los pausa. Probado con TNC simulado.
- **Las tramas de radio son entrada no confiable:** tamano y frecuencia limitados, validadas campo a campo, el texto se muestra solo con `textContent` y nunca se ejecuta nada a partir de el. El codigo de acceso de APRS-IS vive cifrado en `IAlmacenCredenciales` y no aparece en registros ni respuestas (probado).
- **La Web publica no se conecta a ningun TNC** (ADR-007) y `Nativo.Packet` solo depende de Compartido y Dominio (probado por `ArquitecturaDeDependenciasTests`).
- Anotacion honesta (Art. 5): el codigo antiguo de control directo del Escritorio (`PanelRigViewModel` heredado, `ConfiguracionConexionRig`) sigue en el repositorio sin camino de entrada desde DI; `Escritorio` aun referencia `Nativo.Rig` por ese motivo y por `ClienteRigServicio` (propuesta de borrado en `PENDIENTES.md`).

## Decisiones relacionadas

- [ADR-001 — Arquitectura Clean compartida](docs/adr/ADR-001-arquitectura-clean-compartida.md)
- [ADR-004 — DbContext de Identity separado](docs/adr/ADR-004-identity-dbcontext-separado.md)
- [ADR-005 — Control remoto del radio](docs/adr/ADR-005-remote-rig-control.md)
- [ADR-006 — Proyectos nativos aislados](docs/adr/ADR-006-proyectos-nativo-aislados.md)
- [ADR-007 — Web publica y Servicio local separados](docs/adr/ADR-007-separacion-web-publica-y-servicio-local.md)
- [ADR-008 — Nomenclatura de BD en el contexto compartido](docs/adr/ADR-008-nomenclatura-bd-contexto-compartido.md)
- [ADR-009 — Hamlib como motor, licencia y valores por defecto](docs/adr/ADR-009-hamlib-como-motor-licencia-y-valores-por-defecto.md)
- [ADR-010 — El Servicio es el unico dueno del hardware](docs/adr/ADR-010-servicio-unico-dueno-del-hardware.md)
- [ADR-011 — Interoperabilidad: roles UDP, seguridad de entrada y estado de entrega](docs/adr/ADR-011-interoperabilidad-udp-seguridad-y-estado-de-entrega.md)
- [ADR-012 — Esquema de produccion versionado con linea base y aplicacion manual](docs/adr/ADR-012-esquema-de-produccion-versionado-con-linea-base-y-aplicacion-manual.md)
- [ADR-013 — Localizacion con recursos, respaldo al espanol y diccionario de scripts](docs/adr/ADR-013-localizacion-con-recursos-respaldo-y-diccionario-de-scripts.md)
- [ADR-014 — Seguimiento de satelites: SGP4, rotor seguro y relay de solo lectura](docs/adr/ADR-014-seguimiento-de-satelites-sgp4-rotor-seguro-y-relay-solo-lectura.md)
- [ADR-015 — Coordinador unico de PTT con liberacion garantizada y hardware propio de la aplicacion](docs/adr/ADR-015-coordinador-unico-de-ptt-con-liberacion-garantizada.md)
- [ADR-016 — Autenticacion de la app movil por credencial de dispositivo](docs/adr/ADR-016-autenticacion-del-movil-por-credencial-de-dispositivo.md)
- [ADR-017 — Motor externo de WSJT-X como proceso aparte y banco de pruebas reproducible de decodificadores](docs/adr/ADR-017-motor-externo-de-wsjtx-como-proceso-aparte-y-banco-de-pruebas-reproducible.md)
- [ADR-018 — Packet y APRS por radio: enlace unico con el TNC, transmision opt-in con reserva y auditoria](docs/adr/ADR-018-packet-y-aprs-enlace-unico-transmision-opt-in-reserva-y-auditoria.md)
- [ADR-021 — Herramientas extra: motor de calculo unico en C# y herramientas externas como proceso opcional](docs/adr/ADR-021-herramientas-extra-motor-de-calculo-unico-en-csharp-y-herramientas-externas-como-proceso.md)
- [ADR-025 — Estacion compartida: la estacion de casa es la autoridad de seguridad y la web solo identifica y reenvia](docs/adr/ADR-025-estacion-compartida-la-estacion-de-casa-es-la-autoridad-de-seguridad-y-la-web-solo-identifica-y-reenvia.md)
- [ADR-026 — Estacion compartida: roles, limites efectivos, modo estricto y registro a prueba de manipulaciones](docs/adr/ADR-026-estacion-compartida-roles-limites-efectivos-modo-estricto-y-registro-a-prueba-de-manipulaciones.md)
- [ADR-027 — Servicios en linea: puerta unica de salida, ritmo y tope, cache desechable y credenciales solo en casa](docs/adr/ADR-027-servicios-en-linea-clientes-con-puerta-unica-de-salida-ritmo-y-tope-cache-desechable-y-credenciales-solo-en-casa.md)
- [ADR-028 — Premios adicionales: reglas como datos, estado no verificada y trabajado frente a confirmado](docs/adr/ADR-028-premios-adicionales-reglas-como-datos-estado-no-verificada-y-trabajado-frente-a-confirmado.md)
- [ADR-036 — Rediseno de marca ETER en la Web](docs/adr/ADR-036-rediseno-de-marca-eter-en-la-web-tokens-de-marca-por-tema-fuentes-locales-ofl-y-escalas-de-primer.md)
- [ADR-037 — CSP con nonce y cabeceras de seguridad en Servicio y Web](docs/adr/ADR-037-csp-con-nonce-y-cabeceras-de-seguridad-en-servicio-y-web.md)
- [ADR-038 — Liberacion garantizada del PTT: titular hasta confirmar, aviso de liberacion pendiente y concesion explicita](docs/adr/ADR-038-liberacion-garantizada-del-ptt-titular-hasta-confirmar-y-concesion-explicita.md)
- [ADR-039 — Web: anonimo ve demostracion, con sesion ve datos propios, nunca se mezclan](docs/adr/ADR-039-web-anonimo-ve-demostracion-con-sesion-ve-datos-propios.md)
- [ADR-040 — Catalogo DXCC renumerado con la enumeracion de ADIF 3.1.4](docs/adr/ADR-040-catalogo-dxcc-renumerado-con-la-enumeracion-de-adif-3-1-4.md)
- [ADR-041 — Politica PropietarioDelSitio para escribir en la API de QSO](docs/adr/ADR-041-politica-propietariodelsitio-para-escribir-en-la-api-de-qso.md)
- [ADR-042 — Almacenes de secretos con permisos desde el primer byte (`ArchivoSecreto`)](docs/adr/ADR-042-almacenes-de-secretos-con-permisos-desde-el-primer-byte.md)

### SDR avanzado (PRP `prp-sdr-avanzado`, ADR-019)

- **Flujo:** `IFuenteIq` (cualquier fuente, decorada por `FuenteIqConCorreccion`) -> `MotorReceptores` (cola de 16 bloques, un hilo, un canal por receptor virtual con su cadena DSP) -> audio por destino (navegador del propietario, decodificador a 12 000 Hz, grabacion, invitados) y espectro de la senal compleja con frecuencias absolutas.
- **Dependencias nuevas permitidas:** `Nativo.Sdr` depende de `Nativo.Dsp` (ya permitido) y solo implementa interfaces de Dominio; las fuentes de red, archivo y grabadores van en Infraestructura (sin `Nativo.*`); la politica y la comparticion, en Aplicacion; `Nativo.Audio` aporta la salida local (`ISalidaAudioSdr`).
- **Comparticion:** el invitado entra por `HubRelaySdr` (Web, `[Authorize]`, solo enruta) -> `HubTunelServicio` -> `ClienteRelaySignalR` (conexion saliente desde casa) -> `ServicioComparticionSdr`. El Servicio no abre puertos accesibles desde Internet; el espectro del invitado se filtra a sus bandas y su audio va por el relay (G.711, 64 kbit/s) hasta que exista el par WebRTC por invitado.
- **Invariantes:** el SDR es de solo recepcion (no usa `ICoordinadorPtt`); sin cambios de base de datos (memorias, perfiles e invitaciones en JSON); la Web no demodula, no valida tokens y no toca hardware; los registros no contienen tokens ni direcciones de red.

### Herramientas extra (PRP `prp-herramientas-extra`, ADR-021)

- **Flujo de calculo:** pantalla (Servicio o Web) -> API (`/api/herramientas/calc/*` o `/api/calculadoras/calc/*`) -> `DespachadorCalculos` (Dominio) -> calculadoras puras. Los scripts no tienen formulas; el catalogo de cables de serie se fusiona en el Servicio con `cables-usuario.json`.
- **Flujo de memorias:** pantalla -> `HerramientasExtraApiController` -> `ServicioMemorias` (Aplicacion) -> `IRepositorioMemorias` (EF Core sobre `ContextoRadioAficionado`, tabla `MemoriasRadio` de SQLite) y los lectores y escritores de formato (Infraestructura). `ServicioAplicarMemoria` usa `IControlRig` y `IServicioCompliance` y no toca el PTT.
- **Herramientas externas:** `EjecutorHerramientaExterna` (Infraestructura) envuelve `IEjecutorProcesos` (el de calidad de decodificadores); `ServicioSatDump` y `AdaptadorSimuladorNec` lo usan con la ruta y la licencia que guarda `herramientas-extra.json`.
- **Dependencias nuevas permitidas:** ninguna entre proyectos ni paquetes NuGet nuevos. La Web referencia `Dominio` (ya lo hacia) para usar el motor.
- **Invariantes:** Dominio sin dependencias de infraestructura; procesos externos sin shell y con lista de argumentos; ninguna herramienta externa distribuida; `MemoriaRadio` fuera del modelo de Postgres; la Web publica sin acceso a memorias ni a herramientas locales (ADR-007); toda transmision pasa por `ICoordinadorPtt` (estas herramientas no transmiten).

### Correo de radio (PRP `prp-winlink`, ADR-022)

- **Flujo:** pantalla Razor -> `CorreoApiController` (solo local) -> `ServicioBuzon` / `ServicioSesionCorreo` (Aplicacion) -> `IRepositorioCorreo` (`RepositorioCorreo` sobre `ContextoCorreoRadio`, solo SQLite, cifrado con `ProtectorDatosLocales`) y `IPasarelaCorreo` (`PasarelaPat` como proceso externo, o `PasarelaSimulada` en el modo de demostracion).
- **Dependencias:** Dominio sin dependencias de infraestructura; `Infraestructura/Correo` depende de Dominio y Aplicacion; el contexto del buzon se registra solo en el Servicio (`AgregarCorreoSqlite`), nunca en la Web. `IControlTransporteRadio` (Aplicacion) lo implementa el Servicio con `IEnlaceTnc` y `IControladorTransmision` (reserva `winlink`).
- **Punto de extension de la copia de seguridad:** `IFuenteBackup` (parametro opcional de `ServicioBackup`); `FuenteBackupCorreo` es la primera fuente.
- **Invariantes:** ningun cuerpo de mensaje ni contrasena en registros; ninguna transmision sin sesion iniciada por el usuario y aviso legal aceptado; las sesiones programadas solo son por Internet; lo transmitido por radio no se cifra; una sola sesion a la vez; el fichero con credenciales se borra siempre y se limpia al arrancar; si el buzon no arranca, el modulo queda no disponible sin afectar al resto.

### Emergencias (PRP `prp-emergencias`, ADR-023)

- **Flujo:** pantalla Razor -> `EmergenciasApiController` -> `ServicioFormularios` / `ServicioMensajesEmergencia` / `ColaMensajes` / `ServicioRedEmergencia` (Aplicacion) -> `IRepositorioEmergencias` (`RepositorioEmergencias` sobre `ContextoEmergencias`, solo SQLite, cifrado con el `IProtectorDatosLocales` compartido con Winlink) y `ICanalDeEnvio` (manuales: `CanalPaqueteFichero`, `CanalImpresion`, `CanalLecturaVoz`; automaticos: `CanalWinlink` sobre `IEncoladorCorreo`, `CanalAprs` sobre `IPuenteAprsEmergencias` -> `GestorMensajesAprs` -> `IControladorTransmision` -> `ICoordinadorPtt`). `ServicioReenvioEmergencias` hace una pasada de la cola cada 5 s.
- **Dependencias:** Dominio sin dependencias de infraestructura; `ValidadorDefinicionesFormulario` vive en Aplicacion y lo usa Infraestructura; el contexto se registra solo en el Servicio (`AgregarEmergenciasSqlite`), nunca en la Web. Punto de extension de copia: `FuenteBackupEmergencias` (`IFuenteBackup`). Suspension de tareas secundarias: `ControlTareasSecundarias` (para y arranca `ClienteDxClusterTelnet`, `ClienteRelaySignalR` y `ServicioAutomatizacionConfirmaciones`).
- **Invariantes:** las definiciones de formulario son datos sin codigo; ningun contenido ni PIN en registros (los motivos de fallo nunca llevan contenido); un mensaje solo pasa a "entregado" con la confirmacion del canal o del operador; los canales manuales nunca se usan solos; los canales de radio y el acceso desde la red arrancan desactivados; todo mensaje de ejercicio exige confirmacion expresa para salir por un canal real; la cola, el autoguardado y los canales no se suspenden en modo emergencia; lo transmitido por radio no se cifra; el acceso por PIN solo abre la lista cerrada de rutas de emergencias; importar nunca dispara un envio; si el modulo no arranca queda no disponible sin afectar al resto.

### Modo demo y sesiones (PRP `prp-modo-demo-grabacion`, ADR-024)

- **Capas:** Dominio (`Demo/`: modelos, contratos e inventario de salidas), Aplicacion (motor de escenarios, estaciones virtuales, validador, migrador, anonimizador y reloj de sesion), Infraestructura (radio, audio y libro simulados, grabador, repositorio, reproductor, exportador y reprocesador), Nativo.ModosDigitales (generador de audio sintetico) y Servicio (orquestador, conmutadores, API, pantalla y kiosco). `ExportadorSesion` vive en Infraestructura (y no en Aplicacion, como preveia el PRP) porque usa el generador de ADIF de Infraestructura.
- **Flujo:** `EstadoModoDemo` (estado unico) -> `PipelineAudioConmutable` e `RepositorioQsoConmutable` (decoran `IAudioPipeline` e `IRepositorioQso`) y los servicios con salida propia (relay, DX Cluster, receptor UDP, automatizaciones, Packet) que consultan `IServicioModoDemo`; `ServicioConexionRig.ActivarControlSimuladoAsync` monta `ControlRigSimulado` en la misma cadena del coordinador de PTT.
- **Invariantes:** con la demo o la reproduccion activas no hay camino al hardware real, al libro real ni a servicios externos (probado con dobles y con la aplicacion completa); la radio real no se reconecta sola al salir; sin cambios de base de datos ni de Web publica salvo el campo aditivo `EstadoRigRemotoDto.Simulado`; los archivos de sesion son datos no confiables (validacion sin extraer al disco, limites y flujo con tope); el audio no se anonimiza (se excluye por defecto); una prueba falla si aparece un cliente, servidor, emisor, receptor o enlace sin inventariar.

### Estacion compartida (PRP `prp-estacion-compartida-roles`, ADR-025 y ADR-026)

- **Flujo de una orden de un tercero:** navegador o movil -> `HubRelayRig.EnviarComandoEstacion` (la web comprueba la membresia activa y el permiso del rol, FIJA `ActorId` con la sesion) -> tunel -> `ServicioComandosRemotosRig` -> `GuardiaTerceros` (politica firmada, turno, limites efectivos, cuotas, ritmo) -> `ICoordinadorPtt`. Estado, espectro, decodificaciones y avisos vuelven por grupos de SignalR por estacion y permiso (`estacion:{propietario}:{grupo}`), no por `Clients.User`.
- **Politica:** la web (contexto de identidad, 6 tablas nuevas) construye `PoliticaEstacionDto` y la entrega por el tunel; el Servicio la guarda firmada (`PoliticaEstacionLocal`) junto con la lista local de bloqueo, las aprobaciones locales y el corte local. Los eventos vuelven por `ColaEventosEstacion` al registro encadenado.
- **Dependencias permitidas:** Dominio sin dependencias nuevas; Aplicacion contiene los casos de uso sobre `IRepositorioEstacionCompartida` (EF en la Web, memoria para pruebas); Infraestructura aporta `GeneradorQr`, `LibroEstacion` y el proveedor de invitaciones del SDR; el Servicio contiene arbitro, contadores, guardia, vigilante y `GestorParesWebRtc`.
- **Invariantes:** la web no aprueba privilegios ni accede al hardware; un actor fuera de la politica firmada se rechaza aunque la web lo envie; ningun navegador puede enviar `SincronizarPolitica`, `ExpulsarMiembro`, `CorteGeneral` ni `PresenciaPropietario`; el PTT de un tercero solo lo pide el titular del turno con `clienteId` fijado por la estacion; el codigo de invitacion no se guarda ni se registra; los turnos, el corte y los 180 s no dependen de la web.

### Servicios en linea (PRP `prp-servicios-en-linea`, ADR-027 y ADR-028)

- **Flujo de una consulta:** pantalla Razor o API -> `ServiciosLineaApiController` -> `ServicioConsultaIndicativos` (Aplicacion: cache `ICacheIndicativos`, `PuertaDeSalida`, `InterruptorDeCircuito`, `LimitadorDeRitmo`, `IEstadoFuentes`) -> `IFuenteIndicativos` (`ClienteQrz`, `ClienteHamQth`, Infraestructura) y, como ultimo recurso, `CatalogoDxcc`. Calendario, POTA y SOTA pasan por `EjecutorFuente` con las mismas guardas; `ServicioSpotsUnificados` recibe los spots del cluster desde `ClienteDxClusterTelnet` (parametro opcional) y de POTA y SOTA desde el segundo plano (`ServicioSegundoPlanoServiciosLinea`), que tambien evalua las reglas de `ServicioNotificaciones`.
- **Alertas:** `ServicioNotificaciones` entrega por `INotificador` (pantalla, sonido y escritorio en un buffer, movil por `IEmisorAlertaMovil` hacia la Web, webhook directo). La entrega push de la Web (`ServicioEntregaPush`, `IOrigenDispositivosPush`, `IProveedorPush`) esta construida y probada con un proveedor simulado; el proveedor real y el mensaje del tunel NO estan construidos.
- **Datos:** `servicios-en-linea.json` (sin secretos), `cache-indicativos.json`, copias de calendario, spots y paquete, `referencias-premio.json`, `reglas-alertas.json`, `filtros-guardados.json` y `premios.json` o `iota.json` opcionales, todo en `%LOCALAPPDATA%/RadioAficionado/servicios-linea`; sin cambios de base de datos.
- **Dependencias permitidas:** Dominio sin dependencias nuevas; Aplicacion sin red; clientes HTTP solo en Infraestructura con `HttpClient` por nombre y `RemoveAllLoggers()`; la Web no usa credenciales de usuario ni consulta estos servicios.
- **Invariantes:** ninguna fuente sale sin estar activada, fuera del modo sin conexion y fuera de la demo (probado con servidores falsos); las credenciales solo viajan a su propio servicio y nunca aparecen en registros, respuestas ni ficheros (probado con el contenedor real y los registradores de .NET activos); el autocompletado solo rellena vacios; las reglas de premio son datos marcados "no verificada"; lo manual no se sobrescribe; las reglas antiguas de `ServicioAlertas` no cambian; el valor nuevo de un enum va al final.
### Temas, apariencia y componentes (PRP `prp-sistema-temas-ux`, ADR-031)

- **Catalogo unico:** `CatalogoTemas` (10 temas: 8 base, `sala-nocturna` y `proyector`) genera en ejecucion la hoja CSS y los recursos de Avalonia; `DefinicionTema` lleva `EscalaTexto` y `Propio`. `RegistroTemasPropios` (en memoria) aporta los temas importados, que se sirven al final de `/temas/temas.css`.
- **Temas propios:** `ArchivoTemaPropio` (fichero de solo datos con suma SHA-256, colores `#rrggbb`, filtro por nombre, 64 KB, contraste AA) -> `ServicioApariencia` (Servicio: `temas-propios/*.json` y `apariencia.json`, revalidados al leer) -> `AparienciaApiController` (`/api/apariencia/...`). Solo la app de casa los importa.
- **Programacion:** `ProgramacionTema` + `CalculadorSolar` + `ConversorLocalizador` deciden el tema; el layout lo escribe en la raiz y `RaProgramacion` pregunta cada minuto.
- **Componentes:** `ra-componentes.css` (dentro de `temas.css`) y `ra-componentes.js` (dentro de `ra-temas.js`): `RaEstados`, `RaVistaPrevia`, `RaSimulador`, `RaProgramacion`; `SimuladorDaltonismo` genera el SVG de filtros. En Avalonia: `EstadoPantalla`/`DescriptorEstadoPantalla` (Compartido), `ControlEstado` y `ZoomInterfaz` (Escritorio).
- **Con accesibilidad (ADR-029):** texto, densidad, movimiento, atajos, "?" y paleta de comandos tienen un solo origen (accesibilidad); Apariencia enlaza. Recorrido inicial: `_Recorrido.cshtml` + `recorrido.js`, estado en `OnboardingCompletado` por la API de preferencias.
- **Invariantes:** un tema nunca lleva CSS, URLs ni codigo; `propio-` nunca pisa a un tema base; el informe de contraste (`InformeContraste`) debe estar limpio en la bateria.


### Pruebas con hardware real (PRP `prp-pruebas-hardware-real`, ADR-020)

- **Proyectos nuevos fuera de `src/`:** `tools/RadioAficionado.PruebasHardware` (consola `ra-pruebas`, net10.0) y `tests/RadioAficionado.Hardware.Tests`. Dependen de `Compartido`, `Dominio`, `Nativo.Rig` y `Nativo.Sdr`; **ningun proyecto del producto depende de ellos** (lo vigila una prueba). Sin paquetes de terceros nuevos.
- **Transmision:** unica puerta `GuardiaTransmision` sobre `ICoordinadorPtt`; la herramienta usa su `CoordinadorPttDePrueba` (no referencia el Servicio) con `ISalidaPtt` sobre `ClienteRigctld` o los controladores CM108 y GPIO del producto. Cuatro cerrojos (orden, variable de entorno, aviso, frase escrita); 2 s maximo, 12 s en cuatro excepciones.
- **Simulacion:** `EntornoSimulado` (radio, SDR, TNC KISS en memoria y controlador de PTT) e `IReloj` virtual; los informes simulados nunca cuentan como confirmados.
- **Datos:** sin base de datos; resultados JSON en `pruebas-hardware/resultados/`; `PENDIENTES.md` solo se amplia al final.
- **Invariantes:** ninguna prueba de hardware transmite por defecto ni corre en CI; todo texto de salida pasa por `FiltroSecretos`; las credenciales no se aceptan como argumento.

## Web publica: demostracion, cuenta, API movil y seguridad HTTP (2026-11-26 y 2026-11-27, ADR-037, ADR-039, ADR-041, ADR-042)

```mermaid
flowchart LR
    Nav[Navegador] --> Ng[nginx
X-Forwarded-For]
    Mov[App movil
Bearer 15 min] --> Ng
    Ng --> FH[ProxiesReenviados
solo X-For, 1 salto]
    FH --> CS[CabecerasSeguridadMiddleware
CSP con nonce]
    CS --> Au[Autenticacion
cookie o Bearer]
    Au --> Lim[Limitador de peticiones
u: usuario o ip:]
    Lim --> Ctl[Controladores Razor y API]
    Ctl --> SDW[ServicioDatosWeb]
    SDW -- "sin sesion" --> Demo[ProveedorDatosDemoWeb
en memoria, sin BD]
    SDW -- "con sesion" --> Rep[IRepositorioQso
solo contactos propios]
    Ctl --> Mov2[Servicios/Movil
CacheEstadoEstacion, EmisorOrdenesEstacionMovil]
    Mov2 -- "orden por tunel" --> Casa[Estacion de casa
autoridad de seguridad]
    Ctl --> Cor[ServicioCorreosCuenta
LimitadorEnviosCorreo
IEnviadorCorreo]
    Ctl -- "Sitio:Propietarios" --> Qso[API de QSO
PropietarioDelSitio]
```

- **Datos de la Web (ADR-039):** `ServicioDatosWeb` decide el origen: sin sesion, `ProveedorDatosDemoWeb` (determinista, en memoria, reutiliza `MotorEscenarioDemo` de Aplicacion; el anonimo no provoca ninguna consulta a la base de datos); con sesion e indicativo, solo los contactos propios (`IRepositorioQso` filtrado por `IndicativoPropio`); con sesion sin indicativo, estado vacio. Nunca se mezclan. Las paginas `/Operacion`, `/Logbook`, `/Estadisticas`, `/Dxcc`, `/Satelites`, `/Contest`, `/Activaciones` y `/Roster` siguen esta regla y muestran el banner de demostracion (`_BannerDemo`). La Web no controla la radio ni transmite desde estas paginas.
- **Cuenta:** `CuentaController` (cambiar contrasena, verificar correo, restablecer) con tokens de Identity de un solo uso y caducidad `Email:CaducidadEnlaceHoras`; `IEnviadorCorreo` con `EnviadorCorreoSmtp` y respaldo `EnviadorCorreoRegistro` (selector `SelectorEnviadorCorreo`); `LimitadorEnviosCorreo` (por IP y por usuario o correo; falla cerrado al llegar a 50 000 claves); el restablecimiento se envia en segundo plano (`IEjecutorSegundoPlano`, tope de 32) y el login de un correo inexistente calcula un hash ficticio (sin enumeracion por tiempo); registro con maximo 5 altas por IP y hora y claim `ra:indicativo_verificado=no`.
- **API movil (`/api/movil/*`):** autenticacion por credencial de dispositivo (ADR-016), estacion compartida (`EstacionMovilController`), emergencias (501) e indicativos (prefijo). El estado de turno viene de `CacheEstadoEstacion`, no de la base de datos.
- **Seguridad HTTP (ADR-037):** `PoliticaCabecerasSeguridad` (Compartido) construye la CSP y las cabeceras fijas; `CabecerasSeguridadMiddleware` (Servicio y Web) guarda el nonce en `HttpContext.Items` y las vistas lo ponen en cada `<script>` en linea. Ninguna vista usa manejadores `on*=`. `HubRelayRig` valida `Origin` (`ComprobadorOrigenHub`).
- **Proxy:** `ProxiesReenviados` solo confia en `X-Forwarded-For` de loopback y de `Proxy:Confiables`; el limitador de peticiones va tras la autenticacion.
- **Pagina de invitado del SDR:** `/Sdr/Invitado?propietario=...&token=...` (`SdrController`, `sdrInvitado.js`): se une por `HubRelaySdr`, solo escucha, sin script en linea, token solo en `sessionStorage` y retirado de la URL, `Cache-Control: no-store` y `Referrer-Policy: no-referrer`. El panadapter (`sdrPanadapter.js`) es el mismo del Servicio (copia identica, vigilada por test).
- **Invariantes:** el anonimo nunca toca la base de datos ni ve contactos reales; la API de QSO solo la escribe un propietario del sitio configurado (por defecto, nadie); un secreto nunca se escribe con permisos de grupo u otros (`ArchivoSecreto`); `appsettings.Production.json` nunca se sobreescribe desde el codigo ni desde el publish; la Web no guarda emergencias ni credenciales de servicios en linea.
- **Almacenes de secretos locales (ADR-042):** `ArchivoSecreto` (Compartido) crea los ficheros con 0600 (Linux, macOS) o con ACL solo del usuario (Windows) desde el primer byte y escribe de forma atomica; lo usan las claves de invitaciones SDR y de estacion compartida, `sesion-local.token`, la clave del protector local y el almacen de credenciales.

## Notas

- Si un PRP cambia capas, modulos, integraciones o stack, su Parte B incluye un **Delta de arquitectura** (AÑADIDO / MODIFICADO / ELIMINADO) contra este archivo.
- `/project:analizar` comprueba que el PRP no viola las dependencias permitidas ni las invariantes de aqui.
- Pendiente de otros PRP (no reflejado como vigente): esquema de token de la Web y cliente SignalR de Mobile (`movil-control-remoto`), middleware de credencial local con permisos (`plataforma-accesibilidad`, que sustituira a `ServicioTokenSesionLocal`).

## Plataforma: acceso local, paquetes, copias, extensiones, actualizador, telemetria y webhooks (PRP `prp-plataforma-accesibilidad`, ADR-032 a ADR-034, 2026-11-26)

```mermaid
flowchart LR
    Nav[Navegador propio\nSec-Fetch-Site same-origin] --> MW
    Ext[Programa externo\nBearer ra_...] --> MW
    Esc[Escritorio / CLI\nsesion-local.token] --> MW
    MW[ProteccionLocal + CredencialLocalMiddleware\nsolo /api/*] --> API[Controllers /api/plataforma/*]
    API --> Paq[ServicioPaquetes\nzip + sumas + reversion]
    API --> Cop[ServicioBackup + IRestauradorBackup\nverificar, restaurar, retencion]
    API --> Cred[AlmacenCredencialesLocales\nhash con sal, permisos]
    API --> Diag[ServicioDiagnostico\nSaneadorDiagnostico]
    API --> Ext2[GestorExtensiones\nsolo datos y procesos externos]
    API --> Upd[ServicioActualizaciones\nECDSA P-256, versiones/, actual.json]
    API --> Tel[ServicioTelemetria\ndesactivada por defecto]
    QSO[IPublicadorQsoGuardado] --> WH[EmisorWebhooks\nHMAC, solo red local]
    Plan[ServicioPlanificadorBackups] --> Cop
```

| Pieza | Responsabilidad | Invariante |
|---|---|---|
| `CredencialLocalMiddleware` (`/api/*`) | Credencial con permiso (`PoliticaPermisosApi`) o navegador propio; 401 y 403 sin revelar el motivo | Lo no clasificado exige `config`; las escrituras del navegador exigen `Sec-Fetch-Site: same-origin`; modos `exigir`, `avisar` y `apagado` |
| `ServicioPaquetes` | Exportar, previsualizar e importar paquetes (`.rapaquete`) | Sin secretos salvo frase de paso; rutas relativas sin salir de la carpeta; sumas verificadas; reversion completa; 200 MB |
| `ServicioBackup` (parcial) + `PlanificadorBackups` | Copias con `manifiesto-copia.json`, verificar, restaurar (siempre tras una copia previa) y retencion | La copia mas reciente nunca se borra; si la nueva falla no hay retencion; bloqueo `copias.lock` |
| `GestorExtensiones` | Extensiones de datos y de proceso externo | Nunca se carga codigo de una extension; permisos fuera de la carpeta de la extension |
| `ServicioActualizaciones` | Manifiesto firmado, descarga con SHA-256, carpeta paralela, puntero `actual.json`, reversion | Sin clave publica se rechaza todo; sin consentimiento no se instala; versiones iguales o anteriores no se ofrecen |
| `ServicioTelemetria`, `EmisorWebhooks` | Informes anonimos y eventos firmados | Desactivados por defecto; 0 bytes si estan apagados o sin destino; webhooks solo a direcciones locales y sin redirecciones; ninguno envia en demo |
| `GeneradorOpenApi` | OpenAPI 3.0.3 desde MVC y comentarios XML | Un punto de acceso sin `<summary>` rompe un test |
| `Cli` (`radioaficionado-cli`) | Cliente HTTP de la interfaz local | No referencia Dominio, Aplicacion ni Infraestructura; solo Compartido |

Datos nuevos: ficheros en la carpeta del usuario (sin tablas ni migraciones): `plataforma.json`, `credenciales-locales.json`, `sesion-local.token`, `auditoria-config.jsonl`, `extensiones/`, `extensiones-estado.json`, `telemetria/`, `webhooks.json`, `ubicacion-datos.json`.

Integraciones externas nuevas: ninguna activa por defecto. Servidor de actualizaciones (HTTPS o carpeta local), destino de telemetria y destinos de webhooks los elige el usuario; en demo no se envia nada (`InventarioSalidasMundoReal`).
