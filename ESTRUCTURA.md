# Estructura — RadioAficionado

> **Estado real a 2026-11-27:** 24 proyectos en `src/` (ver lista abajo), 1 herramienta en `tools/` (`RadioAficionado.PruebasHardware`) y 11 proyectos de test en `tests/`. Tests de la ultima ejecucion completa: Dominio 967, Compartido 620, Cli 42, IA 188, Aplicacion 1135, Mobile 426, Escritorio 404, Web 865, Servicio 2005, Hardware 257 (7 omitidos sin dispositivo), Infraestructura 2773 (4 omitidos): unos 9 680 pasan, 11 omitidos, 0 fallos propios (el test intermitente conocido de `IA.Tests` no cuenta como regresion). Las cifras por proyecto de la seccion "Tests" mas abajo son historicas.
> **Produccion:** Web en https://ham.felcos.es (servidor `rivendel`, Ubuntu ARM64, systemd `radioaficionado.service`, puerto 5700). Postgres con las migraciones aplicadas el 2026-11-26 (`SCHEMA.md`); despliegue de la Web del 2026-11-27 (ver `PENDIENTES.md` para lo que falta comprobar tras desplegar).

### Proyectos de `src/` (24)
`Compartido`, `Dominio`, `Aplicacion`, `Infraestructura`, `Infraestructura.Sqlite`, `Infraestructura.Postgres`, `IA`, `Nativo.Audio`, `Nativo.Dsp`, `Nativo.ModosDigitales`, `Nativo.Packet`, `Nativo.Rig`, `Nativo.Rotador`, `Nativo.Sdr`, `Servicio`, `Web`, `Escritorio`, `Lanzador`, `Mobile`, `Mobile.Android`, `Mobile.iOS`, `Herramientas.Hamlib`, `Benchmark`, `Cli` (todos con el prefijo `RadioAficionado.`).

### Tests (`tests/`, 11) y herramientas (`tools/`)
`Dominio.Tests`, `Compartido.Tests`, `Cli.Tests`, `IA.Tests`, `Aplicacion.Tests`, `Mobile.Tests`, `Escritorio.Tests`, `Web.Tests`, `Servicio.Tests`, `Hardware.Tests`, `Infraestructura.Tests`; `tools/RadioAficionado.PruebasHardware` (`ra-pruebas`).

## Solucion: 21 proyectos fuente + 9 proyectos de test (cifra historica, vease el estado real arriba)

### Capas de la arquitectura

#### Compartido (RadioAficionado.Compartido)
- Sin dependencias externas
- Excepciones: ExcepcionDeValidacion, ExcepcionDeNegocio
- Constantes: ConstantesRadio
- Temas/Avalonia (Fase 4): ExportadorTemaAvalonia (recursos de color por tema, sin Avalonia), InterpoladorPaleta (rampa del waterfall), ServicioTemas + IServicioTemas + ResolutorTemaInicial (tema inicial, cambio en caliente, persistencia), OpcionTema (selector); TemasAvalonia/ (fuentes enlazadas por Escritorio y Movil, excluidas de este proyecto)
- Temas (PRP de temas, catálogo único de colores): CatalogoTemas (8 temas base), DefinicionTema, PaletaDatos, NombresToken, ParContraste, GeneradorDePares, CalculadorContraste (WCAG 2.x), ValidadorColor (hexadecimal estricto, 64 KB), ExportadorTemaCss (hoja `:root[data-tema=...]` en ejecución), RecursosTemas, PreferenciasApariencia (validación y fusión de `preferencias_ui`, 4 KB), EsquemaColor
- Temas (PRP de temas, Fases 5 a 8): DefinicionTema (+EscalaTexto, Propio), CatalogoTemas (10 temas: + sala-nocturna y proyector; FiltrosPermitidos, EsTemaConcreto), RegistroTemasPropios, ArchivoTemaPropio (exportar e importar, solo datos), ProgramacionTema, CalculadorSolar, ConversorLocalizador, SimuladorDaltonismo, InformeContraste, EscalaInterfaz, EstadoPantalla + DescriptorEstadoPantalla; Recursos: ra-componentes.css y ra-componentes.js (embebidos; se sirven dentro de temas.css y ra-temas.js); NOTICES.md embebido (RecursosTemas.Avisos)
- Temas/Recursos (embebidos, un único origen para las dos webs): ra-temas.js (IIFE: cambio en caliente, persistencia, paleta de datos, repintado de Chart.js), ra-arranque.js (script de cabecera sin parpadeo), ra-puente-bootstrap.css (Bootstrap 5.3.3 a los tokens, foco, estados con icono, prefers-*, forced-colors)
- Comandos: CatalogoComandos (comandos y atajos por defecto), ComandoInterfaz, AmbitoComando

#### Dominio (RadioAficionado.Dominio) → Compartido
- ObjetosDeValor: Indicativo, Frecuencia, Localizador, Coordenadas, BandaRadio (24 bandas), ModoOperacion (48 modos + 43 submodos), RegionItu, ClaseLicencia, FiltroQso, ReferenciaPota, ReferenciaSota, EstadoActivacion, TipoActivacion
- Entidades: Qso, UsuarioRadio (hereda IdentityUser), CategoriaForo (enum), HiloForo, RespuestaForo
- Activaciones: Activacion (entidad para POTA/SOTA)
- Alertas: AlertaDxCluster (TipoAlerta, ReglaAlerta, ResultadoAlerta)
- Awards: TipoDiploma (enum), EstadisticasAwards (WAC/WAZ/WAS/VUCC), CatalogoEstadosUsa, ResumenDiploma
- Aprs: PaqueteAprs, PosicionAprs, MensajeAprs, ObjetoAprs, TipoPaqueteAprs (enum), ConfiguracionAprs
- Compliance: PlanDeBanda, SegmentoBanda, ResultadoCompliance, TipoSegmento, TipoViolacion, PlanDeBandaItu (planes IARU 3 regiones)
- Configuracion: ConfiguracionCompleta, ConfiguracionEstacion, ConfiguracionAudio, ConfiguracionGeneral
- Contests: MotorContest, ReglaContest, ConfiguracionContest, ResultadoContest, TipoContest, TipoIntercambio, MetodoMultiplicador, Intercambio
- Dxcc: EntidadDxcc, CatalogoDxcc (~170 entidades + prefijos alternativos), ConfirmacionQso, TipoConfirmacion, EstadisticasDxcc, ResumenDxcc
- Propagacion: IndicesSolares (record), PrediccionBanda, NivelPropagacion
- Qsl: PlantillaQsl, DatosQsl, FormatoExportacion (enum: PNG, PDF, SVG)
- Satelites: SateliteAmateur, TransponderSatelite, PasoSatelite, PosicionSatelite
- Interfaces (23 interfaces):
  - Repositorios: IRepositorioQso (con paginacion y filtros), IRepositorioActivaciones, IUnidadDeTrabajo
  - Hardware: IControlRig, IControlRotador, IAudioPipeline
  - Modos digitales: IDecodificadorDigital, IRegistroDecodificadores
  - Servicios: IServicioCompliance, IServicioActivaciones, IServicioConfiguracion, IServicioConfirmaciones, IServicioPanelConfirmaciones, IServicioPropagacion, IServicioSincronizacion, IServicioAprs, IServicioSatelites, IServicioAlertas, IServicioBackup
  - Clientes externos: IDxCluster, IPskReporter, IClienteLoTW, IClienteEQsl, IClienteClubLog
  - Generadores: IGeneradorQsl
  - Records de sincronizacion: ConfiguracionSincronizacion, ResultadoSincronizacion, EstadoSincronizacion

#### Aplicacion (RadioAficionado.Aplicacion) → Dominio, Compartido
- Qsos/RegistrarQso: RegistrarQsoComando, RegistrarQsoHandler, RegistrarQsoValidador
- ConfiguracionServicios (MediatR + FluentValidation)

#### Infraestructura (RadioAficionado.Infraestructura) → Dominio, Aplicacion, Compartido
- Persistencia: ContextoRadioAficionado, QsoConfiguracion, ActivacionConfiguracion, RegistroConfirmacionConfiguracion, RepositorioConfirmaciones, RepositorioQso (con paginacion y filtros), RepositorioActivaciones (EF Core, Include QSOs), UnidadDeTrabajo
- Adif: RegistroAdif, ParserAdif, GeneradorAdif, ConvertidorAdifQso
- Aprs: ClienteAprsIs (cliente TCP a APRS-IS), ParserAprs (parser de paquetes APRS)
- Compliance: ServicioCompliance (verificacion IARU 3 regiones)
- Configuracion: ServicioConfiguracionJson (persistencia JSON)
- Confirmaciones: ClienteLoTW (firma con TQSL y sube .tq8), ClienteEQsl, ClienteClubLog, ServicioConfirmaciones (orquestador multifuente: subida, descarga y cruce), ServicioEnvioConfirmaciones (vista previa, validación y envío incremental con reintentos y disyuntor), ServicioQslPapel, FirmadorTqsl/DetectorTqsl/EjecutorProcesos, ParserConfirmacionesAdif, ValidadorContactosEnvio, ControlEnviosConfirmaciones, ServicioPanelConfirmaciones (fachada compartida del panel: ajustes, credenciales cifradas, probar, resumen, filtros, informe), ExportadorPendientesConfirmaciones (CSV), EjecutorAutomatizacionConfirmaciones + BucleAutomatizacionConfirmaciones + EstadoAutomatizacionConfirmaciones (automatización Fase 6, desactivada por defecto, con bloqueo de fichero entre procesos)
- Panel de confirmaciones (PRP confirmaciones-qso, Fases 5 y 6, 2026-11-24):
  - Servicio: `Controllers/ConfirmacionesApiController.cs` (`/api/confirmaciones/*`, `RequiereCabeceraPanel`), `Servicios/ServicioAutomatizacionConfirmaciones.cs` (BackgroundService), `Views/Operacion/Confirmaciones.cshtml`, `Views/Paneles/_Confirmaciones.cshtml`, `_ConfTextos.cshtml`, `wwwroot/js/confirmaciones.js`, `confirmacionesComun.js`, `Resources/ClavesConfirmaciones.cs`; el logbook gana filtros y columna de estado (`_Logbook.cshtml`, `logbook.js`)
  - Escritorio: `ViewModels/PanelConfirmacionesViewModel.cs`, `ViewModels/TextosConfirmaciones.cs` (es/en), `Vistas/PanelConfirmaciones.axaml`; columnas y filtros de confirmación en `PanelLogbook`
  - Dominio: `Configuracion/ConfiguracionConfirmacionesGuardada.cs`, `Interfaces/IServicioPanelConfirmaciones.cs`, `ObjetosDeValor/EtiquetaBanda.cs`
  - Tests: `Infraestructura.Tests/Confirmaciones/{ServicioPanelConfirmaciones,AutomatizacionConfirmaciones,ExportadorPendientesConfirmaciones,EstadoAutomatizacionConfirmaciones,ConfiguracionConfirmacionesPersistida}Tests.cs`, `Servicio.Tests/Controllers/{ConfirmacionesApiController,LogbookApiControllerConfirmaciones,ConfirmacionesRecursos}Tests.cs`, `Servicio.Tests/Integracion/ConfirmacionesIntegracionTests.cs`, `Escritorio.Tests/ViewModels/{PanelConfirmacionesViewModel,TextosConfirmaciones,PanelLogbookViewModelConfirmaciones}Tests.cs`, `Dominio.Tests/Confirmaciones/FiltroYAjustesConfirmacionesTests.cs`
- Seguridad: AlmacenCredencialesProtegido (credenciales cifradas con DataProtection en la carpeta de datos del usuario)
- Contests: GeneradorCabrillo (formato de logs para contests)
- DxCluster: ClienteDxCluster (cliente TCP/Telnet)
- Activaciones: ServicioActivaciones (gestion POTA/SOTA)
- Propagacion: ServicioPropagacion (modelo basado en SFI, predicciones HF)
- PskReporter: ClientePskReporter (envio de spots)
- Qsl: GeneradorQslSkia (generador de tarjetas QSL con SkiaSharp)
- Satelites: CatalogoSatelites (~30 satelites amateur), CalculadorOrbital (prediccion de pasos con TLE), Tle (parser Two-Line Elements), ServicioSatelites
- Sincronizacion: ServicioSincronizacion (cliente HTTP bidireccional escritorio ↔ API web)
- ConfiguracionServicios (DI)

#### Infraestructura.Sqlite → Infraestructura
- ConfiguracionSqlite (con MigrationsAssembly configurado)
- FabricaContextoEnDiseño (IDesignTimeDbContextFactory para EF Core CLI)
- Migraciones/Inicial: tablas Activaciones, Qsos (FK, indices)

#### Infraestructura.Postgres → Infraestructura
- ConfiguracionPostgres

#### Nativo.Dsp → Compartido, Dominio
- Interfaces/ITransformadaFourier: contrato para FFT (intercambiable managed ↔ FFTW3)
- TransformadaCooleyTukey: FFT radix-2 DIT managed con twiddle factors y ventana Hann pre-computados
- Fftw3Nativo: P/Invoke a libfftw3-3 (plan R2C, ejecutar, memoria SIMD-aligned)
- TransformadaFftw3: implementacion ITransformadaFourier con FFTW3 nativa, thread-safe
- FabricaTransformadaFourier: factory estatica FFTW3 → fallback Cooley-Tukey, cache de disponibilidad
- ProcesadorEspectro: convierte PCM 16-bit → LineaEspectro (usa FabricaTransformadaFourier)
- ServicioWaterfall: IServicioWaterfall, suscripcion a IAudioPipeline, buffer con solapamiento 50%
- VentanasDsp: funciones de ventana estaticas (Hann, Hamming, Blackman-Harris)
- LineaEspectro: modelo de datos de espectro (magnitudes dB, resolucion Hz, rango)

#### Nativo.ModosDigitales → Compartido, Dominio
- Cw/DecodificadorCw: decodificacion de Morse a texto usando filtro Goertzel
- Cw/FiltroGoertzel: deteccion de tono a frecuencia especifica (alternativa liviana a FFT)
- Cw/TablaMorse: tabla completa de simbolos Morse internacionales
- Cw/ConfiguracionCw: velocidad WPM, frecuencia de tono, umbral de deteccion
- Ft4/DecodificadorFt4: decodificador FT4 reutilizando Ft8Nativo (ventana 7.5s)
- Ft4/ConfiguracionFt4: configuracion especifica FT4
- Rtty/DecodificadorRtty: decodificador RTTY con filtro Goertzel dual mark/space
- Rtty/TablaBaudot: tabla Baudot ITA2 completa
- Rtty/ConfiguracionRtty: frecuencias mark/space, baudios, shift
- Psk31/DecodificadorPsk31: decodificador PSK31 BPSK con deteccion de fase
- Psk31/TablaVaricode: tabla Varicode completa
- Psk31/ConfiguracionPsk31: configuracion PSK31
- Js8/DecodificadorJs8: decodificador JS8 reutilizando Ft8Nativo (Normal/Turbo/Lento/Ultra)
- Js8/ConfiguracionJs8: configuracion con enum de velocidades
- RegistroDecodificadores: IRegistroDecodificadores con 6 decodificadores (CW, FT8, FT4, RTTY, PSK31, JS8)
- ConfiguracionServiciosModosDigitales: DI de todos los decodificadores

#### Nativo.Audio → Compartido, Dominio
- PipelineAudioNAudio: captura/transmision con NAudio WaveInEvent/WaveOutEvent
- Pipeline pub/sub para multiples consumidores simultaneos
- Enumeracion de dispositivos de entrada/salida

#### Nativo.Rig → Compartido, Dominio
- ClienteRigctld: cliente TCP a rigctld (Hamlib), polling 500ms; publica los intercambios (`IDiagnosticoCat`)
- ClienteCatSerial + Cat/ (protocolos Yaesu, Icom, Kenwood): CAT directo, respaldo de los 41 modelos; `Cat/DetectorProtocoloCat` (autodeteccion) y control de flujo
- MapeadorModos: conversion bidireccional rigctld ↔ ModoOperacion/SubModoOperacion
- ConfiguracionRig: host, puerto, intervalo, potencia maxima
- Hamlib/ (PRP control-rig-hamlib, Fases 1 a 3): ParserCatalogoHamlib, ParserCapacidadesHamlib, EquivalenciasModeloRadio (41 modelos ↔ Hamlib 4.6.1), LocalizadorHamlib, ProveedorSalidaHamlib, ServicioCatalogoRadios, ConstructorArgumentosRigctld (siempre `-T 127.0.0.1`), DisyuntorMotor, ProcesoMotor (+ objeto de trabajo de Windows), GestorProcesoRigctld
- Decoradores/: ControlRigDecorador (base), ControlRigConTransverter, ControlRigConMetodoPtt, ControlRigConSplit (ninguno, radio, simulado)
- Puertos/: EnumeradorPuertosSistema (nombre del dispositivo: registro de Windows, sysfs), ComprobadorPuertoSerie
- Conexion/: IFabricaClientesRig, FabricaClientesRig, ConfiguracionDesdePerfil
- Migracion/: MigradorConfiguracionRig, LectorConfiguracionRigHeredada

#### Nativo.Rotador → Compartido, Dominio
- ClienteRotctld: cliente TCP a rotctld, polling 1s, AZ/EL
- ConfiguracionRotador: host, puerto, intervalo, umbral de cambio

#### IA (RadioAficionado.IA) → Compartido, Dominio
- AnalizadorPropagacionMlNet: regresion FastTree, ~880 datos sinteticos, prediccion por banda HF, MUF estimado, hora optima
- ClasificadorSenalesMlNet: clasificacion SdcaMaximumEntropy, 800 datos sinteticos, binning de espectro, modos alternativos
- ConfiguracionServiciosIa: AgregarCapaDeIa() extension para DI
- Dominio/IA: PrediccionPropagacionIa (record), ResultadoClasificacion (record)
- Dominio/Interfaces: IAnalizadorPropagacion, IClasificadorSenales

#### Escritorio (RadioAficionado.Escritorio) → todos los proyectos
- Avalonia UI, MVVM con CommunityToolkit.Mvvm, DI
- Temas (Fase 4 de `prp-sistema-temas-ux`): colores solo desde recursos `{DynamicResource Tema...}`; enlaza `Compartido/TemasAvalonia/*.cs` (AplicadorTemaAvalonia, DetectorPreferenciasSistemaAvalonia, AlmacenPreferenciaTemaConfiguracion, TemaToken, RegistroTemas) compilado contra Avalonia 11.2.7; `App.axaml.cs` aplica el tema antes de crear la ventana y carga la preferencia guardada despues; `ControlWaterfall` con paleta del tema; pestana Apariencia en `VentanaConfiguracion`
- ViewModels (17):
  - ViewModelBase
  - DispositivoAudioVm (ViewModel para selector de dispositivos de audio en UI)
  - VentanaPrincipalViewModel (navegacion entre paneles)
  - PanelRigViewModel (polling real al rig, CAT serial/rigctld, audio USB, waterfall auto)
  - PanelMensajesViewModel (mensajes digitales decodificados)
  - PanelRegistroQsoViewModel (registro de QSOs via MediatR)
  - PanelLogbookViewModel (DataGrid paginado, filtros, import/export ADIF)
  - PanelWaterfallViewModel (waterfall en vivo, IniciarWaterfall/DetenerWaterfall)
  - PanelDxClusterViewModel (spots en tiempo real, filtros)
  - PanelActivacionesViewModel (POTA/SOTA: crear, iniciar, completar, cancelar, cronometro)
  - PanelContestViewModel (gestion de contests, QSOs en contexto, puntaje en tiempo real)
  - PanelDxccViewModel (estadisticas DXCC, filtros por continente/estado, barras de progreso)
  - PanelPropagacionViewModel (indices solares SFI/K/A, predicciones por banda HF)
  - PanelSatelitesViewModel (prediccion de pasos, tracking en tiempo real)
  - ConfiguracionViewModel (preferencias de estacion, audio, generales)
  - EstadoSincronizacionViewModel (indicador de estado, sincronizacion manual, QSOs pendientes)
- Controles:
  - ControlWaterfall (SkiaSharp, ICustomDrawOperation, SKBitmap con scroll vertical, paleta 256 colores)
- Vistas (8 .axaml):
  - VentanaPrincipal.axaml (layout completo: rig bar, waterfall, mensajes, QSO form, pestanas)
  - VentanaConfiguracion.axaml (ventana de preferencias con pestanas)
  - PanelLogbook.axaml (DataGrid paginado con filtros)
  - PanelDxCluster.axaml (DataGrid de spots en tiempo real)
  - PanelActivaciones.axaml (3 secciones: nueva, en curso, historial)
  - PanelContest.axaml (configuracion, log de QSOs, marcador)
  - PanelDxcc.axaml (estadisticas, DataGrid entidades, panel lateral resumenes)
  - PanelPropagacion.axaml (indicadores SFI/K/A, tabla de bandas HF)

#### Mobile compartido (RadioAficionado.Mobile) → Dominio, Aplicacion, Infraestructura, Infraestructura.Sqlite
- Temas (Fase 4): mismo adaptador enlazado desde `Compartido/TemasAvalonia` y compilado contra Avalonia 12.0.0; selector de tema en la pestana de configuracion; zonas tactiles de 44 px en `App.axaml`
- Avalonia UI 12.0.0, MVVM con CommunityToolkit.Mvvm, DI
- App.axaml.cs: DI sin servicios de hardware (sin rig, audio, rotador, waterfall)
- ViewModels (5):
  - ViewModelBase
  - VentanaPrincipalMobileViewModel (navegacion por pestanas)
  - PanelLogbookMobileViewModel (lista QSOs, busqueda, filtros, creacion manual)
  - PanelMapaMobileViewModel (estadisticas por continente, DXCC, bandas, modos)
  - PanelPropagacionMobileViewModel (indices solares, predicciones por banda)
- Vistas AXAML (4):
  - VentanaPrincipalMobile.axaml (TabControl inferior con 4 pestanas)
  - PanelLogbookMobile.axaml (lista scrollable + FAB para nuevo QSO)
  - PanelMapaMobile.axaml (cards de estadisticas + lista por continente)
  - PanelPropagacionMobile.axaml (grid indices solares + lista predicciones)

#### Mobile Android (RadioAficionado.Mobile.Android) → Mobile, Dominio, Aplicacion, Infraestructura, Sqlite, Dsp, ModosDigitales, IA
- net10.0-android, Avalonia.Android 12.0.0
- MainActivity: AvaloniaMainActivity<App>
- SplashActivity: splash con redireccion automatica

#### Mobile iOS (RadioAficionado.Mobile.iOS) → Mobile, Dominio, Aplicacion, Infraestructura, Sqlite, Dsp, ModosDigitales, IA
- net10.0-ios, Avalonia.iOS 12.0.0
- AppDelegate: AvaloniaAppDelegate<App>
- Main.cs: punto de entrada

#### Web (RadioAficionado.Web) → Dominio, Aplicacion, Infraestructura, Infraestructura.Postgres, Compartido
- ASP.NET MVC con Razor Views, Bootstrap 5 local, tema oscuro
- Desplegado en ham.felcos.es (Ubuntu ARM64, PostgreSQL, Nginx, SSL)
- Data: ContextoIdentidadRadioAficionado (IdentityDbContext separado para Identity)
- Autenticacion: ApiKeyAuthenticationHandler (esquema "ApiKey" para X-Api-Key header)
- Middleware: RateLimitingMiddleware (20 req/seg, 429 + Retry-After)
- Servicios: ServicioApiKeys, RegistroServiciosConectados, ControladorTimeoutPtt, MetricasConexion
- Hubs SignalR (2): HubTunelServicio (auth ApiKey), HubRelayRig (auth cookie)
- Controllers MVC (12):
  - InicioController (homepage con estadisticas generales)
  - LogbookController (logbook publico con paginacion, filtros, detalle, mapa)
  - LogbookPrivadoController ([Authorize], CRUD completo de QSOs)
  - OperadoresController (directorio paginado, perfil publico, mapa JSON)
  - CuentaController (registro, login, logout, perfil, editar perfil)
  - EstadisticasController (dashboard publico + endpoints JSON para graficos)
  - ForoController (lectura publica, escritura con [Authorize])
  - ControlRemotoController ([Authorize], display LCD, S-meter, PTT)
  - ApiKeysController ([Authorize], CRUD claves API)
  - UtilidadesController (publico: Herramientas, Espectro, Propagacion, Satelites)
- API REST (2 controladores):
  - QsoApiController [api/qsos]: CRUD de QSOs, paginacion, filtros, [Authorize]
  - AdifApiController [api/adif]: importacion/exportacion ADIF via API, [Authorize], limite 5 MB
- Views (27 .cshtml):
  - Shared: _Layout.cshtml (con dropdown Utilidades y Descargar App), Error.cshtml
  - Inicio, Logbook (3), LogbookPrivado (3), Cuenta (4), Foro (3), Estadisticas (1)
  - ControlRemoto: Index.cshtml (LCD frecuencia, controles, PTT countdown)
  - ApiKeys: Index.cshtml (tabla claves, generacion, copia)
  - Utilidades: Herramientas, Espectro, Propagacion, Satelites
- CSS: sitio.css (alias --ra-* que apuntan a los tokens --tema-*; colores en el catálogo de temas)
- JavaScript: estadisticas.js, mapa-contactos.js, controlRemoto.js, herramientas.js, espectroRadio.js, solarDashboard.js, satelites.js
- Librerias locales: bootstrap, chartjs, leaflet, signalr, jquery, jquery-validation
- Identity: ASP.NET Identity con UsuarioRadio, cookie auth
- Temas: TemasController (`/temas/temas.css`, `/temas/ra-temas.js`), PreferenciasUiApiController (`/api/preferencias-ui`, GET y PUT), IRepositorioPreferenciasUi + RepositorioPreferenciasUi (SQL sobre `usuarios.preferencias_ui`, tolera columna inexistente), CookieTema (cookie `ra_tema`); selector de tema en el pie del layout
- wwwroot/descargas/: RadioAficionado-{Windows,Linux,macOS}-x64.tar.gz (RadioAficionado.Servicio)
- wwwroot/favicon.svg: icono antena con ondas

#### Servicio (RadioAficionado.Servicio) → todos los proyectos
- ASP.NET Core 10 con SignalR, Kestrel en localhost:5200
- Controllers API (7): OperacionController (MVC), LogbookApiController, DxccApiController, PropagacionApiController, ActivacionesApiController, ContestApiController, SatelitesApiController
- Hubs SignalR (4): HubRig, HubWaterfall, HubDecodificaciones, HubEstado
- Dtos (6): EstadoRigDto, LineaEspectroDto, MensajeDecodificadoDto, SpotDxDto, ConfiguracionConexionDto, RegistroQsoDto
- Servicios (4): ServicioEstadoOperacion, ServicioOperacionDigital, ServidorUdpWsjtx, ClienteDxClusterTelnet
- Protocolo WSJT-X: EscritorMensajeWsjtx, LectorMensajeWsjtx, TiposMensajeWsjtx
- Vistas Razor: 8 vistas + 12 partials + layout
- JavaScript: 11 modulos (operacion, waterfall, logbook, dxcc, dxcluster, propagacion, activaciones, contest, satelites)
- CSS: sitio.css, operacion.css, paneles.css (colores con `var(--tema-*)`; alias `--color-*` conservados)
- Temas: TemasController (`/temas/temas.css`, `/temas/ra-temas.js`), ConfiguracionApiController ampliado con apariencia, selector de tema en la barra lateral; el layout escribe el tema en `<html>` (sin parpadeo)

#### Lanzador (RadioAficionado.Lanzador)
- WinForms + WebView2, lanza Servicio como proceso hijo
- ConfiguracionLanzador: persistencia JSON (posicion, tamano, maximizado, puerto, DevTools)
- Health check polling, F11 pantalla completa

### Tests (~1362 tests, todos pasando, 0 fallos)
- Compartido.Tests (152, nuevo): CatalogoTemasTests (contraste AA/AAA, suaves, daltonismo), CalculadorContrasteTests, ExportadorTemaCssTests, PreferenciasAparienciaTests, CatalogoComandosTests, EscaneoColoresFijosTests (escaneo de colores fijos, tokens inexistentes, alias, layouts)
- Dominio.Tests (308):
  - ObjetosDeValor: IndicativoTests, FrecuenciaTests, LocalizadorTests, CoordenadasTests, BandaRadioTests, ModoOperacionTests
  - Entidades: QsoTests
  - Compliance: PlanDeBandaTests
  - Rig: MapeadorModosTests
  - Activaciones: ReferenciaPotaTests, ReferenciaSotaTests, ActivacionTests
  - Contests: MotorContestTests
  - Dxcc: CatalogoDxccTests, EstadisticasDxccTests
  - Confirmaciones: CruzadorConfirmacionesTests (69 casos), NormalizadorIndicativoTests, RegistroConfirmacionTests, ConfirmacionesParaPremiosTests
- Infraestructura.Tests (676):
  - Dsp: TransformadaCooleyTukeyTests, ProcesadorEspectroTests, VentanasDspTests, FabricaTransformadaFourierTests, ServicioWaterfallTests
  - Adif: ParserAdifTests, GeneradorAdifTests, ConvertidorAdifQsoTests
  - Aprs: ParserAprsTests
  - Compliance: ServicioComplianceTests
  - Configuracion: ServicioConfiguracionJsonTests
  - Confirmaciones: ClienteLoTWTests, ClienteEQslTests, ClienteClubLogTests, ServicioConfirmacionesTests (línea base, 22) + AlmacenCredencialesProtegidoTests, FirmadorTqslTests, EjecutorProcesosTests, ClienteLoTWFirmadoTests, RegistroHttpSinCredencialesTests, RepositorioConfirmacionesTests, ValidadorContactosEnvioTests, ServicioEnvioConfirmacionesTests, ControlEnviosConfirmacionesTests, ParserConfirmacionesAdifTests, ServicioConfirmacionesDescargaTests, ServicioQslPapelTests, RegistroDeConfirmacionesEnDiTests
  - Contests: GeneradorCabrilloTests
  - DxCluster: ClienteDxClusterTests
  - ModosDigitales: FiltroGoertzelTests, DecodificadorCwTests, DecodificadorRttyTests, DecodificadorPsk31Tests, RegistroDecodificadoresTests
  - Propagacion: ServicioPropagacionTests
  - PskReporter: ClientePskReporterTests
  - Qsl: GeneradorQslSkiaTests
  - Satelites: CatalogoSatelitesTests, CalculadorOrbitalTests
  - Sincronizacion: ServicioSincronizacionTests
- Servicio.Tests (131):
  - Controllers: OperacionControllerTests, LogbookApiControllerTests (con RegistrarQso), ContestApiControllerTests
  - Hubs: HubRigTests, HubWaterfallTests
  - Servicios: ServicioEstadoOperacionTests, ServicioOperacionDigitalTests, ColoreadorIndicativosTests
  - Protocolo: EscritorMensajeWsjtxTests, LectorMensajeWsjtxTests
  - Dtos: LineaEspectroDtoTests
  - Integracion: OperacionIntegracionTests (WebApplicationFactory + InMemory DB, 25 tests)
- Web panel de administracion (2026-11-27): `Web/Controllers/AdminController.cs`, `Web/Servicios/Admin/` (almacen cifrado de ajustes de correo, proveedor de opciones en caliente, validador, registro con auditoria persistente `AlmacenAuditoriaPanel`, `ServicioEliminacionUsuarios`, `GeneradorCsvUsuarios`, filtro de acceso, decorador del enviador), `Web/ViewModels/Admin/AdminViewModels.cs`, `Web/Views/Admin/*`, `Web/Resources/RecursoAdminWeb.*`, `Web/wwwroot/js/admin.js`; tests en `Web.Tests/Admin/`
- Web paridad con la app (2026-11-26): `Web/Controllers/{Dxcc,Satelites,Contest,Activaciones,Roster}Controller.cs` (base `ControladorParidadBase`), `Web/Servicios/Paridad/` (calculos de DXCC, ritmo y calendario de contest; servicios de activaciones, satelites y roster), `Web/ViewModels/ParidadViewModels.cs`, `Web/Views/{Dxcc,Satelites,Contest,Activaciones,Roster}/Index.cshtml` + `Shared/_AvisosParidad.cshtml`, `Web/wwwroot/js/paridadGraficos.js`, `Web/wwwroot/css/paridad.css`, `Web/Resources/RecursoParidadWeb.*`; tests en `Web.Tests/Paridad/`
- Web.Tests (67):
  - Api: QsoApiControllerTests
  - Controllers: InicioControllerTests, LogbookControllerTests, LogbookPrivadoControllerTests, OperadoresControllerTests
- Aplicacion.Tests (29):
  - Qsos: RegistrarQsoHandlerTests, RegistrarQsoValidadorTests
- Escritorio.Tests (53):
  - ViewModels: PanelLogbookViewModelTests, ConfiguracionViewModelTemasTests, ColoresDeTemaDePropagacionTests
  - Temas: EscaneoColoresAvaloniaTests (colores fijos en vistas y codigo de Escritorio y Movil, recursos existentes), AlmacenPreferenciaTemaConfiguracionTests
- Mobile.Tests (17, nuevo): ViewModels: TemasMobileViewModelTests (selector de tema y colores de propagacion)
- IA.Tests (86):
  - AnalizadorPropagacionMlNetTests, ClasificadorSenalesMlNetTests, MotorInferenciaOnnxTests, EntrenadorModelosIaTests

### Features

- ✅ Estructura de solucion completa (14+5 proyectos)
- ✅ Objetos de valor del dominio (24 bandas, 48+43 modos ADIF)
- ✅ Modelo de compliance regulatorio (PlanDeBandaItu, IARU 3 regiones)
- ✅ ServicioCompliance con verificacion de frecuencia/modo
- ✅ Interfaces de dominio completas (23 interfaces)
- ✅ Entidad Qso + handler MediatR
- ✅ EF Core con SQLite + PostgreSQL + migracion inicial
- ✅ ClienteRigctld (control de radio via TCP)
- ✅ ClienteRotctld (control de rotador via TCP)
- ✅ PipelineAudioNAudio (captura/transmision)
- ✅ FFT managed Cooley-Tukey + ProcesadorEspectro
- ✅ UI escritorio MVVM (rig bar, waterfall, mensajes, QSO form)
- ✅ WaterfallControl con SkiaSharp
- ✅ ViewModels conectados a DI real (PanelRig polling, PanelRegistroQso con MediatR)
- ✅ ADIF parser/generador completo (RegistroAdif, ParserAdif, GeneradorAdif, ConvertidorAdifQso)
- ✅ Logbook UI (PanelLogbook con DataGrid paginado, filtros, import/export ADIF)
- ✅ DX Cluster (IDxCluster, ClienteDxCluster, PanelDxCluster)
- ✅ IRepositorioQso ampliado con paginacion y filtros (FiltroQso)
- ✅ Motor de Contests (MotorContest, ReglaContest, ConfiguracionContest)
- ✅ GeneradorCabrillo (formato de logs para contests)
- ✅ Panel de Contest UI (PanelContest con marcador en tiempo real)
- ✅ Activaciones POTA/SOTA (Activacion, ReferenciaPota, ReferenciaSota, ServicioActivaciones)
- ✅ Panel de Activaciones UI (PanelActivaciones con cronometro)
- ✅ PSK Reporter (IPskReporter, ClientePskReporter)
- ✅ Configuracion persistente JSON (ConfiguracionCompleta, ServicioConfiguracionJson)
- ✅ Ventana de Configuracion UI (VentanaConfiguracion con pestanas)
- ✅ Tracking DXCC (CatalogoDxcc ~170 entidades, EstadisticasDxcc, ConfirmacionQso)
- ✅ Panel DXCC UI (PanelDxcc con filtros, barras de progreso, indicadores visuales)
- ✅ Confirmaciones externas (ClienteLoTW, ClienteEQsl, ClienteClubLog, ServicioConfirmaciones)
- ✅ Propagacion (ServicioPropagacion basado en SFI, predicciones HF)
- ✅ Panel de Propagacion UI (PanelPropagacion con indices solares y tabla de bandas)
- ✅ Web MVP: homepage con estadisticas + logbook publico paginado con filtros
- ✅ ASP.NET Identity (registro, login, perfil, editar perfil, UsuarioRadio)
- ✅ API REST (QsoApiController + AdifApiController, DTOs, Mapeadores, [Authorize])
- ✅ Sincronizacion bidireccional escritorio ↔ web (IServicioSincronizacion, ServicioSincronizacion, EstadoSincronizacionViewModel)
- ✅ Mapa de contactos con Leaflet (Logbook/Mapa, mapa-contactos.js, marcadores interactivos)
- ✅ Dashboard de estadisticas con Chart.js (EstadisticasController, graficos por banda/modo/continente)
- ✅ Foro de la comunidad (CategoriaForo, HiloForo, RespuestaForo, ForoController, vistas)
- ✅ Decodificador CW (DecodificadorCw, FiltroGoertzel, TablaMorse, ConfiguracionCw)
- ✅ APRS (PaqueteAprs, ClienteAprsIs, ParserAprs, ConfiguracionAprs)
- ✅ Satelites amateur (CatalogoSatelites, CalculadorOrbital, Tle, ServicioSatelites, PanelSatelitesViewModel)
- ✅ Generador de tarjetas QSL (PlantillaQsl, DatosQsl, GeneradorQslSkia con SkiaSharp)
- ✅ Waterfall en vivo (IServicioWaterfall → ServicioWaterfall → PanelWaterfallViewModel)
- ✅ FFTW3 nativa (FabricaTransformadaFourier con fallback Cooley-Tukey)
- ✅ Decodificador FT8 (ft8_lib P/Invoke)
- ✅ Migracion EF Core PostgreSQL para Identity (FabricaContextoIdentidadEnDiseño + MigrationsAssembly)
- ✅ Logbook privado (LogbookPrivadoController [Authorize], CRUD completo)
- ✅ Modos digitales: FT4, RTTY (Goertzel dual), PSK31 (BPSK), JS8 (multi-velocidad) + RegistroDecodificadores
- ✅ IA con ML.NET (AnalizadorPropagacion FastTree + ClasificadorSenales SdcaMaximumEntropy)
- ✅ Perfiles publicos de operadores (OperadoresController: directorio, perfil, mapa JSON)
- ✅ ~1362 tests, 0 fallos
- ✅ SDR (SoapySDR)
- ✅ Mas modos digitales (SSTV, Olivia, JT65, JT9, WSPR, FT2, Q65)
- ✅ ONNX Runtime (modelos pre-entrenados)
- ✅ Mobile (Avalonia Mobile Android + iOS)
- ✅ UI Web tipo WSJT-X: Kestrel + 4 hubs SignalR + 7 APIs REST + Canvas waterfall
- ✅ Auto-sequencing FT8: maquina de estados, GeneradorAudioFt8, ColoreadorIndicativos
- ✅ Protocolo UDP WSJT-X compatible (JTAlert, GridTracker, N1MM+)
- ✅ Split VFO + PTT DTR/RTS en 3 protocolos CAT + rigctld
- ✅ Lanzador WebView2 con configuracion persistida (posicion, tamano, puerto)
- ✅ Log QSO desde panel operacion (POST /api/logbook/registrar)
- ✅ Contest con datos reales del repositorio (QSOs 48h, multiplicadores DXCC, rate)
- ✅ DXCC: barra progreso, filtro continente, colores semaforo
- ✅ Propagacion: indices solares con colores (SFI/SN/A/K)
- ✅ Tests integracion WebApplicationFactory + InMemory DB (25 tests)
- ✅ Control remoto del rig (ADR-005): API keys, SignalR relay, WebRTC stub, rate limiting, PTT timeout
- ✅ Despliegue produccion ham.felcos.es (PostgreSQL, Nginx, SSL)
- ✅ Utilidades publicas web: Herramientas, Espectro, Propagacion Solar, Satelites
- ✅ Descargas multiplataforma RadioAficionado.Servicio (Windows, Linux, macOS)
- ✅ Paginas publicas: Estadisticas, Foro (lectura), Mapa sin auth
- ✅ Docker compose (web + PostgreSQL)
- ✅ CI/CD (GitHub Actions)
- 🔨 WebRTC audio real (SIPSorcery) — actualmente stub
- 📋 Migracion EF para tabla claves_api en PostgreSQL
- 📋 Test end-to-end con radio real + control remoto web


## Control de radio (PRP `prp-control-rig-hamlib`, Fases 0 a 6)

- **Dominio/ControlRig:** `PerfilRadio`, `OpcionesRadio` (enumerados), `ModeloCatalogo` (+ `CatalogoRadios`, `CapacidadesModelo`), `DiagnosticoCat`, `InterfacesControlRig` (`ICatalogoRadios`, `IRepositorioPerfilesRadio`, `IGestorMotorRig`, `IEnumeradorPuertos`, `IComprobadorPuertoSerie`)
- **Aplicacion/ControlRig:** `ValidadorPerfilRadio`, `DerivadorValoresPerfil`, `GestorPerfilesRadio`, `ExportadorPerfilesRadio`
- **Nativo.Rig:** ver arriba (Hamlib, Decoradores, Puertos, Conexion, Migracion)
- **Servicio/ControlRig:** `ServicioConexionRig` (dueno unico del hardware), `ControlRigActivo` (`IControlRig` de DI), `RepositorioPerfilesRadioJson` (`perfiles-radio.json`), `RegistroDiagnosticoCat`, `TextosControlRig` (es/en), `ConfiguracionControlRig` (`AgregarControlRigServicio` + `InicializadorPerfilesRadio`); `Dtos/ControlRigDtos.cs`; `Hubs/HubRig.cs` (catalogo, perfiles, pruebas, diagnostico)
- **Datos locales** (`%APPDATA%\RadioAficionado`, o `ControlRig:CarpetaDatos`): `perfiles-radio.json`, `catalogo-radios.json` (ultima copia valida), `rigctld.pid`
- **Tests:** `Infraestructura.Tests/Rig/` (parsers con capturas reales en `Rig/Fixtures/`, equivalencias, argumentos, disyuntor, gestor con dobles y con el motor real, decoradores, migracion, puertos, caracterizacion; dobles en `Rig/Dobles/`), `Aplicacion.Tests/ControlRig/`, `Servicio.Tests/ControlRig/` (+ `Servicios/ServicioEstadoOperacionCaracterizacionTests.cs`, `Integracion/ControlRigRegistroCaracterizacionTests.cs`)
- **Fase 4 (relay y seguridad):** `Dominio/ControlRig/CoordinadorPtt.cs` (`ICoordinadorPtt`, `RespuestaPtt`, `ResultadoPtt`, `MotivoLiberacionPtt`); `Servicio/ControlRig/CoordinadorPtt.cs` (+ `ControlRigConCoordinadorPtt`), `Servicio/ControlRig/ServidorProxyRigctl.cs` (radio compartido, solo loopback, `AjustesProxyRigctl`); `Servicio/Remoto/ServicioComandosRemotosRig.cs`, `Servicio/Remoto/AuditoriaRemota.cs` (`IAuditoriaRemota`, `LimitadorComandosRemotos`, `PropietarioEstacion`); `Servicio/Seguridad/ServicioTokenSesionLocal.cs` (`IValidadorCredencialLocal`); Web: `Hubs/HubRelayRig.cs`, `Hubs/HubTunelServicio.cs` y `Servicios/ControladorTimeoutPtt.cs` conectados al relay; contratos nuevos en `Compartido/Contratos/` (`TipoComandoRig`, `RespuestaRemotoRig`)
- **Fase 5 (pantallas):** `Servicio/Controllers/ControlRigApiController.cs` (`/api/control-rig`), `Servicio/Views/Operacion/Radio.cshtml`, `Servicio/Views/Paneles/_RigTextos.cshtml`, `Servicio/Resources/ClavesRig.cs` + claves `Rig_*` en `RecursoCompartido.es|en.resx`, `Servicio/wwwroot/js/radioConfigUi.js` (interfaz comun; copia identica en `Web/wwwroot/js`), `radioLocal.js`, `Servicio/wwwroot/css/radioConfig.css` (copia identica en `Web/wwwroot/css`); Web: `Controllers/ControlRemotoController.Radio`, `Views/ControlRemoto/Radio.cshtml`, `wwwroot/js/controlRadio.js` (transporte por el relay), `wwwroot/js/radioTextos.js` (textos es/en generados)
- **Fase 6 (Escritorio cliente):** `Escritorio/Rig/` (`ConexionHubRig.cs`, `ClienteRigServicio.cs`, `LocalizadorServicioLocal.cs`, `TextosRig.cs`, `PerfilRigVm.cs`, `ConfiguracionRigEscritorio.cs`); `PanelRigViewModel` con modo servicio; `Escritorio.Tests/Rig/`
- **Tests de las Fases 4 a 6:** `Servicio.Tests/ControlRig/` (`CoordinadorPttTests`, `ServicioComandosRemotosRigTests`, `ServidorProxyRigctlTests`, `HubRigPttYAprobacionLocalTests`), `Servicio.Tests/Controllers/` (`ControlRigApiControllerTests`, `RadioConfigRecursosTests`), `Servicio.Tests/Integracion/ControlRigPantallaIntegracionTests.cs`, `Web.Tests/Servicios/RelayRigPttYAislamientoTests.cs`, `Web.Tests/Controllers/ControlRemotoRadioTests.cs`, `Dominio.Tests/Contratos/ContratosFase4RigTests.cs`
- **Fase 8 (empaquetado y licencias) y revision de seguridad de la Fase 4 (2026-11-24):** `Nativo.Rig/Empaquetado/` (`ManifiestoHamlib`, `VerificadorPaqueteHamlib`, `ProbadorVersionRigctld`, `EmpaquetadorHamlib`); proyecto `src/RadioAficionado.Herramientas.Hamlib` (linea de comandos del publish); objetivo `IncluirHamlibOficial` en `Servicio.csproj`; `empaquetado/hamlib/hamlib-manifiesto.json` (SIN RELLENAR); `Servicio/Seguridad/ProteccionLocalMiddleware.cs` (Host y Origin); `ARQUITECTURA.md`; `docs/adr/ADR-009` y `ADR-010`; `docs/referencia/hamlib-plataformas-y-empaquetado.md`; avisos de Hamlib en `NOTICES.md`.
- **PTT por tarjeta CM108, pin GPIO y coordinador ampliado (PRP ptt-gpio-cm108, 2026-11-25):** `Dominio/ControlRig/Ptt/` (`ConfiguracionPtt`, `ContratosPtt`: `IControladorPtt`, `IDispositivoHid`, `IProveedorHid`, `IPuertoGpio`, `IProveedorGpio`, `IFabricaControladoresPtt`, `ICatalogoDispositivosPtt`, `DispositivoPtt`, `RegistroTransmision`, `IRegistroTransmisiones`, `IAlmacenBloqueoPtt`, `AvisoPtt`); `MetodoPttPerfil` con `TarjetaCm108` y `PinGpio`, `PerfilRadio.Ptt`; `ICoordinadorPtt` ampliado (bloqueo, arranque, avisos, `LiberarTodoAsync`); `Aplicacion/ControlRig/ValidadorConfiguracionPtt.cs`; `Nativo.Rig/Ptt/` (`InformeCm108`, `ControladorPttCm108`, `ControladorPttGpio`, `ControladoresSobreControlRig` con orden, linea serie y VOX, `CatalogoDispositivosHid`, `ProveedoresHardwarePtt` con `ProveedorHidSharp`, `ProveedorGpioSistema` y `ProveedorGpioSysfs`, `FabricaControladoresPtt`); `Infraestructura/Ptt/RegistroTransmisionesJsonl.cs` (+ `AlmacenBloqueoPttJson`); `Servicio/ControlRig/CoordinadorPtt.cs` (ampliado), `ServiciosSeguridadPtt.cs` (`ServicioEstadoSeguroPtt`, `VigilanteEnergiaPtt`, `FuenteEventosEnergiaSistema`, `BufferAvisosPtt`, `CorteDeAudioPorPtt`), `Servicio/Controllers/PttApiController.cs` (`/api/control-rig/ptt/*`); pantalla: `radioConfigUi.js` (campos, dispositivos, prueba en seco, panel de PTT y seguridad, historial), `radioLocal.js` (`ptt`), `radioConfig.css`, 99 claves `Rig_Ptt_*` en `RecursoCompartido.es|en.resx`, `ClavesRig.cs` y `Web/wwwroot/js/radioTextos.js`. Datos locales nuevos: `transmisiones.jsonl` y `bloqueo-ptt.json`. Guia: `docs/guias/ptt-montaje-y-permisos.md`; ADR-015.
- **Tests del PTT:** `Infraestructura.Tests/Rig/Ptt/` (`DoblesPtt`, `ControladoresHardwarePttTests`, `CatalogoYProveedoresPttTests`, `ControladoresSobreControlRigTests`, `RegistroTransmisionesYBloqueoTests`, `InvariantesHardwarePttTests`), `Aplicacion.Tests/ControlRig/` (`ValidadorConfiguracionPttTests`, `GestorPerfilesPttRemotoTests`), `Servicio.Tests/ControlRig/` (`CoordinadorPttAmpliadoTests`, `ServicioConexionRigPttHardwareTests`, `EstadoSeguroYEnergiaPttTests`, `OperacionDigitalCorteDePttTests`, `RepositorioPerfilesPttTests`, `OrdenDeArranqueDelServidorTests`), `Servicio.Tests/Integracion/PttApiIntegracionTests.cs`, ampliaciones en `Servicio.Tests/Controllers/RadioConfigRecursosTests.cs`.
- **Tests de la revision de seguridad y de la Fase 8:** `Servicio.Tests/Seguridad/ProteccionLocalMiddlewareTests.cs`, ampliaciones en `Servicio.Tests/ControlRig/ServicioComandosRemotosRigTests.cs` y `HubRigPttYAprobacionLocalTests.cs`, `Web.Tests/Controllers/ControlRemotoJsSeguridadTests.cs`, `Web.Tests/Servicios/RelayRigPttYAislamientoTests.cs`, `Infraestructura.Tests/Rig/EmpaquetadoHamlibTests.cs`.
- **Datos locales nuevos:** `ajustes-control-rig.json` (radio compartido) junto a `perfiles-radio.json`
- **Spec viva:** `docs/specs/control-rig.md`

---

## Saneamiento tecnico (PRP `prp-saneamiento-tecnico`, 2026-11-24)

#### Raiz del repositorio
- `Directory.Build.props` (NuGet Audit), `CONTRIBUIR.md`, `.github/dependabot.yml`, `.github/workflows/ci.yml` (puerta de vulnerabilidades, SBOM, pruebas `Postgres`), `Dockerfile` (imagenes `10.0` con digest), `.gitignore` (`publish-*/`).
- `scripts/comprobar_vulnerabilidades.py` (puerta de CI) y `docs/seguridad/` (`excepciones-vulnerabilidades.json`, `licencias.md`).
- `docs/migraciones/`: `postgres-baseline-ef.md`, `postgres-baseline-ef-registrar.sql`, `postgres-fechas-timestamptz.md`, `postgres-fechas-timestamptz.sql` (NO ejecutados). `docs/guias/secretos-desarrollo.md`. `docs/adr/ADR-012-...`. 16 especificaciones nuevas en `docs/specs/`.

#### Infraestructura.Postgres
- `Migraciones/` (`LineaBaseContextoRadioAficionado`, `FechasATimestamptz`, snapshot), `FabricaContextoPostgresEnDiseño.cs`, `ConfiguracionPostgres.ConfigurarOpciones` (migraciones en este ensamblado, historial propio).

#### Infraestructura / Dominio / Nativo.Dsp / Servicio / Web
- `Infraestructura/Salud/` (`ComprobacionBaseDeDatos`, `ComprobacionServicioOpcional`); `ContextoRadioAficionado.UsarFechasNativas`; `RepositorioQso.ObtenerRecientesAsync`; `IRepositorioQso.ObtenerRecientesAsync` (metodo por defecto).
- `Nativo.Dsp/ProcesadorEspectroIq.cs` (FFT compleja del waterfall del SDR).
- `Servicio/Remoto/ResolutorClaveRelay.cs`; `ClienteRelaySignalR` y `ClienteDxClusterTelnet` exponen su estado; `LogbookApiController` (exportar ADIF, indicativo propio).
- `Web/Data/UnidadDeTrabajoIdentidad.cs` (`IUnidadDeTrabajoIdentidad`).
- `Dominio/Aprs/PaqueteAprs.Ssid`; `Dominio/Interfaces/ServicioExterno.RelayWeb` (al final del enum).

#### Tests nuevos
- Compartido.Tests: `Repositorio/` (secretos, arquitectura de dependencias, puerta de vulnerabilidades). Infraestructura.Tests: `Postgres/` (esquema sin base de datos y 4 pruebas reales que se saltan), `Salud/`, `Persistencia/RepositorioQsoRecientesTests`, `Aprs/ParserAprsSsidTests`, `Sdr/EspectroIqComplejoTests`. Servicio.Tests: `Controllers/LogbookApiControllerSaneamientoTests`, `Integracion/SaludIntegracionTests`, `Remoto/ResolutorClaveRelayTests`, `Dtos/ContratosJsonTests`. Web.Tests: `Servicios/UnidadDeTrabajoIdentidadTests`. Escritorio.Tests: `ViewModels/PanelLogbookViewModelImportacionTests`. IA.Tests: reloj fijo y 100 ejecuciones.

## Interoperabilidad del log (PRP `prp-interoperabilidad-log`, 2026-11-24)

#### Dominio (`Dominio/Interoperabilidad`, `Dominio/Configuracion/ConfiguracionInteroperabilidad.cs`)
- `Necesidades.cs` (CategoriaNecesidad, ModificadorCq, InfoCq, ResultadoEntidad, NecesidadIndicativo), `Contratos.cs` (IResolutorEntidades, IIndiceLogbook, IEvaluadorNecesidades, IDetectorDuplicados, IPublicadorQsoGuardado, QsoGuardadoArgs, ExtensionesEntidad), `Entregas.cs` (DestinoEntrega, EstadoEntrega, EntregaQso, IRepositorioEntregas), `CamposAdifQso.cs` (+ IRepositorioCamposAdif), `Wavelog.cs` (IClienteWavelog, IServicioEntregaWavelog y sus resultados), `Importacion.cs` (ContactoEntrante, IServicioImportacionContactos).

#### Aplicacion (`Aplicacion/Interoperabilidad`)
- `IndiceLogbook`, `EvaluadorNecesidades`, `RosterEnVivo` (+ DecodificacionRoster, EstacionRoster, CalculadorGeografico, LimitadorAvisos), `DetectorDuplicados` (+ `PublicadorQsoGuardado`), `AnalizadorMensajeCq`, `ResolucionEntidades` (NormalizadorPortable, ResolutorEntidadesCatalogo, TablaPrefijos, ResolutorEntidadesPrefijos, ProveedorResolutorEntidades).

#### Infraestructura
- `Interoperabilidad/`: `ClienteWavelog`, `ServicioEntregaWavelog`, `ServicioImportacionContactos` (+ ConstructorQsoEntrante), `N1mm.cs` (ParserN1mmXml, FormateadorN1mm), `CargadorPrefijos` (+ ServicioTablaPrefijos).
- `Adif/PerfilesYCamposAdif.cs` (PerfilesAdif, CamposAdifDesconocidos, ExportadorAdif); `GeneradorAdif.VersionAdif` = 3.1.6.
- `Persistencia/`: `RepositoriosInteroperabilidad.cs` (RepositorioEntregas, RepositorioCamposAdif), `Configuraciones/InteroperabilidadConfiguraciones.cs`; `ContextoRadioAficionado` + DbSets `EntregasQso` y `CamposAdifQsos`.
- `Infraestructura.Sqlite/Migraciones/20261124103436_AgregarInteroperabilidad`.

#### Servicio
- `Protocolo/`: `AnalizadorMensajesWsjtx` (lector estricto), `MapaModosWsjtx`, `EscritorMensajeWsjtx` y `TiposMensajeWsjtx` ampliados (17 tipos, esquemas 2 y 3).
- `Interoperabilidad/`: `EmisorUdpWsjtx`, `ReceptorUdpWsjtx`, `ProcesadorMensajesUdp`, `MonitorUdp` (+ LimitadorFrecuencia, RegistroModoDemo), `GrabacionUdp.cs` (GrabadorUdp, ReproductorUdp), `ServicioN1mm` (+ RegistradorEntregas), `ServiciosRoster.cs` (ClasesNecesidad, ServicioRosterEnVivo, PuenteRosterSignalR, ServicioRespuestaRoster, ServicioAutomatizacionWavelog), `VigilanteCarpetaAdif`, `ProveedorAjustesInterop` (+ DestinoUdp).
- `Controllers/RosterApiController.cs`, `Controllers/InteropApiController.cs`, `OperacionController` (Roster, MapaVivo, Interoperabilidad); `Hubs/HubRoster.cs`; `Dtos/RosterDtos.cs`.
- `Views/Operacion/Roster|MapaVivo|Interoperabilidad.cshtml`, `Views/Paneles/_IntTextos.cshtml`; `wwwroot/js/interopComun.js`, `roster.js`, `mapaVivo.js`, `interoperabilidad.js`; `wwwroot/css/interoperabilidad.css`; `wwwroot/lib/mapa-base/paises-110m.geojson`; `Resources/ClavesInteroperabilidad.cs` y claves `Int_*` en los dos `.resx`.
- `Servicios/ServidorUdpWsjtx.cs`: se conserva sin registrar (propuesta de borrado en `PENDIENTES.md`).

#### Escritorio
- `ViewModels/PanelRosterViewModel.cs`, `ViewModels/TextosRoster.cs`, `Vistas/PanelRoster.axaml(.cs)`; pestana Roster en `VentanaPrincipal`.

#### Tests nuevos
- Dominio: `Entidades/InteroperabilidadDominioTests`. Aplicacion: `Interoperabilidad/` (40 casos de necesidades, nucleo). Infraestructura: `Interoperabilidad/` (Wavelog e importacion, N1MM+ y prefijos, ADIF con 30 ficheros, persistencia EF con SQLite real). Servicio: `Protocolo/ConformidadProtocoloWsjtxTests` (34 casos de ida y vuelta y hostiles), `Interoperabilidad/` (procesador, sockets en loopback, grabar y reproducir, N1MM+, vigilante, API e i18n). Escritorio: `ViewModels/PanelRosterViewModelTests`.

## Internacionalizacion (PRP `prp-i18n-web`, 2026-11-25)

#### Compartido (`Idiomas/`)
- `DefinicionIdioma`, `RegistroIdiomas`, `IdiomasDisponibles` (registro unico), `ReglasPlural`, `ValidadorMarcadores`, `PseudoLocalizador`, `FormatosRegionales`, `PreferenciaIdioma`, `DiccionarioJs` + `DiccionarioConstruido`, `RecursosIdiomas`; `Idiomas/Recursos/ra-i18n.js` (embebido, un unico origen para las dos webs).

#### Web
- `Resources/RecursoWeb.cs` (marcador) y `RecursoWeb.{es,en,pt,ca,gl,eu}.resx`; `Servicios/Idiomas/` (`LocalizadorConRespaldo`, `ConfiguracionIdiomasWeb`, `CookieIdioma`, `ExtensionesTextos`); `Controllers/IdiomaController.cs` (`/idioma/establecer`, `/i18n/*`); `Views/Shared/_SelectorIdioma.cshtml`; `_ViewImports` inyecta `L`.

#### Servicio
- `Idiomas/` (`LocalizadorConRespaldo`, `ConfiguracionIdiomasServicio`, `FiltroIdiomaGuardado`); `Controllers/IdiomaController.cs` (`/i18n/*`, mapa de nombres antiguos de `window.i18n`); `Resources/RecursoCompartido.{es,en,pt,ca,gl,eu}.resx` (claves `js.*` y de vistas anexadas).

#### Escritorio
- `ViewModels/OpcionIdioma.cs` y selector en `Vistas/VentanaConfiguracion.axaml`.

#### Herramientas y docs
- `scripts/i18n_vistas.py`, `scripts/i18n_cobertura.py`; `docs/specs/i18n.md`, `docs/adr/ADR-013-*.md`, `docs/guias/anadir-idioma.md`.

#### Tests nuevos
- Compartido.Tests: `Idiomas/IdiomasCompartidoTests.cs`. Web.Tests: `Idiomas/` (`ParidadIdiomasTests`, `EscanerLiteralesTests` + `ExtractorLiterales`, `LocalizadorConRespaldoTests`, `LocalizacionWebHostTests`, `IdiomaControllerTests`, `ExtensionesTextosTests`, `IdiomasWebIntegracionTests`). Servicio.Tests: `Integracion/IdiomasIntegracionTests.cs`. Escritorio.Tests: `ViewModels/ConfiguracionViewModelIdiomaTests.cs`.

## Seguimiento de satelites (PRP `prp-satelites-doppler-rotor`, 2026-11-25)

#### Dominio (`Satelites/`)
- `EstadoDopplerSatelite`, `ModelosSeguimiento.cs` (`EstadoSeguimiento`, `MotivoPausaSeguimiento`, `ObjetivoRotor`, `LimitesRotor`, `PerfilRotor`, `FavoritoSatelite`, `ConfiguracionSeguimiento`, `UbicacionEstacion`), `ContratosSeguimiento.cs` (`SolicitudSeguimiento`, `ResultadoOrdenSeguimiento`, `InstantaneaSeguimiento`, `ResumenPasoSeguido`, `IServicioSeguimientoSatelite`), `InterfacesSeguimiento.cs` (`IAlmacenTle`, `IFuenteElementosOrbitales`, `IComprobadorRelojSistema`, `IControlSeguimientoRemoto`, `IControlRotadorExtendido`, antiguedad de elementos); `TransponderSatelite` ampliado; `ConfiguracionEstacion` con coordenadas exactas.

#### Aplicacion (`Satelites/`)
- `CalculosSeguimiento.cs` (`CalculadorDoppler`, `ReglaRelacionTranspondedor`, `LimitadorRotor`, `PlanificadorSeguimiento`), `PasosYAlertas.cs` (`PosicionSolar`, `FiltroPasos`, `FiltroFranjaHoraria`, `EvaluadorAlertasPasos`, `RosaDeVientos`, `GeneradorCalendarioIcs`, `PortabilidadAjustesSeguimiento`).

#### Infraestructura
- `Satelites/PropagadorSgp4.cs`, `GeometriaObservador.cs`, `AlmacenTleEnDisco.cs`; `CalculadorOrbital`, `ServicioSatelites`, `CatalogoSatelites`, `Tle` ampliados; `Reloj/ComprobadorRelojSistema.cs` (SNTP).

#### Nativo.Rotador
- `GestorProcesoRotctld.cs` (gestor, fabrica de procesos, `ConstructorArgumentosRotctld`), `ClienteRotctld` con recorrido extendido.

#### Servicio
- `Satelites/` (`ServicioSeguimientoSatelite`, `ServiciosAuxiliaresSeguimiento` con hub, alertas, autodiagnostico y DTO, `EquiposSeguimiento` con `ConexionRotorRotctld`, `RotorSimulado`, `RadioSimulado` y `ContextoRadioServicio`, `PersistenciaSeguimiento`, `ConfiguracionSeguimientoServicio`), `Controllers/SeguimientoSatelitesApiController.cs` y `SatelitesApiController.cs` ampliado, `Views/Operacion/SeguimientoSatelites.cshtml`, `Views/Paneles/_SegTextos.cshtml`, `wwwroot/js/seguimientoSatelites.js`, `wwwroot/css/seguimientoSatelites.css`, `Resources/ClavesSeguimiento.cs` y claves `Seg_*` en los `.resx`; datos en la carpeta de datos del Servicio: `seguimiento-satelites.json`, `pasos-seguidos.json`, `tle-cache.txt`, `rotctld.pid`.

#### Compartido y Web
- `Contratos/EstadoSeguimientoRemotoDto.cs`, `TipoComandoRig.DetenerSeguimiento`; Web: `RecibirEstadoSeguimiento` (`IClienteHubRelay`), `ReportarEstadoSeguimiento` (`HubTunelServicio`), tarjeta en `Views/ControlRemoto/Index.cshtml` y `controlRemoto.js`.

#### Escritorio
- `Satelites/ClienteSeguimientoServicio.cs`, `Satelites/TextosSeguimiento.cs`; `PanelSatelitesViewModel` y `PanelSatelites.axaml` con la seccion de seguimiento.

#### Tests nuevos
- Aplicacion: `Satelites/` (2). Infraestructura: `Satelites/` (`PropagadorSgp4Tests`, `DopplerOrbitalTests`, `ServicioSatelitesElementosTests`, `ComprobadorRelojTests`, `CatalogoSeguimientoTests`), `Rotador/RotorSeguimientoTests`. Servicio: `Satelites/` (`ServicioSeguimientoSateliteTests`, `SeguimientoRemotoTests`, `SeguimientoIntegracionTests`, `SeguimientoRecursosTests`, `CriteriosDeExitoTests`). Escritorio: `Satelites/SeguimientoEscritorioTests`. Web: `Servicios/SeguimientoSatelitesRelayTests`.
- **App movil de control remoto (PRP movil-control-remoto, 2026-11-25):** `Compartido/Movil/ContratosMovil.cs` (`SolicitudLoginMovil`, `RespuestaSesionMovil`, `VersionProtocoloRelay`, `DispositivoMovilDto`, `SuscripcionEspectro`, `TicketHubMovil`); `Dominio/Movil/` (`DispositivoMovil`, `IServicioDispositivosMovil`, `IProveedorPush`); Web: `Autenticacion/ManejadoresMovil.cs` (esquemas `MovilBearer` y `TicketHub`), `Controllers/MovilAutenticacionController.cs` (`/api/movil/*`), `Controllers/DispositivosMovilController.cs` y `Views/DispositivosMovil/Index.cshtml` ("Mis dispositivos moviles"), `Servicios/Movil/` (`ServicioDispositivosMovil`, `EstadoMovil.cs` con `TicketsHub`, `RegistroDispositivosRevocados`, `RegistroConexionesMovil`, `RegistroSuscripciones`, `LimitadorLoginMovil`, `ComprobadorVigenciaMovil`, `VigilanteConexionesMovil`, `ReductorEspectro`, `ConfiguracionDataProtectionWeb`, `ConfiguracionServiciosMovil`), `Hubs/HubRelayRig` (cookie o ticket, suscripciones, version) y `HubTunelServicio` (espectro y decodificaciones por suscripcion), `Data/ContextoIdentidadRadioAficionado` (`DispositivosMovil`), `Migrations/20261125112548_AgregarDispositivosMovil.cs` (NO aplicada), 23 claves `Movil_Dispositivos_*` en `RecursoWeb.es|en.resx`; Mobile: `Remoto/` (`Abstracciones.cs`, `AjustesMovil.cs` con consumo de datos, registro de transmisiones y alertas, `ServicioSesionMovil.cs`, `ClienteRelay.cs` con `ClienteRelayMovil` y `FabricaConexionHubSignalR`, `RadioSimulada.cs` con `ConmutadorRelay`, `TextosMovil.cs`, `Utilidades.cs`), `ViewModels/` (`PanelRadioMobileViewModel`, `PanelWaterfallMobileViewModel`, `PanelDecodificacionesMobileViewModel`, `AjustesMobileViewModel`, `PantallaConexionMobileViewModel`, `VentanaPrincipalMobileViewModel.Remoto.cs`), `Vistas/` (cinco vistas nuevas y `VentanaPrincipalMobile.axaml` con 7 pestanas), `Controles/WaterfallMobileControl.cs`; heads: `Mobile.Android/PlataformaAndroid.cs` (Keystore, BiometricPrompt, vibracion, pantalla encendida) y `Mobile.iOS/PlataformaIos.cs` (Keychain, LocalAuthentication, vibracion); tests: `Web.Tests/Movil/` (integracion con la aplicacion real, EF InMemory y SignalR sobre TestServer) y `Mobile.Tests/Remoto` y `ViewModels`. Docs: `docs/specs/movil-control-remoto.md`, ADR-016, `docs/migraciones/postgres-dispositivos-movil.md`.

## Calidad de decodificadores (PRP `prp-calidad-decodificadores`, 2026-11-25)

#### Dominio (`Calidad/`)
- `ModelosCalidad.cs`: `MotorDecodificacion` (Propio, ExternoWsjtx, Ambos), `CapacidadDecodificacion`, `EstadoDisponibilidad`, `IDecodificadorAutodescrito`, `MensajeReferencia`, `ResultadoMotorExterno`, `IMotorDecodificacionExterno`, `ICodificadorTonos`, `SenalSintetica`, `CasoSintetico`, `ConfiguracionSintetico`, `IGeneradorMaterialSintetico`.
- `ModelosHistorial.cs`: `LineaHistorial`, `ResumenImportacion`, `DiaHistorial`, `IAlmacenHistorialWsjtx`. `FormatoWav.cs`: lectura y escritura de WAV PCM de 16 bits mono y `AudioWav.SegundosConSenal` (deteccion de audio truncado).

#### Aplicacion (`Calidad/`)
- `ComparadorDecodificaciones.cs` (`NormalizadorMensajes`, `ClasificadorExtras`, emparejado), `CalculosCalidad.cs` (`CalculadorSensibilidad`, `FusionadorDecodificaciones`, `PoliticaCarga`), `InformeCalidad.cs` (informe, huella funcional y `ComparadorInformes`), `ExportadorInforme.cs` (CSV, Markdown, HTML local es y en), `UmbralesCalidad.cs` (umbrales, casos dorados, `VerificadorUmbrales`), `BancoDePruebas.cs` (orquestador, `SelectorMaterial`), `SaludYSugerencias.cs` (`SugeridorMotor`, `MonitorSaludDecodificacion`).

#### Infraestructura (`Calidad/`)
- `EjecutorProcesos.cs` (sin shell, tiempo maximo, arbol de procesos, sin huerfanos), `InstalacionWsjtx.cs` (`ValidadorRutaMotor`, `DetectorInstalacionWsjtx`, `ParserSalidaWsjtx`), `MotorExternoWsjtx.cs` (`MotorExternoWsjtx`, `CodificadorTonosFt8Externo`), `HistorialWsjtx.cs` (`ParserHistorialWsjtx`, `ImportadorHistorialWsjtx`, `AlmacenHistorialWsjtxJson`, `AlmacenInformes`).

#### Nativo.ModosDigitales
- `Sintetico/GeneradorMaterialSintetico.cs` (`AleatorioDeterminista`, `SintetizadorFt8`, `GeneradorMaterialSintetico`); `Multiflujo/CanalDecodificacion.cs`. Los decodificadores Ft8, Ft4, Jt65, Jt9, Q65, Wspr y Ft2 implementan `IDecodificadorAutodescrito` (propiedades `Capacidad` y `MotivoCapacidad`, sin cambiar su comportamiento).

#### Benchmark (nuevo proyecto de consola)
- `src/RadioAficionado.Benchmark/Programa.cs`: ordenes `medir`, `corpus`, `importar`, `comparar`, `verificar` y `subir-umbrales`.

#### Servicio
- `Calidad/ServicioCalidad.cs` (motor, mediciones en segundo plano, ajustes, informes, WAV sueltos, casos dorados), `Calidad/ServicioSaludDecodificacion.cs` (vigilante y registro en DI), `Controllers/CalidadApiController.cs` (`/api/calidad/*`), `Resources/ClavesCalidad.cs` y 230 claves `Cal_*` mas `Nav_Calidad` y `Titulo_Calidad` en es y en, `Views/Operacion/Calidad.cshtml`, `Views/Paneles/_CalTextos.cshtml`, `wwwroot/js/calidad.js`, `wwwroot/css/calidad.css` y la entrada "Calidad" del menu.

#### Docs y datos
- `docs/specs/decodificadores.md` (spec viva), `docs/adr/ADR-017`, `docs/calidad/umbrales-calidad.json` (umbrales de la linea base) y `docs/calidad/corpus-sintetico/` (16 WAV generados con su `verdad.json`).

#### Tests nuevos
- `Dominio.Tests/Calidad`: `FormatoWavTests`. `Aplicacion.Tests/Calidad`: `ComparadorYCalculosTests`, `BancoDePruebasTests`, `InformesYUmbralesTests`. `Infraestructura.Tests/Calidad`: `HistorialWsjtxTests`, `MotorExternoTests` (con ejecutor falso y procesos reales), `SinteticoYMultiflujoTests`, `LicenciasYBenchmarkTests` (incluye la categoria `Benchmark`), `CorpusSinteticoTests`. `Servicio.Tests/Calidad`: `CalidadRecursosTests`, `ServicioCalidadTests`, `CalidadIntegracionTests` (con `ServicioSaludDecodificacionTests`). `Compartido.Tests`: `ArquitecturaDeDependenciasTests` admite `Benchmark`.

## Packet y APRS por radio (PRP `prp-packet-kiss-direwolf`, 2026-11-25)

#### Dominio (`Packet/` y `Aprs/`)
- `Packet/EnlaceTnc.cs` (`IEnlaceTnc`, `ConfiguracionTnc`, estados y causas de fallo), `CodificadorKiss.cs` (`CodificadorKiss`, `DecodificadorKiss`), `TramaAx25.cs` (`DireccionAx25`, `TramaAx25`), `ConversorAx25.cs`, `Transmision.cs` (`IControladorTransmision`, `IReservaTransmision`, `IProveedorEstacionPacket`, `EstadoMensajeAprs`, `IGestorProcesoTnc`), `ContratosAprs.cs` (`IRegistroTramas`, `IEmisorAprs`, `IInterpretePaqueteAprs`, mensajes y almacen, `IPasarelaAprsIs`), `ConfiguracionPacket.cs`, `ValidadorConfiguracionPacket.cs`.
- `Aprs/FuentePaquete.cs`, `IdentificadorAprs.cs`, `InterpreteAprs.cs`, `InterpreteAprsTipos.cs`; `PaqueteAprs` con `Fuente` opcional.

#### Aplicacion (`Packet/`)
- `ControladorTransmision.cs` (+ `ReservaTransmision`), `ConcentradorAprs.cs`, `GestorMensajesAprs.cs`, `ServiciosPasarela.cs` (`EmisorAprsRf`, `ServicioBaliza`, `ServicioDigipeater`, `ServicioIgate`), `ConstructorPaquetesAprs.cs` (+ `PresetsFrecuenciaAprs`, `LimitadorPorVentana`), `ReproductorTramas.cs`.

#### Infraestructura
- `Aprs/InterpretePaqueteAprs.cs`, `Aprs/ClienteAprsRf.cs`, `Packet/GrabadorTramas.cs` (+ `AlmacenMensajesAprsJson`); `Aprs/ClienteAprsIs.cs` ahora `IPasarelaAprsIs`.

#### SDR avanzado (PRP `prp-sdr-avanzado`, ADR-019)
- `Dominio/Sdr/`: `IFuenteIq.cs` (con `BloqueIq`), `ModoDemodulacion.cs`, `ConfiguracionCanalReceptor.cs`, `MotorSdr.cs` (`IMotorReceptores`, `ICanalReceptor`), `GrabacionSdr.cs` (`IGrabadorIq`, formatos), `ComparticionSdr.cs` (invitaciones, limites, bandas de aficion), `MemoriasPerfilesSdr.cs`, `ISalidaAudioSdr.cs`.
- `Nativo.Dsp/Sdr/`: `DisenoFir`, `FiltroDiezmadorComplejo`, `OsciladorNumerico`, `Remuestreador`, `Demoduladores` (AM, FM, banda lateral, CW) y `ProcesadoresAudioSdr` (AGC, silenciador, NR, NB, notch).
- `Nativo.Sdr/`: `MotorReceptores`, `CanalReceptorDsp`, `FuenteIqSintetica`, `FuenteIqSoapy`.
- `Nativo.Audio/SalidaAudioSdrNAudio.cs` (altavoz local del SDR).
- `Infraestructura/Sdr/`: `ConversorMuestrasIq`, `GrabadoresIq` (SigMF, WAV, audio, estimador de espacio), `GrabadorCircular`, `FuenteIqArchivo`, `FuenteIqConReintentos`, `FuentesIqFlujo` (flujo, `rtl_tcp`, proceso externo), `FuentesIqRed` (TCI, HPSDR), `AlmacenesSdr` (memorias, perfiles, correccion), `ProveedorInvitacionesSdrMinimo`, `CodecPcmu`.
- `Aplicacion/Sdr/`: `PoliticaComparticionSdr`, `ServicioComparticionSdr`, `ExploradorSdr`.
- `Servicio/Sdr/`: `ServicioSdr`, `ConfiguracionSdrServicio`; `Servicio/Controllers/SdrApiController.cs`; `Servicio/Hubs/HubSdr.cs`; `Views/Operacion/Sdr.cshtml` y `Views/Paneles/_SdrTextos.cshtml`; `wwwroot/js/sdr.js` y `wwwroot/css/sdr.css`; `Resources/ClavesSdr.cs`.
- `Web/Hubs/HubRelaySdr.cs` (con `RegistroInvitadosSdr`); `Compartido/Contratos/ContratosSdrCompartido.cs`.
- Panadapter y pagina de invitado: `Servicio/wwwroot/js/sdrPanadapter.js` (componente, copia identica en `Web/wwwroot/js/`), `Servicio/wwwroot/css/sdrPanadapter.css`, `Servicio/Views/Paneles/_SdrPanTextos.cshtml`, `Servicio/Resources/RecursoSdrPan.*` (+ `ClavesSdrPan`); `Web/Controllers/SdrController.cs`, `Web/ViewModels/InvitadoSdrViewModel.cs`, `Web/Views/Sdr/Invitado.cshtml`, `Web/wwwroot/js/sdrInvitado.js`, `Web/wwwroot/css/sdrInvitado.css`, `Web/Resources/RecursoSdrWeb.*` (+ `ClavesSdrWeb`), `Web/wwwroot/lib/signalr/`. Tests: `Servicio.Tests/Sdr/SdrPanadapterTests.cs`, `Web.Tests/Sdr/SdrInvitadoPaginaTests.cs`.
- Pruebas: Infraestructura.Tests `Sdr/` (bloques DSP, motor, grabacion, fuentes de red, comparticion, memorias, codec), Servicio.Tests `Sdr/`, Web.Tests `Servicios/RelaySdrInvitadosTests`, Escritorio.Tests `ViewModels/PanelSdrViewModelReceptoresTests`.

#### Nativo.Packet (proyecto nuevo)
- `EnlaceTncBase.cs`, `EnlaceKiss.cs` (`EnlaceKiss`, `ClienteKissTcp`, `ClienteKissSerie`), `ClienteAgw.cs` (+ `CodificadorAgw`), `EnlaceTncConmutable.cs`, `GestorProcesoDirewolf.cs` (+ `GeneradorConfiguracionDirewolf`, `FabricaProcesoDirewolf`, objeto de trabajo).

#### Servicio
- `Packet/ServicioPacket.cs`, `Packet/RepositorioConfiguracionPacket.cs` (+ `ProveedorEstacionPacket`), `Packet/ConfiguracionPacketServicio.cs`, `Controllers/PacketApiController.cs`, `Hubs/HubPacket.cs`, `Views/Operacion/Packet.cshtml`, `Views/Paneles/_PktTextos.cshtml`, `wwwroot/js/packet.js`, `wwwroot/css/packet.css`, `Resources/ClavesPacket.cs` y las claves `Pkt_*` de los `.resx` es y en.

#### Escritorio
- `ViewModels/PanelAprsViewModel.cs`: `FormatearOrigen` (variante y marca `[RF]`).

#### Datos locales
- `packet.json`, `mensajes-aprs.json`, `packet/tramas.log` (rotativo), `packet/direwolf.generado.conf` y `packet/direwolf.pid` en la carpeta de datos del Servicio. Sin base de datos nueva.

#### Docs
- `docs/specs/packet-aprs.md`, `docs/adr/ADR-018`.

#### Tests nuevos
- `Dominio.Tests/Packet` (`KissYAx25Tests`, `InterpreteAprsTests`); `Aplicacion.Tests/Packet` (`DoblesPacket`, `ControladorTransmisionTests`, `ServiciosAprsTests`, `DigipeaterEIgateTests`); `Infraestructura.Tests/Aprs/TramasReferenciaAprsTests` e `Infraestructura.Tests/Packet` (`DoblesTransporte`, `EnlacesTncTests`, `RegistroYAprsRfTests`, `GestorProcesoDirewolfTests`); `Servicio.Tests/Packet` (`PacketIntegracionTests`, `PacketRecursosTests`) y `Servicio.Tests/Interoperabilidad/ApoyoRedTests`; `Escritorio.Tests/ViewModels/PanelAprsOrigenTests`.

## Herramientas extra (PRP `prp-herramientas-extra`, ADR-021, 2026-11-25)

#### Dominio (`HerramientasExtra/`)
- `ResultadoCalculo.cs` (`ResultadoCalculo`, `ValorCalculado`, `ConstantesCalculo`), `CalculadorAntenas.cs` (dipolo, vertical, yagi, balun), `CalculadorLineaTransmision.cs` (ROE, perdidas, comparador), `CalculadorComplementario.cs` (acoplador L, bobina, radiales, horizonte, trazador de ROE), `CatalogoCables.cs`, `DespachadorCalculos.cs` (punto de entrada unico, ejemplos, exportar texto), `MemoriaRadio.cs` (+ `ValidadorMemoria`, `ClasificadorBandasAficion`), `ContratosMemorias.cs` (`ILectorMemorias`, `IEscritorMemorias`, `IRepositorioMemorias`, resultados), `HerramientasExternas.cs` (`IEjecutorHerramientaExterna`, catalogo de satelites y perfiles, `IAlmacenCalculos`).

#### Aplicacion (`HerramientasExtra/`)
- `ServicioMemorias.cs` (+ `EstadoLibretaMemorias`), `ServicioAplicarMemoria.cs`.

#### Infraestructura
- `HerramientasExtra/`: `CsvMemorias`, `FormatosMemorias` (lectores y escritores CHIRP y propio), `RepositorioMemorias`, `EjecutorHerramientaExterna`, `ServicioSatDump`, `SimuladorNec` (`GeneradorTarjetasNec`, `AdaptadorSimuladorNec`), `AjustesYAlmacenes` (ajustes, calculos guardados, catalogo de cables del usuario).
- `Persistencia/Configuraciones/MemoriaRadioConfiguracion.cs`; `ContextoRadioAficionado.MemoriasRadio` (ignorada en Postgres).
- `Infraestructura.Sqlite/Migraciones/20261125212250_AgregarMemoriasRadio`.

#### Servicio
- `HerramientasExtra/ConfiguracionHerramientasExtra.cs` (DI), `Controllers/HerramientasExtraApiController.cs`, `OperacionController` (`Memorias`, `MemoriasImprimir`, `Calculadoras`, `HerramientasExternas`), `Views/Operacion/{Calculadoras,Memorias,MemoriasImprimir,HerramientasExternas}.cshtml`, `Views/Paneles/_HxTextos.cshtml`, `wwwroot/js/{hxComun,calculadoras,memorias,memoriasImprimir,herramientasExternas}.js`, `wwwroot/css/herramientasExtra.css`, `Resources/RecursoHerramientasExtra.{cs,es.resx,en.resx}` (clave `HX_*` y `ClavesHerramientasExtra`).

#### Web
- `Controllers/CalculadorasApiController.cs` (`/api/calculadoras`), `UtilidadesController.Calculadoras`, `Views/Utilidades/Calculadoras.cshtml`, `Resources/RecursoCalculadorasWeb.{cs,es.resx,en.resx}`, copia de `wwwroot/js/{hxComun,calculadoras}.js` y `wwwroot/css/herramientasExtra.css` (identicos a los del Servicio, con test).

#### Datos locales
- `herramientas-extra.json` (rutas y licencias de SatDump y NEC), `calculos-guardados.json`, `cables-usuario.json` (opcional), `satdump/AAAAMMDD-HHMMSS-satelite/` (salidas) en la carpeta de datos del Servicio. Tabla SQLite `MemoriasRadio`.

#### Docs
- `docs/specs/herramientas-extra.md`, `docs/adr/ADR-021`.

#### Tests nuevos
- `Dominio.Tests/HerramientasExtra` (`CalculadoresAntenaTests`, `CalculadoresLineaTests`, `MemoriaYDespachadorTests`); `Aplicacion.Tests/HerramientasExtra/ServicioMemoriasTests`; `Infraestructura.Tests/HerramientasExtra` (`FormatosMemoriasTests`, `PersistenciaMemoriasTests`, `HerramientasExternasTests`); `Servicio.Tests/HerramientasExtra` (`HerramientasExtraRecursosTests`, `HerramientasExtraIntegracionTests`); `Web.Tests/HerramientasExtra/CalculadorasWebTests`.

### Correo de radio (Winlink) — PRP `prp-winlink` (2026-11-25)

- `Dominio/Correo/`: `ModeloCorreo.cs` (carpetas, estados, mensaje, adjunto, sesion, plantilla, contacto), `ContratosCorreo.cs` (`IRepositorioCorreo`, `IPasarelaCorreo`, `ICodecMensajeB2f`, `IEstimadorEnvio`, `IEncoladorCorreo`, `IProtectorDatosLocales`, `IFuenteBackup`, `ConfiguracionCorreo`).
- `Aplicacion/Correo/`: `ServicioBuzon` (+ `PlantillasDeFabrica`, `ErrorCorreoException`), `ServicioSesionCorreo` (+ interfaces de verificador, proveedor de pasarela y control de transportes de radio), `EstimadorYPlanificador` (`EstimadorEnvio`, `PlanificadorSesiones`, `EncoladorCorreo`), `InformeDiagnosticoCorreo`.
- `Infraestructura/Correo/`: `CodecMensajeB2f`, `CifradorBuzon`, `PasarelaPat` (+ `CausasCorreo`), `EjecutorProceso` (`IEjecutorProceso`, `EjecutorProcesoExterno`), `VerificadorEjecutable`, `CarpetaPrivada`, `ServidorB2fSimulado` (+ `PasarelaSimulada`), `FuenteBackupCorreo`; `Persistencia/` (`ContextoCorreoRadio`, filas, `InterceptorDurabilidadSqlite`, `RepositorioCorreo`); `Seguridad/ProtectorDatosLocales`.
- `Infraestructura.Sqlite/`: `ConfiguracionCorreoSqlite` (registro y fabrica de diseno), `MigracionesCorreo/` (`InicialCorreo`).
- `Servicio/Correo/`: `ConfiguracionCorreoServicio` (repositorio `correo.json`, adaptadores, `InicializadorCorreo`, `ServicioSesionesProgramadas`, `ArranqueCorreo`, `AgregarCorreoServicio`), `PuenteProgresoCorreo`; `Controllers/CorreoApiController` y `CorreoController`; `Hubs/HubCorreo`; `Views/Correo/Index.cshtml` y `Views/Paneles/_CorTextos.cshtml`; `wwwroot/js/correo.js`, `wwwroot/css/correo.css`; `Resources/RecursoCorreo(.es|.en).resx`, `RecursoCorreo.cs`, `ClavesCorreo.cs`.
- Datos del usuario en `%APPDATA%/RadioAficionado/`: `correo.json` (ajustes y huella confirmada), `correo/correo.db`, `correo/seguridad/clave-local.bin`, `correo/sesiones/` (solo durante una sesion). **Web publica: nada.**
- Tests: `Infraestructura.Tests/Correo/`, `Aplicacion.Tests/Correo/`, `Servicio.Tests/Correo/`, `Web.Tests/Correo/`.

### Emergencias (EmComm) — PRP `prp-emergencias` (2026-11-26)

- `Dominio/Emergencias/`: `ModeloEmergencias.cs` (tipos de campo, estados, formulario como datos, mensaje, sesion, check-in, trafico, entrega, dispositivo, configuracion), `ContratosEmergencias.cs` (`ICanalDeEnvio`, `IRepositorioEmergencias`, `IControlTareasSecundarias`, `IRegistradorContactoEmergencia`).
- `Aplicacion/Emergencias/`: `ValidadorDefinicionesFormulario.cs` (+ `ValidadorMensajeEmergencia`, `ErrorEmergenciasException`), `FormulariosDeFabrica`, `ServicioFormularios` (+ `IConfiguracionEmergencias`), `ServicioMensajesEmergencia` (+ `SobreIntercambioEmergencias`), `ColaMensajes`, `ServicioRedEmergencia`, `GeneradorLecturaVoz`, `CanalesYModo.cs` (`CanalWinlink`, `CanalAprs`, `IPuenteAprsEmergencias`, `ServicioModoEmergencia`, `ServicioRetencion`, `RecepcionDesdeCorreo`).
- `Infraestructura/Emergencias/`: `Persistencia/` (`ContextoEmergencias`, `RepositorioEmergencias`, `CifradorEmergencias`), `Intercambio.cs` (`PaqueteEmergencias`, `ExportadorEmergencias`, `ImportadorPaquete`), `CanalesManualesYAcceso.cs` (canales manuales, `FuenteBackupEmergencias`, `GestorPinDispositivos`).
- `Infraestructura.Sqlite/`: `ConfiguracionEmergenciasSqlite` (registro y fabrica de diseno), `MigracionesEmergencias/` (`InicialEmergencias`).
- `Servicio/Emergencias/`: `ConfiguracionEmergenciasServicio.cs` (repositorio `emergencias.json`, `ControlTareasSecundarias`, `PuenteAprsEmergencias`, `RegistradorContactoEmergencia`, `InicializadorEmergencias`, `ServicioReenvioEmergencias`), `ConfiguracionEmergenciasDi.cs` (`AgregarEmergenciasServicio`), `AccesoEmergenciasMiddleware.cs`; `Controllers/EmergenciasApiController.cs` y `EmergenciasController.cs`; `Hubs/HubEmergencias.cs`; `Views/Emergencias/Index.cshtml` y `Views/Paneles/_EmgTextos.cshtml`; `Resources/RecursoEmergencias.{es,en}.resx`, `RecursoEmergencias.cs`, `ClavesEmergencias.cs`; `wwwroot/js/emergencias.js` y `wwwroot/css/emergencias.css`.
- Datos del usuario en `%APPDATA%/RadioAficionado/`: `emergencias.json` (ajustes, sin PIN ni claves) y `emergencias/emergencias.db` (la clave de cifrado es la de `correo/seguridad/`).
- Tests: `Aplicacion.Tests/Emergencias/`, `Infraestructura.Tests/Emergencias/`, `Servicio.Tests/Emergencias/`, `Web.Tests/Emergencias/`.

### Modo demo y sesiones — PRP `prp-modo-demo-grabacion` (2026-11-26)

- `Dominio/Demo/`: `ModelosDemo.cs` (modo, escenario, dificultad, medidores, fallos, evento y manifiesto de sesion), `ContratosDemo.cs` (`IServicioModoDemo`, `IParticipanteModoDemo`, `IGeneradorSenalSintetica`, `IGrabadorSesion`, `IRepositorioSesiones`), `InventarioSalidasMundoReal.cs`.
- `Aplicacion/Demo/`: `MotorEscenarioDemo.cs` (+ `GeneradorAleatorioDemo`, `CatalogoEscenariosDemo`), `ReaccionEstacionVirtual.cs`, `ValidacionSesion.cs` (`ValidadorSesion`, `MigradorSesion`, `IContenidoSesion`, `LimitesSesion`), `AnonimizadorYTiempoSesion.cs` (`AnonimizadorSesion`, `ProveedorTiempoSesion`), `UtilidadesSesion.cs`, `ClaveKiosco.cs`.
- `Infraestructura/Demo/`: `ControlRigSimulado.cs` (+ `DecoradorMedidoresDemo`), `PipelineAudioSimulado.cs`, `RepositorioQsoDemo.cs`, `GrabadorSesionEnDisco.cs` (+ `BufferCircularSesion`), `ContenedorRasesion.cs` (`ContenidoZipSesion`, `ContenidoCarpetaSesion`, `EmpaquetadorRasesion`), `RepositorioSesionesEnDisco.cs`, `ReproductorSesion.cs`, `ExportadorSesion.cs` (+ `ExtractorAudioSesion`), `ReprocesadorSesion.cs`.
- `Nativo.ModosDigitales/Sintetico/GeneradorSenalSintetica.cs`.
- `Servicio/Demo/`: `ServicioModoDemo.cs` (+ `EstadoModoDemo`, `ParticipanteSdrDemo`, `ParticipantePacketDemo`), `ConmutadoresDemo.cs` (`PipelineAudioConmutable`, `RepositorioQsoConmutable`), `ServicioSesiones.cs`, `ServicioKiosco.cs`, `ConfiguracionModoDemoServicio.cs` (`AgregarModoDemo`, `FiltroModoDemo`, `ArranqueModoDemo`); `Controllers/DemoApiController.cs`; `Views/Operacion/Demo.cshtml`, `Views/Paneles/_DemoTextos.cshtml`, `Views/Shared/_AvisoSimulacion.cshtml`; `Resources/RecursoDemo.{es,en}.resx`, `RecursoDemo.cs`; `wwwroot/js/demo.js` y `demoAviso.js`; `wwwroot/css/demo.css`.
- Datos del usuario en `%APPDATA%/RadioAficionado/`: `sesiones/` (archivos `.rasesion` y carpetas `*.trabajo` sin cerrar) y `demo-kiosco.clave` (solo la huella con sal). Ajustes: `Demo:CarpetaSesiones`, `Demo:UsarAudioSintetico`, `Demo:CuotaSesionesMb`.
- Docs: `docs/specs/modo-demo-sesiones.md`, `docs/adr/ADR-024`, `docs/referencia/formato-rasesion.md`.
- Tests: `Aplicacion.Tests/Demo/`, `Infraestructura.Tests/Demo/`, `Servicio.Tests/Demo/`.

## Estacion compartida (PRP `prp-estacion-compartida-roles`, ADR-025 y ADR-026, 2026-11-26)
- `Dominio/EstacionCompartida/` (espacio `Dominio.Estaciones`): `RolesYPermisos.cs`, `LimitesOperador.cs`, `EntidadesEstacion.cs`, `CalculadorLimitesEfectivos.cs`, `RegistroActividad.cs`, `Contratos.cs`, `IRepositorioEstacionCompartida.cs`.
- `Aplicacion/EstacionCompartida/` (espacio `Aplicacion.Estaciones`): `ServicioEstacionCompartida.cs`, `ServicioReservas.cs`, `ServicioRegistroActividad.cs`, `RepositorioEstacionMemoria.cs`, `ContratosAplicacion.cs`.
- `Infraestructura/EstacionCompartida/`: `GeneradorQr.cs`, `LibroEstacion.cs`, `ProveedorInvitacionesSdrEstacion.cs`.
- `Servicio/EstacionCompartida/`: `PoliticaEstacionLocal.cs`, `ArbitroTurnosEstacion.cs`, `ContadoresCuotaEstacion.cs`, `GuardiaTerceros.cs`, `ServiciosEstacionServicio.cs`, `ConfiguracionEstacionServicio.cs`, `AlmacenInvitacionesServicio.cs`; `Servicio/Remoto/GestorParesWebRtc.cs`; `Controllers/EstacionCompartidaApiController.cs`, `Controllers/EstacionLocalController.cs`, `Views/EstacionLocal/`, `wwwroot/js/estacionLocal.js`, `wwwroot/css/estacionLocal.css`.
- `Web/`: `Data/ConfiguracionEstacionCompartidaEf.cs`, `Servicios/RepositorioEstacionCompartidaEf.cs`, `Servicios/RegistroEstacionesConectadas.cs`, `Servicios/NotificadorEstacionHub.cs`, `Servicios/ServicioMantenimientoEstacion.cs`, `Controllers/EstacionCompartidaController.cs`, `ViewModels/EstacionCompartidaViewModels.cs`, `ViewModels/TextosEstacion.cs`, `Views/EstacionCompartida/`, `wwwroot/js/estacionInvitado.js`, `estacionPropietario.js`, `wwwroot/css/estacionCompartida.css`, migracion `AgregarEstacionCompartida`.
- Datos del usuario en `%APPDATA%/RadioAficionado/`: `estacion-compartida.json` (firmado) y `.clave`, `contadores-estacion.json`, `eventos-estacion-pendientes.jsonl`, `invitaciones-estacion-local.json`.
- Tests: `Dominio.Tests/EstacionCompartida/`, `Aplicacion.Tests/EstacionCompartida/`, `Infraestructura.Tests/EstacionCompartida/`, `Servicio.Tests/EstacionCompartida/`, `Web.Tests/EstacionCompartida/`.

## Servicios en linea (PRP `prp-servicios-en-linea`)

- `Dominio/ServiciosLinea/`: `ContratosBase.cs` (fuentes, `RespuestaFuente<T>`, `CatalogoFuentes`, `NombresBanda`, `IPuertaDeSalida`, `ICopiaLocal<T>`), `Configuracion.cs` (`AjustesServiciosLinea`), `Indicativos.cs`, `CalendarioYSpots.cs`, `Premios.cs` (referencias, validador, `ExtractorPrefijoWpx`, definiciones, progreso, `IMotorPremios`), `Notificaciones.cs`.
- `Aplicacion/ServiciosLinea/`: `BaseServiciosExternos.cs` (sanitizador, limitador, circuito, estado, puerta), `EjecutorFuente.cs`, `ConsultaIndicativos.cs` (consulta, autocompletado, credenciales, historial), `EnriquecimientoLogbook.cs`, `CalendarioConcursos.cs`, `SpotsUnificados.cs`, `MotorPremios.cs`, `Notificaciones.cs` (alertas, entrega push, filtros guardados), `PaqueteSinConexion.cs`.
- `Infraestructura/ServiciosLinea/`: `AlmacenesJson.cs`, `ClientesIndicativos.cs` (QRZ y HamQTH), `ClientesCalendarioYSpots.cs`, `PushYWebhook.cs`, `PremiosYAdif.cs`, `RegistroServiciosLinea.cs`, `Datos/premios.json` (recurso incrustado).
- `Servicio/`: `Controllers/ServiciosLineaApiController.cs`, `ServiciosLinea/ServiciosLineaServicio.cs` (segundo plano y registro), `Views/Operacion/ServiciosLinea.cshtml`, `wwwroot/js/serviciosLinea.js`, `wwwroot/css/serviciosLinea.css`, `Resources/RecursoServiciosLinea.es.resx` y `.en.resx`, `Resources/ClavesServiciosLinea.cs`.
- Datos del usuario en `%LOCALAPPDATA%/RadioAficionado/servicios-linea/`: `servicios-en-linea.json`, `cache-indicativos.json`, `calendario.json`, `favoritos-concursos.json`, `spots.json`, `reglas-alertas.json`, `filtros-guardados.json`, `paquete-sin-conexion.json`, `referencias-premio.json`, y opcionales `premios.json` e `iota.json`. Las credenciales van al almacen cifrado existente.
- Tests: `Dominio.Tests/ServiciosLinea/`, `Aplicacion.Tests/ServiciosLinea/`, `Infraestructura.Tests/ServiciosLinea/`, `Servicio.Tests/ServiciosLinea/`.

## Accesibilidad (PRP `prp-plataforma-accesibilidad`, parcial, ADR-029, 2026-11-26)
- `Compartido/Accesibilidad/`: `AuditorAccesibilidad.cs` (Razor y CSS), `AuditorAccesibilidadAxaml.cs`, `HallazgoAccesibilidad.cs`, `LimitadorAnuncios.cs`, `NormalizadorAtajo.cs`, `GestorAtajos.cs`, `PreferenciasAccesibilidad.cs`, `PerfilConsumo.cs`, `DescriptorEstado.cs`.
- `Servicio/`: `Accesibilidad/ServicioPreferenciasAccesibilidad.cs`, `Controllers/AccesibilidadApiController.cs`, `Controllers/AccesibilidadController.cs`, `Views/Accesibilidad/Index.cshtml`, `wwwroot/js/accesibilidad.js` y `accesibilidadPagina.js`, `wwwroot/css/accesibilidad.css`, `Resources/RecursoAccesibilidad.*` (es y en).
- `Web/`: `Resources/RecursoAccesibilidadWeb.*`, `wwwroot/css/accesibilidad.css` (salto al contenido).
- Datos del usuario en `%APPDATA%/RadioAficionado/`: `accesibilidad.json` (anuncios, voz, bajo consumo, esquemas de atajos).
- Tests: `Compartido.Tests/Accesibilidad/` (auditores, escaneos de vistas, CSS y AXAML reales, limitador, atajos, preferencias, contraste por tema), `Servicio.Tests/Accesibilidad/` (API, recursos, integracion con HTML renderizado).

### Confirmaciones: estado en la Web (PRP `prp-confirmaciones-qso`, Fase 7, 2026-11-26)
- `Dominio/Confirmaciones/SincronizacionConfirmaciones.cs` (contratos y puertas), `Dominio/Configuracion/SincronizacionWebConfirmaciones.cs` (ajustes), `RegistroConfirmacion.CrearDesdeFotoRemota` y `AplicarFotoRemota`.
- `Infraestructura/Confirmaciones/`: `SincronizadorConfirmaciones.cs` (incluye `EstadoSincronizacionConfirmaciones`) y `PuertaConfirmacionesWebHttp.cs`.
- `Servicio/Controllers/SincronizacionWebConfirmacionesApiController.cs`.
- `Web/Api/ConfirmacionesWebApiController.cs`, `Web/ViewComponents/EstadoConfirmacionesViewComponent.cs`, `Web/Views/Shared/Components/EstadoConfirmaciones/Default.cshtml`, `Web/Resources/RecursoConfirmacionesWeb.*`.
- Documentacion: `docs/adr/ADR-030-*`, `docs/migraciones/postgres-confirmaciones-web.md`.
- Tests: `Infraestructura.Tests/Confirmaciones/SincronizadorConfirmacionesTests.cs`, `Dominio.Tests/Confirmaciones/FotoRemotaConfirmacionTests.cs`, `Web.Tests/Api/ConfirmacionesWebApiControllerTests.cs`, `Servicio.Tests/Controllers/SincronizacionWebConfirmacionesApiControllerTests.cs`.

## Plataforma (PRP `prp-plataforma-accesibilidad`, Fases 0 a 4 y 7 a 9, ADR-032 a ADR-034, 2026-11-26)

- `Compartido/Plataforma/`: `CifradorFrasePaso.cs`, `ManifiestoPaquete.cs`, `PoliticaRetencionCopias.cs`, `SaneadorDiagnostico.cs`, `ActualizacionesFirma.cs` (manifiesto, `FirmadorManifiesto`, `VerificadorFirmaActualizacion`), `PermisosYManifiestos.cs` (`PermisosLocales`, `PoliticaPermisosApi`, `ManifiestoExtension`, `FirmaWebhook`), `SesionLocal.cs`.
- `Dominio/Plataforma/ContratosPlataforma.cs`: interfaces y registros (`IServicioPaquetes`, `IRestauradorBackup`, `IAlmacenCredencialesLocales`, `IRegistroAuditoriaConfig`, `IServicioDiagnostico`, `IGestorExtensiones`, `IServicioActualizaciones`, `IFuenteActualizaciones`, `IServicioTelemetria`, `IDestinoTelemetria`, `IEmisorWebhooks`).
- `Infraestructura/Plataforma/`: `AjustesYAuditoria.cs` (`FicheroJson`, `ServicioAjustesPlataforma`, `RegistroAuditoriaConfig`), `AlmacenCredencialesLocales.cs`, `ServicioPaquetes.cs`, `PlanificadorBackups.cs`, `CarpetaDatos.cs`, `GestorExtensiones.cs`, `ServicioDiagnostico.cs`, `ServicioActualizaciones.cs` (con `FuenteActualizacionesAjustes`), `ServicioTelemetria.cs` (con `DestinoTelemetriaHttp`), `EmisorWebhooks.cs` (con `ValidadorDestinoWebhook`); `Infraestructura/Backup/ServicioBackupRestauracion.cs` (parte de `ServicioBackup`).
- `Servicio/Plataforma/`: `CredencialLocalMiddleware.cs`, `GeneradorOpenApi.cs`, `ServiciosPlataformaEnSegundoPlano.cs` (planificador de copias, eventos de webhooks y sesion local), `ConfiguracionPlataformaServicio.cs`; `Servicio/Controllers/PlataformaApiController.cs`, `PlataformaServiciosApiController.cs`, `DocumentacionApiController.cs`, `PlataformaController.cs`; `Servicio/Views/Plataforma/Index.cshtml`, `wwwroot/js/plataforma.js`, `wwwroot/documentacion-api/` (visor local), `Resources/RecursoPlataforma.*`.
- `RadioAficionado.Cli/` (`radioaficionado-cli`): `AplicacionCli.cs`, `TextosCli.cs`, `Program.cs`.
- Datos en la carpeta del usuario: `plataforma.json`, `credenciales-locales.json`, `sesion-local.token`, `auditoria-config.jsonl`, `extensiones/<id>/`, `extensiones-estado.json`, `telemetria/`, `webhooks.json`, `ubicacion-datos.json`, `copias.lock`, `importaciones-previas/`; en cada copia `manifiesto-copia.json`; junto a la aplicacion `versiones/` y `actual.json`.
- Documentacion: `docs/adr/ADR-032-*`, `ADR-033-*`, `ADR-034-*`, `docs/specs/plataforma.md`, `docs/guias/cli.md`, `extensiones.md`, `actualizador-publicacion.md`, `docs/api/sin-documentar-baseline.txt`.
- Tests: `Infraestructura.Tests/Plataforma/` (compartido, paquetes, copias y credenciales, extensiones y diagnostico, actualizaciones, telemetria y webhooks), `Servicio.Tests/Plataforma/` (middleware, integracion, documentacion y recursos), `Cli.Tests/AplicacionCliTests.cs`.


## Pruebas con hardware real (PRP `prp-pruebas-hardware-real`, ADR-020, 2026-11-26)

- `tools/RadioAficionado.PruebasHardware/` (`ra-pruebas`): `Program.cs`; `Modelo/` (`Modelo.cs` resultados y definiciones, `CatalogoPruebas.cs`); `Seguridad/` (`FiltroSecretos.cs`, `Transmision.cs` con `ISalidaPtt`, `CoordinadorPttDePrueba`, `GuardiaTransmision` y `PermisoTransmision`); `Entorno/VerificadorEntorno.cs`; `Medicion/` (`Latencia.cs`, `AnalizadorCaptura.cs`); `Pruebas/` (`Contexto.cs`, `Ejecutores.cs`, `PruebasRigYPtt.cs`, `PruebasSdrMovilTnc.cs`, `MotorPruebas.cs` con `PruebaLarga`); `Simulacion/` (`SimuladorRig.cs`, `SimuladorSdr.cs` con grabador y reproductor, `Tnc.cs`, `EntornoSimulado.cs`); `Dispositivos/DispositivosReales.cs`; `Informe/` (`Resumen.cs`, `Informes.cs`, `FichaYSupuestos.cs`); `Cli/` (`AplicacionPruebas.cs`, `Argumentos.cs`, `Infraestructura.cs` con `IReloj`, `Traductor.cs`).
- `tests/RadioAficionado.Hardware.Tests/`: `Apoyo.cs` (`FactHardwareAttribute`, `Fabrica`), `BaseTests.cs`, `TransmisionTests.cs`, `MedicionYSimuladoresTests.cs`, `InformeYRegistroTests.cs`, `EntornoYMotorTests.cs`, `AplicacionYHardwareTests.cs`, `AssemblyInfo.cs` (sin paralelismo).
- `scripts/pruebas-hardware/`: `entorno`, `android-emulador`, `web-local`, `datos-movil` (`.ps1` y `.sh`).
- `docs/guias/`: `pruebas-hardware.md`, `radio-real.md`, `transmision-carga-artificial.md`, `sdr-real.md`, `emulador-android.md`, `simulador-ios.md`, `extremo-a-extremo.md`, `listas-de-comprobacion.md`, `estado-entorno.md`.
- `pruebas-hardware/resultados/` (ignorada por git salvo `LEEME.md`): sesiones, informes, capturas e historial de latencias.
- Documentacion: `docs/adr/ADR-020-*`, `docs/specs/pruebas-hardware.md`.

## Web: demostracion y operacion de solo lectura (2026-11-26)

- `src/RadioAficionado.Web/Servicios/Demo/` — `ProveedorDatosDemoWeb` (datos demo deterministas), `ServicioDatosWeb` (regla anonimo=demo / sesion=propios) y `ConsultaQsosEnMemoria`.
- `Controllers/OperacionController.cs`, `ViewModels/OperacionViewModel.cs`, `Views/Operacion/Index.cshtml`, `Views/Shared/_BannerDemo.cshtml`.
- `wwwroot/js/operacionDemo.js`, `wwwroot/css/demo.css`, `Resources/RecursoDemoWeb.*`.
- `tests/RadioAficionado.Web.Tests/Demo/`. Analisis: `docs/analisis/paridad-web-app.md`.

### Escritorio: paneles que consumen la API local del Servicio (2026-11-26)
- `Escritorio/ServicioLocal/ClienteApiLocal.cs` (`IClienteApiLocal`, `ResultadoApi`, `JsonLector`); `ViewModels/{TextosPaneles,PanelServicioBase,PanelHerramientasViewModel,PanelEmergenciasViewModel,PanelServiciosLineaViewModel,PanelCorreoViewModel,PanelEstacionCompartidaViewModel,PanelesServicioViewModel}.cs`; `Vistas/Panel{Herramientas,Emergencias,ServiciosLinea,Correo,EstacionCompartida}.axaml(.cs)`; pestanas anadidas en `VentanaPrincipal.axaml`.
- Tests: `Escritorio.Tests/ViewModels/PanelesServicioTests.cs`.
- Paneles ampliados (2026-11-26): `Escritorio/ServicioLocal/AccesoFicheros.cs` (`IAccesoFicheros`); `ViewModels/{AyudasPanelesServicio,PanelSdrServicioViewModel,PanelEmergenciasFormulariosViewModel,PanelEmergenciasRedViewModel,PanelCorreoRedactarViewModel,PanelMemoriasViewModel}.cs`; `Vistas/Panel{SdrServicio,EmergenciasFormularios,EmergenciasRed,CorreoRedactar,Memorias}.axaml(.cs)`; cinco pestanas mas en `VentanaPrincipal.axaml`. Tests: `Escritorio.Tests/ViewModels/PanelesServicioAmpliadosTests.cs`.

### Movil: pestana "Mas" (2026-11-26)
- `Mobile/Remoto/{ApiMovil,EstacionMovil,EmergenciasMovil,ProtectorDatosMovil,ServiciosLineaMovil,TextosMasMovil}.cs` (cliente de la API movil, invitaciones, formularios y cola de emergencias, spots y calendario, textos nuevos); `Mobile/ViewModels/{MasMobile,PanelEstacionMobile,PanelEmergenciasMobile,PanelServiciosLineaMobile,ConsultaRapidaMobile}ViewModel.cs`; `Mobile/Vistas/{MasMobile,PanelEstacionMobile,PanelEmergenciasMobile,PanelServiciosLineaMobile,ConsultaRapidaMobile}.axaml(.cs)`; octava pestana en `VentanaPrincipalMobile.axaml`.
- Tests: `Mobile.Tests/Remoto/MasMovilRemotoTests.cs`, `ViewModels/{MasViewModelsTests,VistasMasTests}.cs`.

- **Rediseno de marca ETER del Servicio (2026-11-26):** `Servicio/wwwroot/css/marca.css` y `diseno.css` (se cargan con `Views/Shared/_LayoutApp.cshtml`; diseno.css la ultima), `Views/Shared/_Isotipo.cshtml`, `wwwroot/img/` (logo, insignia, isotipo, iconos), `wwwroot/lib/fonts/` (Oswald e Inter OFL), `wwwroot/favicon.svg|ico`; claves `Marca_*` en `RecursoCompartido.es|en.resx`; tests `Servicio.Tests/Apariencia/DisenoMarcaServicioTests.cs` y `MigracionPaginasServicioTests.cs` (migracion pagina a pagina: utilidades `ra-*` en diseno.css, radios por token, vistas sin estilos en linea con color ni `on*=`).
- **Pulido de paginas de la Web (2026-11-27):** `Web/wwwroot/css/paginas.css` (componentes por pagina, tras `diseno.css`), `Web/Views/Shared/_MarcaAuth.cshtml`, `Shared/NoEncontrado.cshtml`, portada ampliada en `Views/Inicio/Index.cshtml` (incluye Acerca de y novedades), claves `Pul_*`/`Acerca_*` en `RecursoWeb.es|en.resx`; tests `Web.Tests/Diseno/PulidoPaginasTests.cs`.
- **Pulido fase 2 de la Web (2026-11-27):** `Web/Views/Inicio/Acerca.cshtml` (+ accion `InicioController.Acerca`, ruta `/Inicio/Acerca`), clases de Control remoto, mapas, foro, perfil y estados en `paginas.css`, claves `Aca2_*` y `Pul_Disp_*`/`Pul_Est_*`/`Pul_Privacidad_*` en `RecursoWeb.es|en.resx`; tests `Web.Tests/Diseno/PulidoPaginasFase2Tests.cs`.

## Web publica: seguridad HTTP, cuenta, API movil y paridad (2026-11-26 y 2026-11-27)

- **Seguridad HTTP:** `Compartido/Seguridad/PoliticaCabecerasSeguridad.cs` y `ArchivoSecreto.cs`; `Web/Middleware/{CabecerasSeguridadMiddleware,ProxiesReenviados,RateLimitingMiddleware}.cs`; `Servicio/Seguridad/CabecerasSeguridadMiddleware.cs`; `Web/Hubs/ComprobadorOrigenHub.cs`; `Web/Autenticacion/PoliticaPropietarioDelSitio.cs` (politica `PropietarioDelSitio`). ADR-037, ADR-041, ADR-042. Tests: `Servicio.Tests/Seguridad/CabecerasSeguridadMiddlewareTests.cs`, `Compartido.Tests/Seguridad/ArchivoSecretoTests.cs`, `Web.Tests/Api/QsoApiAutorizacionTests.cs`, `Web.Tests/Cuenta/SeguridadMediumAuditoriaTests.cs`.
- **Cuenta:** `Web/Controllers/CuentaController.cs` (cambiar contrasena, verificar correo, restablecer), `Web/Servicios/Mensajeria/` (`IEnviadorCorreo`, `EnviadorCorreoSmtp`, `EnviadorCorreoRegistro`, `SelectorEnviadorCorreo`, `LimitadorEnviosCorreo`, `EjecutorSegundoPlano`, `ServicioCorreosCuenta`, `OpcionesCorreo`); tests `Web.Tests/Cuenta/`.
- **Datos con demostracion (ADR-039):** `Web/Servicios/Demo/` (`ProveedorDatosDemoWeb`, `ServicioDatosWeb`, `ConsultaQsosEnMemoria`), `Web/Servicios/Paridad/` (`ConstructorResumenDxccWeb`, `AnalizadorRitmoContestWeb`, `CalendarioConcursosWeb`, `ServicioActivacionesWeb`, `ServicioSatelitesWeb`, `ServicioRosterWeb`, `AgregarParidadWeb`), controladores `Operacion`, `Dxcc`, `Satelites`, `Contest`, `Activaciones`, `Roster` (base `ControladorParidadBase`); tests `Web.Tests/Demo/`, `Web.Tests/Paridad/`.
- **API movil de la Web:** `Web/Controllers/{MovilAutenticacionController,DispositivosMovilController,EstacionMovilController,EmergenciasMovilController,ServiciosMovilController}.cs`, `Web/Servicios/Movil/` (`CacheEstadoEstacion`, `EmisorOrdenesEstacionMovil`, `ServicioDispositivosMovil`, `ConfiguracionDataProtectionWeb`); tests `Web.Tests/Movil/`.
- **SDR de invitado:** `Web/Controllers/SdrController.cs`, `Views/Sdr/Invitado.cshtml`, `wwwroot/js/{sdrInvitado,sdrPanadapter}.js`, `wwwroot/css/{sdrInvitado,sdrPanadapter}.css`, `wwwroot/lib/signalr/`; `Servicio/wwwroot/js/sdrPanadapter.js` (copia identica); tests `Web.Tests/Sdr/SdrInvitadoPaginaTests.cs`, `Servicio.Tests/Sdr/SdrPanadapterTests.cs`.
- **PTT:** `Dominio` (`ICoordinadorPtt.PttConcedido`, `ConcesionPtt`), `Servicio/ControlRig/CoordinadorPtt.cs` (liberacion pendiente), `Servicio/EstacionCompartida/GuardiaTerceros.cs`; ADR-038; tests `Servicio.Tests/ControlRig/{LiberacionGarantizadaPttTests,RegresionesAuditoriaCodigoPttTests}.cs`.
- **DXCC:** `Dominio/Dxcc/CatalogoDxcc.cs` renumerado con ADIF 3.1.4 (ADR-040).
- **Migraciones Postgres aplicadas el 2026-11-26:** `Infraestructura.Postgres/Migraciones/` (`20261124195536_LineaBaseContextoRadioAficionado`, `20261124195815_FechasATimestamptz`), `Web/Migrations/` (`20261125112548_AgregarDispositivosMovil`, `20261126002958_AgregarEstacionCompartida`), scripts en `docs/migraciones/`. Ver `SCHEMA.md`.
- **Auditorias:** `docs/auditoria/seguridad-2026-11-26.md` y `docs/auditoria/codigo-2026-11-26.md`; analisis de paridad en `docs/analisis/paridad-web-app.md`.
- **Formularios de emergencia del movil (2026-11-27):** `Mobile/Remoto/EmergenciasMovil.cs` envuelve `Aplicacion/Emergencias/FormulariosDeFabrica` (sin definiciones propias); test de alineacion `Mobile.Tests/Remoto/AlineacionFormulariosEmergenciaTests.cs`.
- **Buzon de emergencias del movil (ADR-043, 2026-11-27):** `Dominio/Movil/MensajeEmergenciaMovil.cs` y `IRepositorioBuzonEmergenciasMovil.cs`; Web: `Servicios/Movil/ServicioBuzonEmergenciasMovil.cs` y `RepositorioBuzonEmergenciasMovilEf.cs`, `Controllers/EmergenciasMovilController.cs`, `Hubs/HubTunelServicio` (`ReportarEmergenciaMovilRecibida`) e `IClienteHubTunel` (`RecibirEmergenciaMovil`), `Migrations/20261127154005_AgregarBuzonEmergenciasMovil.cs` (NO aplicada); `Compartido/Contratos/EmergenciaMovilTunelDtos.cs`; Servicio: `Emergencias/RecepcionEmergenciasMovil.cs`; docs: `docs/adr/ADR-043-*.md`, `docs/migraciones/postgres-buzon-emergencias-movil.{md,sql}`; tests: `Web.Tests/Movil/BuzonEmergenciasMovil*Tests.cs`, `Servicio.Tests/Emergencias/RecepcionEmergenciasMovilTests.cs`.

### Cierre tecnico de Servicio y Escritorio (2026-11-27)
- `Compartido/Procesos/ObjetoTrabajoProcesos.cs`: objeto de trabajo de Windows (matar hijos con el padre) con degradacion; `Compartido/Plataforma/RaizDatos.cs`: carpeta de datos redirigible.
- `Infraestructura/Plataforma/ModoPortable.cs`: modo portable y decision de carpeta de datos del arranque.
- `Servicio/Sdr/ServicioSdr.cs`: `SdrException.CodigoMensaje` y `CodigosSdr` (codigos `sdr_*`).
- `Escritorio/ServicioLocal/EscuchaEventosHub.cs`: escucha de eventos de hubs; `Escritorio/ViewModels/OpcionesRefrescoPaneles.cs`: intervalo de refresco compartido; refresco automatico en `PanelServicioBase`.

## Anadidos al cierre de la sesion 2026-11-27 (faltaban en el mapa)

- `src/RadioAficionado.Compartido/Temas/ColoresMarca.cs` — colores de marca ETER (marino, dorado, crema) emitidos como `--marca-*` por tema; derivados de tokens en alto contraste y sala nocturna.
- `src/RadioAficionado.Web/Hubs/FiltroLimiteInvocacionesHub.cs` — `IHubFilter` con ventana deslizante por conexion (120 invocaciones en 10 s, configurable en `Hubs:LimiteInvocaciones`).
- `docs/auditoria/{seguridad-2026-11-26,codigo-2026-11-26,revision-2026-11-27}.md` — auditorias de la jornada. `docs/guias/` — 21 guias (6 nuevas: usuario web, administrador, movil, emergencias, SDR, seguridad operativa). `COMMITS-PROPUESTOS.md` y `PENDIENTES-RESUMEN.md` en la raiz.

## Anadido 2026-12-01 (Nativo.ModosDigitales y Nativo.Packet)
- `Ft8Gestionado/`: `DecodificadorFt8Gestionado`, `Ldpc174_91`, `Crc14`, `DesempaquetadorMensajeFt8`, `BuscadorCandidatosFt8`, `ExtractorLlrFt8`, `EspectrogramaFt8`, `DemoduladorCoherenteFt8`, `SustractorSenalFt8`, `CodificadorFt8`, `FftMixto`, `TablasLdpc174_91` (registrado en DI para FT8).
- `Psk/`: `DemoduladorBpsk`, `DemoduladorQpsk`, `ViterbiPsk`, `CodificadorQpsk`, `IFuenteBitsPsk`, `ExtractorVaricode`; `Qpsk31/`, `Qpsk63/`, `Qpsk125/`.
- `Nativo.Packet/ProxyKissProtegido.cs` (sin cablear). `Web/wwwroot/js/operacionVivo.js`.
