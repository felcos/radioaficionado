# Changelog — RadioAficionado

## [Web/Infraestructura] — 2026-12-10 — Propagacion solar con el formato actual de NOAA (sin commit; Web DESPLEGADA y verificada el 2026-12-10)

- docs(web): `/Inicio/Privacy` explica el buzon de emergencias del movil (cifrado, caducidad 14 dias, borrado a los 30, maximo 200 pendientes, borrado con la cuenta) y la introduccion deja de ser un texto provisional (es/en). Test que ata las cifras del texto a las constantes de `ServicioBuzonEmergenciasMovil`. Desplegado y verificado el 2026-12-10 17:00.
- fix(escritorio): los dos `ComboBox` (idioma y tema) del asistente de primer arranque sin nombre accesible (fallaba `Vistas_Avalonia_NoTienenErroresDeAccesibilidad`).

### Corregido
- fix(web): la pagina `/Utilidades/Propagacion` mostraba SFI, viento, Bt, Bz, Kp y A vacios o a 0: NOAA paso de objetos con `Flux`/`Bt`/`WindSpeed` y tablas con cabecera a arrays de objetos (`flux`, `bt`, `bz_gsm`, `proton_speed`, `Kp`, `a_running`). `solarDashboard.js` lee los tres formatos con funciones puras (`SolarDashboard.interpretar`) y muestra `--` si falta el dato.
- fix(web): el historico de SFI usa `10cm-flux-30-day.json` (un valor por dia, ascendente); con `f107_cm_flux.json` (varios por dia, descendente) la grafica mostraba los registros mas antiguos. La fuente `kp1min` pasa a `json/planetary_k_index_1m.json` (la anterior da 404).
- fix(infraestructura): `ClienteDatosSolares` lee las escalas R/S/G del formato `{"0": {...}}` (antes siempre 0), no descarta el primer punto de los historicos en formato objeto y acepta el flujo en notacion cientifica. 5 tests nuevos con muestras reales.

## [Modos digitales/Servicio/Web] — 2026-12-01 — Plan A0-A7 (sin commit)

- feat(escritorio): asistente de primer arranque (idioma, tema, estacion, deteccion de WSJT-X, modo demo), lee `instalacion.json` del instalador y se repite borrando `primer-arranque.completado`.
- feat(instaladores): instalador de Windows con Inno Setup (es/en, tema, deteccion y descarga verificada de WSJT-X con consentimiento).
- feat(web): tarjetas de seccion, pasarela `/Utilidades/DatosSolares` (la CSP bloqueaba NOAA) e insignia con logo ETER.

### Anadido
- **FT8 gestionado** (`Nativo.ModosDigitales/Ft8Gestionado/`): porte a C# de ft8_lib (MIT) con demodulacion coherente y sustraccion de senales; 81,4 % de lo que WSJT-X decodifico en 250 periodos reales (86,2 % sin a priori). Sustituye en DI a `DecodificadorFt8` (se conserva sin registrar). 90 tests.
- **PSK31/63/125/250 reescritos** sobre `DemoduladorBpsk` comun y **QPSK31/63/125** experimentales (Viterbi K=5); sin verificar contra fldigi.
- **Proxy KISS protegido** (`ProxyKissProtegido`, sin cablear) y **H4**: `T 1` por el proxy rigctl requiere `PermitirPtt`.
- **/Operacion en vivo**: waterfall y spots del DX Cluster por el relay (`SpotDxRemotoDto`, `RecibirSpotDx`); pellizco tactil en el panadapter SDR; `IRegistroDecodificadores.ObtenerPorNombre` (SDR por sub-modo).
- Buzon de emergencias movil cifrado en reposo (`enc1:`), limite `campos_json` 32768.
- Tests de specs: +9 escenarios con test (290/371, 78,2 %); `ClienteDxClusterConexionTests`.

### Corregido
- Waterfall de `/Operacion` usa la rampa del tema (el escaneo de colores fijos fallaba).

### Pendiente
- Ver `PENDIENTES.md` y `GUIA-REVISION-FINAL.md`.

## [Cierre de jornada] — 2026-11-27 — Resumen de la rama `feature/plataforma-completa`

### Anadido / Cambiado
- Rama subida hasta `04365cf` (13 commits desde `a544ca3`, sin PR ni merge a `main`): plataforma completa (Hamlib, SDR, Winlink, emergencias, estacion compartida, servicios en linea, temas, i18n, accesibilidad, plataforma), marca ETER, Web con demo/cuenta/admin, API movil, paneles de Escritorio y Movil, auditorias y sus arreglos, buzon de emergencias del movil (migracion preparada, NO aplicada), formularios del movil alineados con el Servicio.
- Produccion: migraciones Postgres del 2026-11-26 aplicadas; Web desplegada (arbol de `99b6ec1`); drop-ins de systemd para Data Protection y propietarios (por Id).

### Corregido (al cierre)
- `PoliticaPropietarioDelSitio` y el panel Admin comparan solo por Id (H1 de la revision).
- `UseStatusCodePagesWithReExecute` solo muestra la pagina de marca en 404; el resto de codigos conserva su respuesta.
- Test de `ColaMensajes` con la pasada en curso: canal activo y ejercicio confirmado (antes se quedaba esperando para siempre).
- Textos `Emg_Err_cola_ocupada` (es/en); `TestResults/` ignorado en git.

### Pendiente conocido
- Descargas de la portada dan 404; test intermitente del buzon en la suite completa de Web; despliegue de lo posterior a `99b6ec1`. Ver `SESION.md`.

## [Web/Servicio/Infra] — 2026-11-27 — Revision 2026-11-27, segunda pasada (M2, M6, M8, L2-L12 y panel Admin)

### Cambiado (seguridad)
- M2: `CuentaController.IniciarSesion` limita por IP entre todas las cuentas (`MaximoLoginsPorIp` 30 por 15 min, respuesta identica a credencial incorrecta); el restablecimiento cuenta la cuota por correo tambien por origen (`restablecer:u:{correo}:ip:{ip}`) con tope global x4.
- M6: `RegistroPanelAdmin` persiste en `AlmacenAuditoriaPanel` (`auditoria-panel.log`, rotado, cifrado con Data Protection, sin tablas) y se recarga al arrancar; capacidad en memoria 200; las denegaciones solo se anotan hasta el limite por IP; se quitan caracteres de formato Unicode.
- M8: `GestorPinDispositivos`: token ligado a subred (`MismaSubred`), `CuotaReservadaAutorizados` (6 de 20), bloqueo con espera progresiva (x2 por reincidencia, tope 24 h).
- L5: `EstacionCompartidaController` filtra los QSO por indicativo en BD. L6: `Proxy:Confiables` admite CIDR. L7: `ServicioEliminacionUsuarios` reasigna el foro a la cuenta reservada `usuario-eliminado` y borra en transaccion (sin migracion). L8: `AlmacenAjustesCorreo` usa `ArchivoSecreto`, `PrepararCarpeta` no cambia permisos de carpetas ajenas, anillo cifrable con certificado o DPAPI. L9: `ArchivoSecreto` (ACL con SYSTEM y Administradores, tolera sistemas sin ACL, carpeta 0700). L10: token SDR solo por `#token=`. L12: limite de ordenes de estado por estacion, cache de estado sin descartar nuevas, origen del hub por `AllowedHosts`, tolerancia de reloj de 5 min en `RegistrarQsoValidador`.

### Anadido (panel Admin)
- Cerrar sesiones de un usuario (`POST /Admin/CerrarSesiones`: sello de seguridad + corte de hubs), columna "ultimo acceso", lista de ultimos accesos en Seguridad y exportacion CSV (`GET /Admin/ExportarUsuarios`, sin hashes ni sellos, con escape anti formula). Textos es/en.
- Tests: `Admin/AuditoriaPanelPersistenteTests`, `GeneradorCsvUsuariosTests`, `PanelAdminRevision20261127Tests`, `EliminacionUsuariosSqliteTests` (SQLite en memoria: la FK Restrict si se aplica), `Cuenta/CuentaLimitesRevision20261127Tests`, `BajosRevision20261127Tests`; `Infraestructura.Tests` (PIN) y `Compartido.Tests` (ACL), `Aplicacion.Tests` (tolerancia de reloj). El test de la FK anterior que usaba otra IP en la misma /24 pasa a otra subred.

## [Mobile] — 2026-11-27 — Formularios de emergencia del movil alineados con los de fabrica del Servicio

### Cambiado
- `FormulariosEmergenciaMovil` ya no tiene definiciones propias: se deriva de `Aplicacion/Emergencias/FormulariosDeFabrica` (misma fuente que el Servicio). `CampoFormularioMovil` y `FormularioEmergenciaMovil` envuelven `CampoFormulario` y `DefinicionFormulario`; ids, tipos, obligatoriedad, opciones, longitudes y rangos son los de la estacion de casa. Corrige el rechazo `campos_invalidos` (estado `descartado`) de ICS-213, CHECKIN, BIENESTAR, DANOS e ICS-213RR.
- `Validar` usa `ValidadorMensajeEmergencia` (modo completo): formato de fecha, hora, fecha y hora, numero, indicativo, telefono y casilla, rango y opciones. Nuevo `ValidarDetallado` con el codigo de error de cada campo; la UI muestra el motivo concreto (`emerg.err.*`) y una ayuda de formato (`emerg.hint.*`, `PlaceholderText`).
- Las etiquetas, titulos, descripciones y opciones salen de la definicion (es/en); las casillas se ofrecen como lista Si/No con los valores `true`/`false` del Servicio.

### Anadido
- Formulario ICS-205 (plan de comunicaciones) en el movil (8 formularios).
- Aviso en el panel de Emergencias cuando `ColaEmergenciasMovil.DatosIlegibles` es true (icono y texto, es/en): la cola cifrada no se puede abrir, lo nuevo vive solo en memoria y existe la copia `cola-emergencias.ilegible`.
- Tests: `Mobile.Tests/Remoto/AlineacionFormulariosEmergenciaTests.cs` (comparacion campo a campo con la fabrica, equivalencia de validacion movil/Servicio, textos, aviso de cola ilegible).

## [Docs] — 2026-11-27 — Guias de usuario, administrador, movil, emergencias, SDR y seguridad

### Anadido
- `docs/guias/`: `guia-usuario-web.md`, `guia-administrador-web.md`, `guia-app-movil.md`, `guia-emergencias.md`, `guia-sdr.md`, `guia-seguridad-operativa.md` e indice `README.md`.
- `DESPLIEGUE.md` (fuera de git), seccion 12.6b: procedimiento real del despliegue 2026-11-26/27 y rollback.

## [Web/Mobile/Infra] — 2026-11-27 — Cierre de la revision 2026-11-27 (H2-H5 y MEDIUM/LOW)

### Cambiado (seguridad)
- H2: `AdifApiController.Importar` y `Exportar` exigen la politica `PropietarioDelSitio`; la exportacion ya no lleva `COMMENT` ni `NOTES` de los contactos.
- H3: `GET /api/qsos` y `/api/qsos/{id}` ya no son anonimos (politica `PropietarioDelSitio`); `OperadoresController` no publica el log real (recuento, perfil y mapa solo para el propio operador con sesion, sin cargar la tabla entera); `LogbookController` y `EstadisticasController` exigen `IServicioDatosWeb` (fallan cerrado, sin ruta alternativa al repositorio); `Perfil` ya no da 500 con un indicativo invalido (L4).
- H4: `SecurityStampValidatorOptions.ValidationInterval = 1 min`; `ServicioApiKeys.ValidarClaveAsync` rechaza a usuarios bloqueados; nuevo `Hubs/RegistroConexionesHub` + `FiltroCorteUsuariosBloqueados` (filtro de hub): `AdminController.Bloquear` aborta las conexiones SignalR abiertas del usuario. `AdminController.EsPropietario` compara solo por Id (como la politica).
- H5: `ProtectorDatosMovil.InicializarAsync(hayDatosProtegidos, ct)` no genera clave nueva si ya hay una cola `ra1:` y el almacen no devuelve la clave (`ClaveIrrecuperable`); `ColaEmergenciasMovil` conserva el fichero, guarda copia `cola-emergencias.ilegible`, no lo sobrescribe y expone `DatosIlegibles`.
- M1: mensaje unico de login (el bloqueo ya no se distingue), mensaje unico para correo o indicativo duplicado en el registro, login movil con hash ficticio para usuario desconocido y bloqueo de cuenta indistinguible de credencial incorrecta.
- M3: `ProxiesReenviados` reenvia tambien `X-Forwarded-Proto`; `UseForwardedHeaders` va antes de HSTS.
- M4: CSP `connect-src 'self'` (sin `ws:`/`wss:` abiertos).
- M5: `FiltroAccesoAdmin` devuelve siempre 404 (tambien al superar el limite).
- M7: `ColaMensajes.ConfirmarManualAsync`/`ReintentarAsync` esperan la pasada como maximo `EsperaMaximaAccionManual` (10 s) y lanzan `cola_ocupada`.
- M8: `GestorPinDispositivos` limita 6 intentos/min por origen antes del limite global; los rechazados por origen no gastan cuota global.
- M9: `ColaEmergenciasMovil` muta `_mensajes` bajo `lock` (Encolar, Cancelar, Reintentar, fusion de `InicializarAsync`, pasada de envio).
- L3 (`Json.Serialize` en vez de `Html.Raw`), L7 (borrar usuario con foro: mensaje claro `Admin_Usu_ErrorForo`), L11 (`IsNullOrWhiteSpace` en Admin y Cuenta).

### Tests
- `Web.Tests/Cuenta/RevisionAuditoria20261127Tests.cs`, `Mobile.Tests/ViewModels/RevisionAuditoria20261127Tests.cs`, `Infraestructura.Tests/Emergencias/RevisionAuditoria20261127Tests.cs`; ajustados los tests que fijaban el comportamiento anterior (Logbook, Estadisticas, Operadores, 429 del panel, login movil bloqueado, `X-Forwarded-Proto`).

## [Servicio/Escritorio] — 2026-11-27 — Cierre tecnico de Servicio y Escritorio

### Anadido
- Compartido: `Procesos/ObjetoTrabajoProcesos` (objeto de trabajo de Windows `KILL_ON_JOB_CLOSE` con `SafeHandle`, degradacion en Linux/Mac, `IApiObjetoTrabajo` para dobles) enchufado en `EjecutorProcesoExterno`, `FabricaProcesoRotctld` y `FuenteIqProcesoExterno`; `Plataforma/RaizDatos` (carpeta de datos redirigible para componentes que no reciben ruta).
- Infraestructura: `Plataforma/ModoPortable` (decision de carpeta de datos con `portable.flag`, `--portable`, puntero y entorno; aviso si no disponible o sin escritura; activar con copia opcional sin mover; desactivar). Servicio: `Program.cs` la aplica al arrancar; `GET/PUT /api/plataforma/carpeta-datos/portable`; la pantalla de Plataforma indica el modo portable.
- Servicio: `CodigosSdr` y `SdrException.CodigoMensaje`; `SdrApiController` devuelve `codigoMensaje` ademas del texto. Escritorio traduce `Err_sdr_*` (es/en).
- Servicio y Escritorio: `tiempoMaximoEnviandoSegundos` en `GET/PUT /api/emergencias/configuracion`, campo en la pantalla local y seccion "Ajustes de la cola" en el panel de Emergencias de Escritorio (i18n es/en).
- Escritorio: refresco automatico de paneles (`OpcionesRefrescoPaneles`, 30 s por defecto, configurable en caliente en Configuracion > General, persistente), por eventos de `/hubs/emergencias` y `/hubs/correo` (`IFabricaEscuchasHub`) en Emergencias y Correo, y periodico tambien en Estacion compartida y Servicios en linea.
- Tests: `ObjetoTrabajoProcesosTests` (dobles y real en Windows), `ModoPortableTests`, `EjecutorProcesoObjetoTrabajoTests`, `CodigosMensajeSdrTests`, `TiempoMaximoEnviandoApiTests`, `RefrescoYConfiguracionPanelesTests`.

### Cambiado
- Escritorio.Tests: todas las clases que usan textos con idioma global estan en la coleccion secuencial `IdiomaEscritorio` y el ensamblado no paraleliza (arregla `PanelRigViewModelServicioTests` intermitente).
- `ServicioBackup`, `ServicioConfiguracionJson`, cache de TLE y bloqueo de automatizacion usan `RaizDatos.Obtener()` (mismo valor que antes si no hay redireccion).

## [Web/Servicio] — 2026-11-27 — Cierre de la deuda de seguridad (ADR-044)

### Anadido
- Web: `Hubs/FiltroLimiteInvocacionesHub` (ventana deslizante por conexion, `Hubs:LimiteInvocaciones`); limite estricto por IP en `RateLimitingMiddleware` para los POST de login, registro, olvido y restablecimiento de contrasena y confirmacion de correo (`RateLimiting:CuentaMaximoPorMinuto`, 429 con `Retry-After`).
- Servicio: `Seguridad/VerificadorEntornoServicio` (aborta el arranque si Kestrel escucha fuera de loopback con el acceso por red desactivado, `Servicio:PermitirEscuchaFueraDeLoopback`; avisa si la carpeta de datos esta en OneDrive, Dropbox, Google Drive, iCloud, MEGA o pCloud).
- Web: "Sin verificar" en el panel de la estacion compartida para miembros con claim `ra:indicativo_verificado` distinto de `si` (`DatosUsuarioEstacion.IndicativoVerificado`, `FilaMiembroVm.SinVerificar`, claves `Est_Miembros_SinVerificar*`).
- ADR-044. Tests: `Web.Tests/Cuenta/CierreDeudaSeguridadTests.cs` y `Servicio.Tests/Seguridad/VerificadorEntornoServicioTests.cs` (con vigilantes que fallan si reaparece un atributo `style` en vistas o scripts).

### Cambiado
- CSP: `style-src 'self'` en Web y Servicio (sin `unsafe-inline`). Atributos `style=` de vistas y de HTML generado por JS migrados a clases (`paginas.css`, `paridad.css`, `diseno.css`, `operacion.css`, `paneles.css`, `accesibilidad.css`) o a CSSOM; tamano de texto por `data-tamano-texto`; barras de DXCC por clases `ra-par-w-N`; SVG de filtros de daltonismo con clase `ra-svg-filtros`.
- Cookie de sesion de la Web: `SameSite=Lax` explicito (no Strict, porque los enlaces de verificacion y restablecimiento llegan desde el correo).

## [Web/Servicio] — 2026-11-27 — Buzon minimo de emergencias del movil (ADR-043)

### Anadido
- Web: entidad `MensajeEmergenciaMovil` (`Dominio/Movil`), `IRepositorioBuzonEmergenciasMovil` y su repositorio EF, `ServicioBuzonEmergenciasMovil` (saneado, limites, idempotencia, cuota, retencion, entrega por el tunel y acuses), `EmergenciasMovilController` reescrito (`POST` idempotente, `GET mensajes/{id}`, `GET mensajes`), tabla `mensajes_emergencia_movil` en el contexto de identidad, `IClienteHubTunel.RecibirEmergenciaMovil` y `HubTunelServicio.ReportarEmergenciaMovilRecibida` (con reenvio de pendientes al conectarse la estacion).
- Servicio: `Emergencias/RecepcionEmergenciasMovil` (entrada en la cola de emergencias, canal `movil-web`, acuse a la Web).
- Compartido: `EmergenciaMovilTunelDto` y `AcuseEmergenciaMovilDto`.
- Migracion EF `20261127154005_AgregarBuzonEmergenciasMovil` PREPARADA y NO APLICADA, con `docs/migraciones/postgres-buzon-emergencias-movil.{md,sql}`; ADR-043; spec de emergencias y de movil; SCHEMA.md.
- Tests: `Web.Tests/Movil/BuzonEmergenciasMovilTests.cs`, `BuzonEmergenciasMovilIntegracionTests.cs` y `Servicio.Tests/Emergencias/RecepcionEmergenciasMovilTests.cs`.

### Cambiado
- `api/movil/emergencias/mensajes` ya no contesta 501: guarda en el buzon (200) o, sin la tabla (SQLSTATE 42P01), contesta 503 uniforme con `Retry-After`. El test del 501 se sustituye por el del buzon.

## [Web] — 2026-11-27 — Panel de administracion del sitio (solo propietario)

### Anadido
- `Web/Controllers/AdminController.cs` y `Views/Admin/*`: panel con Sitio (version, entorno, hora, anillo de claves, SMTP, propietarios en solo lectura, envios recientes), Correo (SMTP con correo de prueba), Usuarios (buscador, verificar, restablecimiento, bloquear, eliminar con doble confirmacion) y Seguridad (accesos denegados y acciones auditadas). Acceso solo con la politica `PropietarioDelSitio` (`Sitio:Propietarios`); el resto, anonimos incluidos, recibe 404 uniforme; 429 tras 10 denegaciones por IP en 10 min; antiforgery en todos los POST; enlace "Administracion" en el menu solo para el propietario.
- `Web/Servicios/Admin/`: `AlmacenAjustesCorreo` (fichero `ajustes-correo.protegido` cifrado con Data Protection en `Sitio:RutaAjustes`, o la carpeta de `DataProtection:RutaClaves`, o `./datos`; sin BD ni migraciones), `ProveedorOpcionesCorreo` (los ajustes del panel mandan sobre `Email:*`), `OpcionesCorreoEnCaliente` (`IOptions<OpcionesCorreo>` por peticion: cambios sin reiniciar), `ValidadorAjustesCorreo`, `RegistroPanelAdmin`, `FiltroAccesoAdmin`, `EnviadorCorreoConRegistro`.
- `Resources/RecursoAdminWeb.{es,en}.resx`, `wwwroot/js/admin.js`.
- Tests: `Web.Tests/Admin/` (integracion con `MundoAdmin` y unitarios).

### Cambiado
- `SelectorEnviadorCorreo` envuelve el enviador con `EnviadorCorreoConRegistro` si el panel esta registrado; `Program.cs` llama a `AgregarPanelAdministracion()`; `_Layout.cshtml` muestra el enlace solo al propietario.

## [Higiene] — 2026-11-27 — Barrido en Dominio, Aplicacion e Infraestructura

### Cambiado
- `IsNullOrEmpty` -> `IsNullOrWhiteSpace` en 25 sitios seguros (carpetas, identificadores, tokens); los 34 restantes se dejan a proposito con comentario `IsNullOrEmpty intencionado` (payloads, contrasenas, validaciones de formato).
- `TimeProvider? reloj = null` (por defecto `TimeProvider.System`) en 14 clases: `ClienteDatosSolares`, `ServicioPropagacion`, `ServicioSincronizacion`, `ServicioBackup`, `ClientePskReporter`, `ClienteQrz`, `ClienteHamQth`, `FuenteIqArchivo`, `FuenteIqConReintentos`, `GrabadorIqSigMf`, `AlmacenMensajesAprsJson`, `PasarelaPat`, `ServicioMemorias`, `RegistrarQsoValidador`.
- `RegistrarQsoValidador` comparaba la fecha contra el reloj de su construccion; ahora contra el reloj en cada validacion.
- `GrabadorSesionEnDisco.DetenerPorDisco`: bloqueo sincrono documentado como inevitable (ruta de escritura sincrona).

### Anadido
- `/// <summary>` en los 126 miembros publicos sin documentar de los 3 proyectos (el contador pasa a 0).
- Tests: `Infraestructura.Tests/RelojInyectable/RelojInyectableTests.cs` (4) y 2 en `RegistrarQsoValidadorTests`.

## [Mobile] — 2026-11-27 — Espanol acentuado, refresco del turno, QR, ICS-214, radiograma y cifrado de emergencias

### Anadido
- `Mobile/Remoto/ProtectorDatosMovil.cs`: cifrado AES-256-GCM en reposo con la clave en `IAlmacenSeguroCredencial`; `ColaEmergenciasMovil` cifra la cola y el borrador (migra una cola antigua en claro) y el panel de emergencias avisa de si se guarda cifrado o no.
- Estacion compartida: refresco automatico del turno cada 10 s mientras la pantalla esta abierta (`IniciarRefresco`, `DetenerRefresco`, `RefrescarTurnoSilenciosoAsync`) con aviso de turno desactualizado; lectura de QR con validacion (codigo, servidor distinto, permiso de camara denegado).
- Emergencias: formularios ICS-214 y radiograma de trafico (mismos identificadores que `FormulariosDeFabrica`).
- Tests: `Mobile.Tests/ViewModels/MejorasMovilTests.cs` (42).

### Cambiado
- Los textos en espanol de `TextosMovil` y `TextosMasMovil` llevan tildes, enye y signos de apertura; se ajustaron los tests que comparaban texto sin tilde.
- Iconos junto al texto en los estados vacio, pausa, exportado y turno desactualizado (Decodificaciones, Espectro, Estacion).

## [Web] — 2026-11-27 — Pulido fase 2: detalle de QSO, perfil, foro, control remoto, claves, dispositivos, estacion compartida, Acerca y privacidad

### Anadido
- Pagina propia `/Inicio/Acerca` (accion `InicioController.Acerca`, `Views/Inicio/Acerca.cshtml`): historial de cambios legible (10 entradas `Aca2_*` resumidas de este CHANGELOG) y ficha de la plataforma; enlazada desde el pie, la portada y la seccion `#acerca`.
- `paginas.css`: clases `ra-texto-pre`, `ra-autor`, `ra-mensaje`, `ra-ficha-qso`, `ra-perfil__*`, `ra-progreso`, `ra-mapa-operador`, mapa de contactos, `ra-clave-nueva`, Control remoto (migrado de `<style>`), `ra-medidor`, `ra-resumen-estados`, `ra-acerca`, `ra-nota-legal`; todo con tokens, sin colores fijos.
- Mis dispositivos: resumen de activos/nuevos/revocados, leyenda de estados, filas marcadas y confirmacion al revocar. Estacion compartida: resumen de estaciones activas/pendientes/no disponibles y estados vacio y de error con `ra-vacio`/`ra-error`.
- Tests: `Web.Tests/Diseno/PulidoPaginasFase2Tests.cs`, `InicioControllerTests.Acerca_*` y `/Inicio/Acerca` en la prueba de idiomas.

### Cambiado
- Cabecera de pagina uniforme en Logbook/Detalle, Operadores/Perfil, Foro/Detalle, Control remoto (Index y Radio) y Estacion compartida (Mis, Operar, Unirse); sin `<style>` ni `style=` en Mapa, Control remoto, Claves de API, Foro/Detalle y Perfil.
- `data-confirmar` de Claves de API y Logbook privado sale de recursos es/en (antes texto fijo); el boton Copiar usa atributos `data-texto-*`.
- Privacidad: texto corregido a la realidad del sistema (hash de contrasenas, cookies, estacion compartida, sin analitica, registros tecnicos) con aviso de revision legal.

## [SDR] — 2026-11-27 — Panadapter interactivo y pagina de invitado

### Anadido
- `Servicio/wwwroot/js/sdrPanadapter.js` (copia identica en `Web/wwwroot/js/`): panadapter con espectro y waterfall que usa los tokens del tema y `RaTemas.rampaWaterfall`; clic para sintonizar, Ctrl+clic y clic derecho para crear receptor, arrastre para desplazar, rueda para zoom en el cursor, arrastre de los bordes del filtro, marcas de bandas, de memorias y de receptores (con texto), mantener picos, contraste del waterfall, paso de sintonia y teclado accesible con anuncios en `aria-live`.
- Pagina SDR del Servicio: barra del panadapter (`sdrPanadapter.css`, `_SdrPanTextos.cshtml`, recurso `RecursoSdrPan` es/en con `ClavesSdrPan`); `sdr.js` lo usa y conserva el camino antiguo como respaldo.
- Web: `/Sdr/Invitado?propietario=...&token=...` (`SdrController`, `Views/Sdr/Invitado.cshtml`, `sdrInvitado.js`, `sdrInvitado.css`, `RecursoSdrWeb` es/en): se une por `HubRelaySdr`, panadapter y waterfall de solo escucha, controles del receptor virtual limitados por la invitacion, audio G.711 del relay, baja tasa, comandos limitados a unos 14 por segundo, estados vacio, carga, error, caducada, revocada, expulsado, cuota, estacion completa y no disponible, marca ETER, sin script en linea (no hay nonce que gestionar), token solo en `sessionStorage` y retirado de la URL, `Cache-Control: no-store` y `Referrer-Policy: no-referrer`.
- `Web/wwwroot/lib/signalr/` (cliente SignalR local que faltaba en la Web).
- Tests: `Servicio.Tests/Sdr/SdrPanadapterTests.cs`, `Web.Tests/Sdr/SdrInvitadoPaginaTests.cs`.

## [Web] — 2026-11-27 — Pulido pagina a pagina (componentes, portada, cuenta, errores)

### Anadido
- `wwwroot/css/paginas.css` (se carga tras `diseno.css`): cabecera de pagina (`ra-pagina-cabecera`), estados `ra-vacio`/`ra-cargando`/`ra-error`, insignias con icono y texto (`ra-insignia--correcto|aviso|error|info`), tarjetas KPI, tablas con cabecera fija, paginacion, botones `btn-ra-secundario`/`btn-ra-peligro`, validacion visible, tarjetas de cuenta (`ra-auth`), secciones de portada, capturas simuladas, pasos, novedades y paginas de error. Solo tokens; margen movil de 16 px; foco visible, movimiento reducido, `prefers-contrast` y `forced-colors`.
- Portada (`Inicio/Index`): que es ETER, capturas simuladas con los componentes reales, como empezar, funciones, descarga (enlaces reales), comunidad, Acerca de y novedades (`#acerca`) y llamada final. Enlace "Acerca de y novedades" en el pie.
- `Shared/_MarcaAuth.cshtml`, `Shared/NoEncontrado.cshtml` (404 con marca, lista para enlazar) y `Error.cshtml` (500) con marca; privacidad con secciones.
- 103 claves `Pul_*`/`Acerca_*` en `RecursoWeb.es|en.resx`; tests `Web.Tests/Diseno/PulidoPaginasTests.cs`.

### Cambiado
- Cabecera de pagina uniforme (un solo `h1`, subtitulo y acciones) en Activaciones, Contest, DXCC, Roster, Satelites, Estadisticas, Logbook, Mapa, Logbook privado, Operadores, Foro, Operacion, Utilidades, Claves de API, Dispositivos moviles y Estacion compartida.
- Estados vacios de Logbook, Logbook privado, Operadores, Foro y Dispositivos con `ra-vacio`; tarjetas de cuenta con marca y subtitulo; Mi cuenta y Perfil con avatar; "Completado/En curso" del detalle de QSO ahora localizado.

## [Servicio CSS/Views] — 2026-11-27 — Migracion de paginas al sistema ETER (radios, utilidades, graficos, estados)

### Cambiado
- Hojas por pagina (`paneles`, `operacion`, `radioConfig`, `correo`, `emergencias`, ...): todos los `border-radius` en px pasan a la escala `--ra-radio-s/m/l/completo`.
- `diseno.css`: utilidades comunes (`ra-campo-auto`, `ra-ancho-*`, `ra-mt-*`, `ra-subtitulo-seccion`, `ra-mapa*`, `ra-grafico--*`, `ra-dato-1..8`, `espectro-col-*`), objetivos tactiles minimos (`pointer: coarse`) y bordes gruesos en `prefers-contrast: more`; `.conf-vacio`, `.rig-vacio` y `.seg-vacio` comparten el estado vacio comun.
- Vistas: estilos en linea sustituidos por clases (Espectro, Mapa de QSOs, Propagacion, DXCC, DX Cluster, Contest, Satelites, Activaciones, Plataforma, Apariencia, Accesibilidad); graficos y mapas usan `.ra-grafico` y `.ra-mapa`. Solo quedan `display:none` y `width:0%` dinamicos.

### Anadido
- Tests `Servicio.Tests/Apariencia/MigracionPaginasServicioTests.cs`: sin colores fijos ni radios sueltos en ninguna hoja, vistas sin `on*=`, scripts con nonce/externos/JSON, estilos en linea solo dinamicos y clases de utilidad definidas.

## [Dominio/Mobile/Escritorio/Web] — 2026-11-27 — Catalogo DXCC con numeros oficiales e i18n restante

### Corregido
- `CatalogoDxcc`: renumerado entidad por entidad con la enumeracion "DXCC Entity Code" de ADIF 3.1.4 (fuente: adif.org/314, consultada 2026-11-27; replica la lista de la ARRL). Eran repetidos 088, 230, 284, 354, 404, 514 y ademas la mayoria de los numeros no coincidian con la ARRL. Numeros unicos; `Turquia Europea` eliminada; Yugoslavia, Alemania Federal historica y URSS con numero interno 901-903; Corea del Sur de continente SA a AS. `EstadisticasDxcc` y `/Estadisticas` dejan de contar de menos (Suiza y Suecia compartian el 284).
- Test `ClaveEntidad_DistingueEntidadesConElMismoNumero...` ajustado: codificaba el error (exigia que Suiza y Suecia compartieran numero).

### Anadido
- Tests: `ObtenerTodas_NumerosDeEntidad_SonUnicos`, `ObtenerTodas_NumerosOficialesArrl_Coinciden`, `EntidadesTrabajadas_SuizaYSuecia_CuentanComoDos`; paridad de `TextosMovil` (es/en y marcadores), claves de los ViewModels de Movil, escaner de bandas con `ObtenerNombre()`, claves `Esc_Msg_*` de Escritorio.
- Movil: mensajes de Logbook, Mapa y Propagacion y estado geomagnetico en `TextosMovil` (es/en); nombres de banda y de continente localizados (`NombresRadio`), tambien en consulta rapida y servicios en linea.
- Escritorio: 25 mensajes de `Configuracion`, `EstadoSincronizacion`, `PanelDxcc`, `PanelContest` y `PanelLogbook` pasan a claves `Esc_Msg_*`; bandas de Dxcc y Propagacion localizadas.
- Web: `EtiquetasRadioWeb` y bandas localizadas en Logbook, Logbook privado, Operacion y Operadores.

### Cambiado
- Ingles revisado por naturalidad en `TextosMasMovil`, `TextosPaneles` (Emergencias, Estacion, SDR, Lineas) y `RecursoParidadWeb.en.resx` (sin cambiar claves).

## [Dominio/Servicio/Aplicacion/Infraestructura/Web JS] — 2026-11-27 — Auditoria de codigo: M-1 completo, aviso LiberacionPendiente, M-4, M-5, M-7 resto, M-8

### Corregido
- M-1: nuevo evento `ICoordinadorPtt.PttConcedido` (`ConcesionPtt`; implementacion por defecto vacia) que `CoordinadorPtt` dispara solo con `Hecho`; `GuardiaTerceros` ya no inicia el contador de cuota al aceptar la orden sino al conceder el PTT (`AlConcederseElPtt`). La mitigacion de 210 s queda como red de seguridad.
- M-5: `CoordinadorPtt.Vincular` suelta el PTT del control anterior (mejor esfuerzo, fuera del candado) si habia titular o liberacion pendiente; avisa si tampoco se confirma.
- M-4: `ArbitroTurnosEstacion.TerminarAsync` notifica siempre el turno terminado, tambien si el llamante cancela durante la liberacion (se repite la orden de soltar sin el token cancelado).
- M-8: `ConfirmarManualAsync` y `ReintentarAsync` se serializan con la pasada de la cola; `ReanudarCanal` ya no pierde la actualizacion frente a una pasada en curso; tiempo maximo en `Enviando` (`TiempoMaximoEnviandoSegundos`, 1800 s) con paso a `Fallido` y aviso.
- M-7: `FuenteIqConReintentos` aisla los suscriptores rotos, reintenta ante excepciones inesperadas y sincroniza el arranque/parada; TCI limita el mensaje WebSocket a 8 MiB; HPSDR usa `Interlocked` y reloj monotono.

### Anadido
- `TipoAvisoPtt.LiberacionPendiente` (aviso una vez por transicion), clave `Rig_Ptt_Aviso_LiberacionPendiente` es/en, `radioConfigUi.js` (Servicio y copia identica en Web) y `radioTextos.js`.
- Tests: `RegresionesAuditoriaCodigoPttTests`, `RegresionesAuditoriaCodigoTests`, `ColaMensajesCarrerasTests`, `FuentesIqRobustezTests`.

## [Servicio/Web/Compartido/Infraestructura] — 2026-11-27 — Auditoria de seguridad: MEDIUM M3, M4, M6, M7, M8, M13, M14

### Corregido
- M3: `AccesoEmergenciasMiddleware` con el acceso por red desactivado responde 403 a TODA peticion remota (antes dejaba pasar las rutas ajenas a emergencias).
- M4: la Web usa `UseForwardedHeaders` (solo `X-Forwarded-For`, un salto) con proxies conocidos = loopback + `Proxy:Confiables`; el limitador va tras la autenticacion y limita por usuario (`u:`) o IP (`ip:`).
- M6: `/api/correo`, `/api/emergencias`, `/api/estacion*`, `/api/servicios-linea`, `/api/confirmaciones` y `/api/demo` exigen `config` tambien para leer.
- M7: `CabecerasSeguridadMiddleware` en Servicio y Web: CSP con nonce (scripts sin `unsafe-inline`), `frame-ancestors 'none'`, nosniff, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, COOP. Scripts en linea con `nonce`; los 4 manejadores `on*` de la Web pasan a `data-confirmar` y `addEventListener`.
- M8: `ArchivoSecreto` (Compartido) crea ficheros con 0600 (Linux) o ACL solo del usuario (Windows) desde el primer byte; usado en claves SDR y de estacion compartida, `sesion-local.token`, clave del protector local y almacen de credenciales.
- M13: maximo 5 altas por IP y hora en `Cuenta/Registrar` (429) y claim `ra:indicativo_verificado=no` en cuentas nuevas (sin exigir correo para entrar).
- M14: `HubRelayRig` valida `Origin` (`ComprobadorOrigenHub`).

## [Servicio/Infraestructura/Cli] — 2026-11-27 — Auditoria de seguridad: MEDIUM M1, M2, M5, M9, M10, M11, M12

### Corregido
- M1: `CodecMensajeB2f.EsMidValido` (solo `[A-Za-z0-9_-]{1,12}`) en `Escribir` y `Leer`; `PasarelaPat` rechaza un `Mid` no valido y comprueba que el fichero queda dentro de `out/`.
- M2: `PasarelaPat` recibe `huellaConfirmada` y no ejecuta nada (ni `pat version`) si no esta confirmada: causa `huella_cambiada`. Conectado en `ConfiguracionCorreoServicio`.
- M5: `ServicioComparticionSdr.Unirse` deja una sesion por conexion, compara el tope de cada invitacion con SUS sesiones (y el global con el total) y limita 10 uniones por conexion y minuto.
- M9: la CLI solo adjunta `sesion-local.token` si la URL es loopback; para otra, `--enviar-sesion-local` explicito (la credencial explicita no cambia).
- M10: `confirmar-envio-real`, `cola/procesar` y `canales/{canal}/reanudar` pasan a `[SoloLocalEmergencias]`.
- M11: PIN > 12 caracteres o < 6 se rechaza sin derivar; limite global de 20 intentos por minuto; purga y tope de `_intentos` y `_tokens`; token ligado a la IP (`LigarTokenAIp`, por defecto si); aviso `X-Aviso-Sin-Cifrar` y opcion `ExigirHttpsParaPin` (por defecto no).
- M12: el receptor UDP escucha solo en loopback salvo `EscucharEnRed` (tambien en multicast); `FuenteIqHpsdr` descarta datagramas de una IP distinta del radio configurado.

## [Escritorio] — 2026-11-26 — Paneles ampliados del Servicio: SDR, formularios y red de emergencia, redactar correo y memorias

### Anadido
- `PanelSdrServicioViewModel` y `Vistas/PanelSdrServicio.axaml`: estado de la fuente IQ, elegir y conectar la fuente (red, SoapySDR, archivo, programa externo), frecuencia, ganancia y correccion, receptores virtuales, grabacion IQ (SigMF o WAV) con estimacion de espacio, historial circular e invitaciones con aviso legal al ampliar bandas y token mostrado una vez. Consume `/api/sdr/*`. Lanzar un programa externo y ampliar bandas piden doble pulsacion.
- `PanelEmergenciasFormulariosViewModel`: elegir un formulario, rellenar sus campos (texto, largo, numero con rango, seleccion, casilla, fecha, hora), guardar borrador y enviar (guardar, marcar listo y procesar la cola). Fuera del modo ejercicio exige el aviso aceptado y doble pulsacion.
- `PanelEmergenciasRedViewModel`: abrir y cerrar sesiones de red (cerrar pide doble pulsacion), registrar check-ins con validacion de indicativo y confirmar la propuesta de contacto para el logbook.
- `PanelCorreoRedactarViewModel`: redactar con plantillas (campos con llaves dobles), libreta de contactos con busqueda, estimacion de tiempo por modo, borrador y cola de salida (segunda pulsacion si supera el umbral de tamano); guardar y borrar plantillas y contactos.
- `PanelMemoriasViewModel`: alta y edicion completa (duplex, separacion, tonos, DTCS, potencia, notas), borrar y deshacer, subir y bajar, ordenar por nombre o frecuencia, importar con vista previa y exportar en CHIRP CSV o formato propio (sobrescribir pide doble pulsacion).
- `ConfirmacionDoble` y `EntradaNumerica` (`ViewModels/AyudasPanelesServicio.cs`); `IClienteApiLocal.ObtenerTextoAsync` (implementacion por defecto: Servicio no disponible) y `ResultadoTexto`; `IAccesoFicheros` y `AccesoFicheros`.
- Unas 310 claves es/en en `TextosPaneles` (prefijos `Sds_`, `Efo_`, `Ere_`, `Crd_`, `Mem_`, `Nav_*`) y los codigos de error de la API traducidos; cinco pestanas nuevas en `VentanaPrincipal`.
- Tests: `Escritorio.Tests/ViewModels/PanelesServicioAmpliadosTests.cs` (paridad es/en, claves de vistas y ViewModels, estados vacio, carga y error, validaciones y dobles pulsaciones).

### Cambiado
- `PanelesServicioViewModel` recibe los cinco paneles nuevos; `PanelesServicioTests` y `ConfiguracionViewModelIdiomaTests` entran en la coleccion secuencial `IdiomaEscritorio` (el idioma global es compartido).

## [Servicio/Infraestructura] — 2026-11-26 — Auditoria de codigo: SDR, emergencias, correo, webhooks, estacion compartida

### Corregido
- H-3 `ServicioSdr.AlRecibirBloque`: el aviso de "grabacion detenida" se envia una sola vez por grabacion (antes, uno por bloque IQ) y su tarea se observa.
- M-6 `ServicioSdr`: el tick de 1 s protege cada paso (`EjecutarTickAsync`): un fallo del hub ya no mata el bucle ni impide caducar sesiones de invitados; `IniciarExploracion` registra y avisa cualquier excepcion.
- H-4 `ColaMensajes`: tras la aceptacion por un canal real se guarda primero la entrega `Aceptada`, con reintentos y sin la cancelacion del llamante; si no se puede, se recuerda en memoria y se completa despues; un mensaje con entrega `Aceptada` sin resolver nunca se reenvia; `referencia_perdida` (y `Desconocido` en canal real) pasa a `Fallido` en vez de volver a `Pendiente`.
- H-5 `PasarelaPat`: los mensajes recibidos ilegibles se copian a una cuarentena privada antes de borrar la sesion (ya no se destruyen); se capturan `InvalidDataException`/`ArgumentException`/`IOException`.
- M-7 `GrabadorIqBase`: si `AlAbrir` lanza se cierra el flujo y el grabador queda libre; el WAV IQ se detiene a los 2 GB con cabecera valida; `GrabadorAudioDemodulado` cierra el anterior en un segundo `Iniciar` y respeta el limite de 2 GB.
- M-7 `ReceptorSoapySdr`: si el hilo de lectura no termina en 3 s no se libera la memoria nativa (antes, uso tras liberar).
- M-11 `EmisorWebhooks`: envio en paralelo con tope (4) y 30 s maximos por destino; un secreto corrupto solo invalida su destino.
- M-3 `GuardiaTerceros`: un miembro sin indicativo se rechaza (`licencia_no_comprobada`) en vez de validarse con `EA0AAA`.
- M-1 (parcial) `ContadoresCuotaEstacion`: una transmision en vivo que nadie cierra caduca a los 210 s. Arreglo completo pendiente (ver DEUDA).

## [Web] — 2026-11-26 — API movil (estacion, emergencias, indicativos) y MEDIUM de la auditoria

### Anadido
- `api/movil/estacion/*` (`EstacionMovilController`, solo Bearer del movil): `mis`, `unirse` (aviso legal y reglas obligatorios, limite de 10 intentos por 10 min), `{propietario}/estado`, `{propietario}/turno/pedir`, `{propietario}/turno/liberar` y `{propietario}/aviso-legal`. Reutiliza `ServicioEstacionCompartida` y `RepositorioEstacionCompartidaEf`; 404 uniforme para no miembros y propietario; permisos segun `MatrizPermisos`; la estacion de casa sigue decidiendo el turno (`EmisorOrdenesEstacionMovil`, `CacheEstadoEstacion` alimentada desde `HubTunelServicio.ReportarEstadoEstacion`).
- `api/movil/emergencias/mensajes`: 501 con codigo `emergencias_no_disponibles` (la Web no guarda emergencias, ADR-007/023; sin tablas ni migraciones).
- `api/movil/servicios/indicativo/{x}`: datos deducidos del prefijo (marcados aproximados), sin direccion ni correo, 120 consultas por minuto y persona.
- Tests: `Web.Tests/Movil/ApiMovilEstacionIntegracionTests.cs`, `Web.Tests/Cuenta/CuentaMediumsAuditoriaTests.cs`.

### Corregido (auditoria codigo 2026-11-26, M-10)
- `Program.cs`: eliminado el bloque duplicado de "Correo de cuenta"; ahora el selector `SelectorEnviadorCorreo` es el unico registro.
- `LimitadorEnviosCorreo`: la purga usa el envio mas reciente (ya no borra colas con envios vigentes), cierra la carrera con `GetOrAdd` y falla cerrado al llegar a 50 000 claves.
- `ServicioCorreosCuenta` / `EnviadorCorreoSmtp`: sin `Email!` ni `Remitente!`: excepcion clara; el texto del correo usa la misma caducidad acotada (1 a 72 h) que el token.
- Enumeracion de cuentas por tiempo: el correo de restablecimiento se genera y envia en segundo plano (`IEjecutorSegundoPlano`) y el login de un correo inexistente calcula un hash ficticio.

## [Web] — 2026-11-26 — Paridad Web/app: DXCC y premios, satelites, contest, activaciones y roster

### Anadido
- Cinco paginas nuevas con la regla de `ServicioDatosWeb` (anonimo = demo con banner; con sesion = datos propios; nunca se mezclan): `/Dxcc` (entidades, WAC/WAZ/WAS/VUCC, pendientes, graficos Chart.js locales), `/Satelites` (pases de 24 h con el localizador del perfil o una ubicacion demo, SGP4 de la app), `/Contest` (calendario orientativo de 15 concursos de HF + ritmo: mejor hora de 60 min, sesiones, QSO por hora y por dia, multiplicadores), `/Activaciones` (POTA/SOTA/WWFF/IOTA propias o demo, validez por minimo de contactos) y `/Roster` (senales y spots simulados con la necesidad: entidad nueva, banda nueva o ya trabajada; con sesion estado vacio que remite al control remoto).
- `Servicios/Paridad/` (`ConstructorResumenDxccWeb`, `AnalizadorRitmoContestWeb`, `CalendarioConcursosWeb`, `ServicioActivacionesWeb`, `ServicioSatelitesWeb`, `ServicioRosterWeb`, `AgregarParidadWeb`), `Controllers/*Controller` (base `ControladorParidadBase`), `ViewModels/ParidadViewModels.cs` (`GraficoWeb`), `wwwroot/js/paridadGraficos.js` (sin textos: lee `data-ra-grafico`), `wwwroot/css/paridad.css` (solo tokens), recurso `RecursoParidadWeb` es/en y desplegable "Analisis" en el bloque de navegacion del layout.
- Tests: `Web.Tests/Paridad/ParidadWebTests.cs` (calculos, servicios, controladores y paridad de claves es/en).
## [Servicio] — 2026-11-26 — PTT: liberacion garantizada (auditoria codigo CR-1, H-1, H-2)

### Corregido
- `CoordinadorPtt.ActivarAsync`: si el llamante cancela con la orden en vuelo se envia la liberacion sin el token del llamante; si falla, se fija titular y limite de 180 s y el vigilante reintenta.
- `CoordinadorPtt.LiberarInternoAsync`: el titular ya no se borra hasta confirmar la liberacion; si falla queda `LiberacionPendiente` (reintento en cada tick del vigilante, sin PTT nuevo hasta confirmar). `Configurar` ya no usa `Wait()` del candado.
- `ServicioConexionRig.CerrarConexionActualAsync`: reintenta soltar el PTT (3 veces) y comprueba el resultado antes de cerrar el puerto.
- `ServicioOperacionDigital`: la transmision FT8 suelta siempre el PTT en `finally` (sin token del llamante) y `DetenerTxAsync` corta el audio en curso.
- Tests: `Servicio.Tests/ControlRig/LiberacionGarantizadaPttTests.cs`.

## [Servicio] — 2026-11-26 — Rediseno de marca ETER en el Servicio local

### Anadido
- Misma identidad que la Web (ADR-036): `wwwroot/css/marca.css` (fuentes Oswald e Inter OFL locales, escalas Primer) y `wwwroot/css/diseno.css` (barra lateral de marca con isotipo y insignia EA4IPV, cabeceras de pagina con acento, tarjetas, tablas, formularios, botones, badges, barra de radio, paneles, graficos con paletas de datos por tema, estados vacio/carga/error, foco visible, movimiento reducido). Assets copiados a `wwwroot/img`, `wwwroot/lib/fonts` y favicon.
- `Views/Shared/_Isotipo.cshtml`; `_LayoutApp.cshtml` carga las hojas y muestra la marca; claves `Marca_*` es/en en `RecursoCompartido`.
- Tests: `Servicio.Tests/Apariencia/DisenoMarcaServicioTests.cs`.

## [Escritorio] — 2026-11-26 — Paneles de Herramientas, Emergencias, Servicios en linea, Correo y Estacion compartida

### Anadido
- Cinco pestanas nuevas en Escritorio (MVVM, sin logica en code-behind, estados vacio/carga/error, tokens de tema, nombres accesibles): **Herramientas** (14 calculadoras con el motor `DespachadorCalculos` en local, libreta de memorias con buscar/grupo/nueva/borrar/deshacer/aplicar a la radio con confirmacion fuera de licencia), **Emergencias** (modos con aviso y doble pulsacion para emergencia, canales, cola por estado, mensajes con listo/reintentar/cancelar/leido, procesar cola, sesion y formularios), **Servicios en linea** (estado y topes de fuentes, consulta de indicativo, calendario de concursos, POTA/SOTA con actualizar), **Correo Winlink** (estado de pasarela y transportes, carpetas, bandeja/cola, archivar/borrar/recuperar, iniciar y cancelar sesion con aviso legal y doble pulsacion) y **Estacion compartida** (miembros, pendientes, bloqueados, turno, tomar/devolver radio, corte local con confirmacion, invitaciones del SDR compartido con token de un solo uso).
- `ServicioLocal/ClienteApiLocal` (`IClienteApiLocal`, `ResultadoApi`, `JsonLector`): cliente generico de la API local del Servicio con sesion local automatica y la cabecera `X-Panel-Rig` en las ordenes; nunca lanza por fallo de red.
- `TextosPaneles` (es/en, sigue el idioma de `TextosEscritorio` en caliente), `PanelServicioBase`, `PanelesServicioViewModel` (parametro opcional de `VentanaPrincipalViewModel`) y registro en DI.
- Tests: `Escritorio.Tests/ViewModels/PanelesServicioTests.cs` (paridad de textos, claves de las vistas, cliente HTTP, y cada panel en vacio/carga/error/acciones). `TextosConfirmacionesTests` admite tambien las claves de `TextosPaneles`.

## [Web] — 2026-11-26 — Paridad Web/app: demostracion para anonimos y datos propios con sesion

### Anadido
- `ProveedorDatosDemoWeb` (determinista, en memoria, sin BD; reutiliza `MotorEscenarioDemo`) y `ServicioDatosWeb`: sin sesion = demo, con sesion = contactos propios, sin indicativo = estado vacio (nunca se mezcla).
- `/Operacion`: vista de solo lectura con frecuencia, modo, S-meter, waterfall (rampa del tema), decodificaciones y DX Cluster simulados, 7 escenarios; con sesion, estado del tunel, ultimos contactos y accesos a control remoto. `/Operacion/DatosDemo` (JSON).
- Banner "Datos de demostracion" (`_BannerDemo`) en Operacion, Logbook, Detalle, Mapa y Estadisticas; enlace Operacion en la navegacion; `RecursoDemoWeb` es/en; `demo.css`; `operacionDemo.js`.
- Tests: `Web.Tests/Demo/` (proveedor, servicio, controladores e integracion sin BD). Analisis: `docs/analisis/paridad-web-app.md`.

### Cambiado
- `LogbookController` y `EstadisticasController` (parametro opcional `IServicioDatosWeb`): ya no exponen los QSO de todos los usuarios; `Logbook/Detalle` solo abre contactos del visitante (demo o propios).

## [Web] — 2026-11-26 — Seguridad de cuenta: cambiar contrasena, verificar correo y restablecer

### Anadido
- `CuentaController`: `MiCuenta`, `CambiarContrasena`, `EnviarVerificacion`, `ConfirmarEmail` (GET muestra boton, POST confirma), `OlvideContrasena` y `RestablecerContrasena`. Tokens de Identity (Base64Url, caducidad `Email:CaducidadEnlaceHoras`=24, un solo uso). Sin revelar si el correo existe. No se exige verificacion para entrar.
- `IEnviadorCorreo` con `EnviadorCorreoSmtp` (`Email:Smtp`) y respaldo `EnviadorCorreoRegistro` (solo log del servidor). `LimitadorEnviosCorreo` por IP y por usuario/correo (por hora). El registro envia el enlace de verificacion de forma opcional (`Email:EnviarVerificacionAlRegistrar`).
- Tests: `Web.Tests/Cuenta/` (unitarios e integracion con InMemory). Textos es/en en `RecursoWeb`. Sin cambios de BD.

## [Seguridad] — 2026-11-26 — Correcciones H2 y H3 de la auditoria de seguridad

### Corregido
- **H2:** clave publica del actualizador como constante de compilacion (`ClavesPublicasActualizacion.Incrustadas`, vacia hasta publicar la clave real); el ajuste `ClavePublica` pasa a ser solo clave adicional; `PUT /api/plataforma/ajustes` ignora cualquier `ClavePublica` recibida; `Actualizaciones` (Url, ClavePublica, Canal, Modo) ya no se exporta ni se importa en paquetes de configuracion.
- **H3:** `RutaSatDump`, `RutaNec` y `Licencia*Aceptada` no viajan en paquetes (la vista previa avisa con `campo_local_ignorado`); la importacion de `extensiones` rechaza `.exe .dll .bat .cmd .ps1 .sh .so .msi` (y `.com .scr .vbs .lnk .dylib`, puntos/espacios finales y flujos `:`); `EjecutorHerramientaExterna` y `Configurar` de SatDump/NEC exigen un nombre de fichero de lista cerrada.
- Tests: `ServicioPaquetesSeguridadTests`, `ClavesPublicasActualizacionTests`, nuevos casos en `HerramientasExternasTests` y `PlataformaIntegracionTests`. El test del ejecutor con la herramienta `nec` usa ahora `nec2c.exe` (antes `herramienta.exe`, que la lista cerrada rechaza).

## [Seguridad] — 2026-11-26 — Correcciones H1, H4 y H5 de la auditoria de seguridad

### Corregido
- **H4:** `ServidorProxyRigctl` cierra la conexion si una linea parece HTTP (verbos, `HTTP/`, `Host:`, `Origin:`) o tras 3 lineas invalidas; no ejecuta nada del cuerpo.
- **H5:** Direwolf genera `AGWPORT 0` salvo `UsarAgw`; `GestorProcesoDirewolf` comprueba tras arrancar que KISS/AGW solo escuchan en loopback (lista de listeners inyectable), avisa y, con `AbortarSiPuertosExpuestos`, detiene el proceso.
- **H1:** API de QSO de la Web: lectura anonima sin `Notas`; crear, sincronizar y eliminar exigen la nueva politica `PropietarioDelSitio` (`Sitio:Propietarios`, vacia por defecto); tope de 500 QSO y `[RequestSizeLimit]` en el lote.

## [Pruebas hardware] — 2026-11-26 — Construccion de `prp-pruebas-hardware-real` (sin hardware real)

### Anadido
- **Herramienta `ra-pruebas`** (`tools/RadioAficionado.PruebasHardware`, ADR-020): ordenes `entorno`, `rig`, `ptt`, `sdr`, `movil`, `remoto`, `tnc`, `latencia`, `guiada`, `informe`, `supuestos`, `anadir-pendientes`, `exportar`, `verificar-sello` y `catalogo`; modificadores `--simulado`, `--solo-lectura`, `--larga`, `--transmitir`; codigos de salida 0 a 4; mensajes es/en (`Traductor`); sin paquetes nuevos.
- **Catalogo de 43 pruebas con identificador estable** (`HW-ENT`, `HW-RIG`, `HW-PTT`, `HW-SDR`, `HW-MOV`, `HW-E2E`, `HW-TNC`): las 38 del PRP mas `HW-PTT-07`, `HW-E2E-05`, `HW-RIG-10` (larga duracion), `HW-TNC-01` y `HW-TNC-02`. Estados superada, fallada, no_probada y cancelada; "no probada" nunca cuenta como superada; resumen con semaforo `[VERDE]`, `[AMBAR]`, `[ROJO]`, `[SIMULADO]` y porcentaje confirmado.
- **Seguridad de la transmision:** `PermisoTransmision` (orden, variable `RA_HW_PERMITIR_TX`, aviso de carga artificial y licencia, confirmacion escrita y segunda frase en las excepciones), `GuardiaTransmision` (2 s, tope duro de 12 s, liberacion en `finally` con reintentos y verificacion), `CoordinadorPttDePrueba` sobre `ICoordinadorPtt` con `ISalidaPtt` (CAT, DTR, RTS, CM108 y pin con los controladores del producto).
- **Verificador de entorno** (Hamlib, puertos, SoapySDR, Android, virtualizacion) en menos de 10 s con instrucciones por sistema; mediciones de latencia (mediana, percentil 95, "no concluyente" con menos de 50 muestras, aviso de regresion de mas del 20 %); fallos guiados con espera creciente; prueba de larga duracion; verificacion del SDR (muestras perdidas estimadas, desviacion en ppm, grabacion y reproduccion de capturas IQ).
- **Simuladores:** radio (modelo tipo Dummy con fallos inyectables), SDR (tono, ruido, ppm y perdida de bloques), TNC KISS en memoria con codec KISS, controlador de PTT; `IReloj` virtual para comprimir el tiempo.
- **Informes:** filtro de secretos (claves, tokens, IP, correos, indicativo), informe JSON y Markdown con sello SHA-256, bloque para `PENDIENTES.md`, `anadir-pendientes` solo-anadir verificado byte a byte, paquete `.zip` sin registros, ficha de compatibilidad por modelo, matriz de supuestos generada desde `PENDIENTES.md`.
- **Pruebas:** `tests/RadioAficionado.Hardware.Tests` con `FactHardwareAttribute` y `[Trait("Category","Hardware")]` (se saltan sin dispositivo con el `HW-*` en el motivo): 264 pruebas, 257 pasan y 7 se saltan sin hardware.
- **Scripts y guias:** `scripts/pruebas-hardware/` (`entorno`, `android-emulador`, `web-local`, `datos-movil`, en PowerShell y bash) y `docs/guias/` (`pruebas-hardware`, `radio-real` con anexo de Raspberry Pi, `transmision-carga-artificial`, `sdr-real`, `emulador-android`, `simulador-ios`, `extremo-a-extremo`, `listas-de-comprobacion`, `estado-entorno`); spec viva `docs/specs/pruebas-hardware.md`.
- `RadioAficionado.slnx` (dos proyectos), `.gitignore` (`pruebas-hardware/resultados/`) y `ci.yml` (`workflow_dispatch` y job manual `ios-simulador`, no ejecutado).

### Notas
- No se modifico codigo del producto. NO se probo con radio, SDR, TNC, emulador, telefono ni Mac reales: cada `HW-*` esta en `PENDIENTES.md`; deuda en `DEUDA.md`.

## [i18n] — 2026-11-26 — Cierre de `prp-i18n-web`: nombres de radio, Escritorio, Movil y puertas de paridad

### Anadido
- `NombresRadio` (`Compartido/Idiomas`) con datos embebidos `nombres-radio-{es,en}.json`: modos, bandas en palabras ("40 metros" / "40 meters"), categorias de banda, continentes y 221 entidades DXCC; respaldo idioma, ingles, espanol, codigo. Usado en estadisticas de la Web (bandas, modo mas usado, continentes), `DxccApiController` del Servicio y roster y DXCC de Escritorio.
- `TextosEscritorio` + `Recursos/textos-escritorio-{es,en}.json` (253 claves): todas las vistas AXAML de Escritorio (303 textos y nombres accesibles) enlazan con `{Binding [Esc_...], Source={x:Static txt:TextosEscritorio.Instancia}}`; cambio de idioma en caliente desde la configuracion; los nombres accesibles deducidos ("Lo TW usuario") pasan a un espanol correcto y a ingles.
- Movil: 27 claves nuevas en `TextosMovil` y `Textos` en los paneles de Logbook, Mapa y Propagacion (compartido con la ventana principal).
- Puertas: `ParidadRecursosPropiosTests` (todos los `Recurso*` de Servicio y Web por descubrimiento), `EscanerBloquesDeCodigoTests` (cadenas en `switch` de Razor), `TextosEscritorioTests`, `TextosPanelesMovilTests`, `NombresRadioTests`, `NombresRadioCoberturaTests`, `EstadisticasNombresLocalizadosTests`.
- ADR-035.

### Corregido
- `Plat_Cod_Formato` y `Plat_Cod_formato` (solo diferian en mayusculas: el compilador de recursos descarta una): la de la URL del webhook pasa a `Plat_Cod_UrlFormato` (el script la mapea desde el motivo `Formato`).
- Regiones ITU fijas en espanol en `Cuenta/Perfil.cshtml` y `Operadores/Perfil.cshtml` ("ITU Region N", "— Europa, Africa...") pasan a recursos es/en.
- Falso positivo del escaner de literales con la direccion de ejemplo `http://192.168.1.10:8080/hook` (las URL de ejemplo no son texto traducible).

### Propuestas de borrado (Art. 5, NO ejecutadas)
- `EstadisticasController.NombresContinentes` (Web) queda sin uso (ahora `NombresRadio.Continente`).

## [Plataforma] — 2026-11-26 — Paquetes, copias con restaurar, credenciales locales, OpenAPI, CLI, diagnostico, extensiones, actualizador, telemetria y webhooks (PRP `prp-plataforma-accesibilidad`, Fases 0 a 4 y 7 a 9)

### Anadido
- Paquetes de configuracion portables: `ServicioPaquetes` (zip con manifiesto, sumas SHA-256, areas cerradas, vista previa, copia previa y reversion completa, esquema posterior parcial, tope de 200 MB), `CifradorFrasePaso` (PBKDF2 600000 + AES-GCM), fuentes de secretos (`FuenteSecretosClaveLocal`, `FuenteSecretosFicheros`); los secretos no salen salvo peticion expresa con frase de paso y un paquete sin secretos conserva los locales del destino.
- Copias: `IRestauradorBackup` implementado por `ServicioBackup` (clase parcial; manifiesto de sumas por copia, verificar, restaurar total o parcial tras una copia previa, retencion), `PoliticaRetencionCopias` (diarias, semanales, mensuales), `PlanificadorBackups` con bloqueo de fichero y tarea `ServicioPlanificadorBackups`.
- Carpeta de datos configurable: `ResolutorCarpetaDatos` (entorno, puntero, modo portable) y `BloqueoCarpetaDatos`; `ServicioAjustesPlataforma` (`plataforma.json`); `RegistroAuditoriaConfig` (`auditoria-config.jsonl`).
- Acceso local protegido: `AlmacenCredencialesLocales` (permisos `lectura`, `escritura-log`, `control`, `config`; revocacion inmediata), `PoliticaPermisosApi`, `CredencialLocalMiddleware` (`/api/*`, `Sec-Fetch-Site`), `ServicioSesionLocal` y `SesionLocal` (el Escritorio la usa en `ClienteSeguimientoServicio`).
- Interfaz documentada: `GeneradorOpenApi` (OpenAPI 3.0.3 desde MVC y los comentarios XML, sin paquetes), `/api/docs/openapi.json`, visor local `/documentacion-api/`; `GenerateDocumentationFile` en el Servicio; linea base `docs/api/sin-documentar-baseline.txt` (vacia).
- API `/api/plataforma/*` (paquetes, copias, auditoria, salud, diagnostico, credenciales, ajustes, carpeta de datos, extensiones, actualizaciones, telemetria y webhooks) y pantalla **Plataforma** (`PlataformaController`, vista, `plataforma.js`, recurso `RecursoPlataforma` es y en).
- `RadioAficionado.Cli` (`radioaficionado-cli`): estado, contactos, ADIF, copia, configuracion, diagnostico, credencial y herramientas del mantenedor; salida JSON, codigos de salida 0 a 9, es y en; proyecto `RadioAficionado.Cli.Tests`.
- Diagnostico: `SaneadorDiagnostico` (campos secretos, patrones, secretos conocidos y rutas con el usuario) y `ServicioDiagnostico` (vista previa, paquete y salud del sistema).
- Extensiones: `ManifiestoExtension`, `GestorExtensiones` (solo datos y procesos externos, permisos concedidos y revocables fuera de la carpeta de la extension, credencial por extension).
- Actualizador: `FirmadorManifiesto` y `VerificadorFirmaActualizacion` (ECDSA P-256), `ServicioActualizaciones` (carpeta paralela, puntero `actual.json`, reversion por arranque), `FuenteActualizacionesAjustes` (carpeta local o HTTPS, sin redirecciones); desactivado y sin servidor por defecto.
- Telemetria (`ServicioTelemetria`, `DestinoTelemetriaHttp`) desactivada por defecto con vista previa y borrado; webhooks (`EmisorWebhooks`, `FirmaWebhook`, `ValidadorDestinoWebhook`, `ServicioWebhooksEventos`) solo a direcciones locales con firma HMAC, reintentos y pausa. En demo ninguno envia nada (inventario `InventarioSalidasMundoReal`).
- Documentacion: ADR-032, ADR-033 y ADR-034, actualizacion de ADR-007, `docs/specs/plataforma.md`, guias `cli.md`, `extensiones.md` y `actualizador-publicacion.md`, `ARQUITECTURA.md` (proyecto `Cli`).

### Cambiado
- `ServicioBackup` pasa a clase parcial e `IRestauradorBackup` (sin quitar ningun metodo); cada copia nueva lleva `manifiesto-copia.json`.
- Los clientes que no son un navegador necesitan credencial para `/api/*` (modo `exigir` por defecto; ajustable en la pantalla Plataforma).

### Corregido
- Prueba ajena `BaseServiciosExternosTests` (valor sembrado `S3creto` que el escaner de secretos del repositorio detectaba): ahora `S3cretoEjemplo`, el mismo comportamiento comprobado.

## [Temas] — 2026-11-26 — Componentes, recorrido, temas especiales y propios, programacion, simulador e informe (PRP `prp-sistema-temas-ux`, Fases 5 a 8)

### Anadido
- Catalogo: temas `sala-nocturna` (solo tonos rojos tenues) y `proyector` (texto +25 %, brillo alto); `DefinicionTema.EscalaTexto` y `Propio`; `CatalogoTemas.FiltrosPermitidos` y `EsTemaConcreto`.
- Temas propios: `ArchivoTemaPropio` (exportar e importar como fichero de solo datos: suma SHA-256, colores `#rrggbb`, filtro por nombre, 64 KB, contraste AA), `RegistroTemasPropios`, `ExportadorTemaCss.HojaConPropios`; Servicio: `ServicioApariencia`, `AparienciaApiController` (`/api/apariencia/programacion`, `.../ahora`, `.../temas/importar`, `.../temas/exportar/{id}`, `.../temas/propios`, `.../temas/informe-contraste`) y `/temas/avisos-licencias` (Servicio y Web).
- Programacion del tema por hora o puesta de sol: `ProgramacionTema`, `CalculadorSolar`, `ConversorLocalizador`; el layout escribe el tema programado sin parpadeo y `RaProgramacion` consulta cada minuto.
- Componentes web (dentro de `temas.css` y `ra-temas.js`): `RaEstados` (vacio, carga, error), `RaVistaPrevia` (confirmar o deshacer), `RaSimulador` (protanopia, deuteranopia, tritanopia; matrices en `SimuladorDaltonismo`), tarjetas, avisos y tablas.
- Servicio: pantallas Apariencia y Muestrario de componentes, recorrido inicial saltable (`_Recorrido.cshtml`, `recorrido.js`), enlace en el menu; recursos `RecursoApariencia` (es y en) y `RecursoTemasWeb` (Web); nombres de los dos temas nuevos en `RecursoCompartido` y `RecursoWeb` (es y en).
- Escritorio: `ControlEstado` (vacio, carga, error), `ZoomInterfaz` y deslizador de tamano de texto (100 a 200 %) en Configuracion; `EscalaInterfaz`, `EstadoPantalla` y `DescriptorEstadoPantalla` en Compartido.
- `InformeContraste` (informe por tema; la bateria lo genera) y `docs/informes/contraste-temas.md`; `NOTICES.md` embebido y avisos del simulador y del calculo solar.
- Documentacion: ADR-031, secciones de las Fases 5 a 8 en `docs/specs/interfaz-temas.md` y en `ARQUITECTURA.md`.

### Cambiado
- Reutiliza la accesibilidad (ADR-029): texto, densidad, movimiento, atajos, "?" y paleta siguen en un solo sitio; Apariencia enlaza a Accesibilidad.
- `TemasController` (Servicio): la hoja de estilo incluye los temas propios (ETag nuevo al importar o quitar).
- Tests existentes: `CatalogoTemasTests` (10 temas) y colecciones `RegistroTemasPropios` en `TemasControllerTests` y `TemasIntegracionTests` (el registro es estatico).

### Sin cambios de base de datos

### Tests
- Compartido: `TemasExtraTests`, `ArchivoTemaPropioTests`, `ProgramacionYSimuladorTests`, `ConversorLocalizadorTests`, `EscalaYEstadoTests`. Servicio: `ServicioAparienciaTests`, `AparienciaIntegracionTests`, `AparienciaRecursosTests`. Escritorio: `ConfiguracionViewModelTamanoTextoTests`.
- Fallos ajenos a esta fase vistos en la misma pasada: `Plataforma*` (Servicio), `InventarioSalidasMundoRealTests` (`EmisorWebhooks`), `Web.EscanerLiteralesTests` (vista Plataforma), `Web.UnidadDeTrabajoIdentidadTests`, `Compartido.ArquitecturaDeDependenciasTests` (proyecto `Cli` sin reglas), `RepositorioSinSecretosTests`, `Escritorio.PanelRigViewModelServicioTests` y `TextosConfirmacionesTests`.

## [Confirmaciones] — 2026-11-26 — Estado de confirmaciones en la Web (opcional) y cierre documental (PRP `prp-confirmaciones-qso`, Fases 7 y 8)

### Anadido
- `SincronizadorConfirmaciones` + `EstadoSincronizacionConfirmaciones` (memoria de huellas) y `PuertaConfirmacionesWebHttp`: envian a la Web solo el estado por contacto y servicio (nunca credenciales ni ADIF), en lotes de 200, solo novedades, con reintento de los contactos que la Web aun no tiene, sin lanzar ante fallos de red y sin enviar en modo demo. HTTPS obligatorio (salvo localhost) y clave del relay en `X-Api-Key`. Desactivado por defecto (`ConfiguracionConfirmacionesGuardada.SincronizacionWeb`).
- `EjecutorAutomatizacionConfirmaciones`: paso opcional de sincronizacion con la Web (respeta el intervalo, minimo 5 minutos); con todo desactivado el ciclo sigue sin hacer ninguna llamada.
- Servicio: `SincronizacionWebConfirmacionesApiController` (`/api/confirmaciones/web/estado`, `PUT ajustes`, `POST sincronizar?forzar=`; cabecera del panel en lo que cambia estado).
- Web: `ConfirmacionesWebApiController` (`POST /api/confirmaciones/sincronizar`, solo clave de API; acepta un estado solo si el contacto es del dueno de la clave, idempotente, mismo resultado para contacto ajeno e inexistente), `EstadoConfirmacionesViewComponent` + bloque en el detalle del logbook privado (texto, simbolo y clases del tema; se omite si la tabla no existe), recurso propio `RecursoConfirmacionesWeb` (es y en).
- `RegistroConfirmacion.CrearDesdeFotoRemota` y `AplicarFotoRemota`; contratos `RegistroConfirmacionRemoto`, `SolicitudConfirmacionesWeb`, `RespuestaConfirmacionesWeb`, interfaces `IPuertaConfirmacionesWeb` e `ISincronizadorConfirmaciones`.
- `InventarioSalidasMundoReal`: entrada `PuertaConfirmacionesWebHttp`.
- Documentacion: ADR-030, spec viva `docs/specs/confirmaciones.md` (sustituye las tres carencias de la linea base), runbook `docs/migraciones/postgres-confirmaciones-web.md` (NO ejecutado), ARQUITECTURA, ESTRUCTURA y SCHEMA.

### Cambiado
- `ConfiguracionServicios`: registro de `EstadoSincronizacionConfirmaciones` (singleton), `IPuertaConfirmacionesWeb` (cliente tipado sin registro de peticiones) e `ISincronizadorConfirmaciones` (con ambito).
- `Views/LogbookPrivado/Detalle.cshtml`: bloque de confirmaciones antes de los metadatos.

### Sin cambios de base de datos
- No hay migracion nueva: `registros_confirmacion` ya esta en la linea base de EF de Postgres (no aplicada). `has-pending-model-changes` de Postgres da "pendientes" por cambios de OTROS PRP (p. ej. el CHECK de servicio del modelo incluye `Qrz`, `HamQth` y `Webhook`; la linea base no); no se genero ni modifico ninguna migracion.

### Tests
- Nuevos: `SincronizadorConfirmacionesTests` (sincronizador, puerta HTTP, ciclo automatico y DI), `FotoRemotaConfirmacionTests`, `ConfirmacionesWebApiControllerTests` (endpoint y componente de vista) y `SincronizacionWebConfirmacionesApiControllerTests`. Verdes: Infraestructura (Confirmaciones) 304, Web 491 de 492, Servicio (Confirmaciones y Demo).
- Fallos ajenos a esta fase vistos en la misma pasada: `Web.UnidadDeTrabajoIdentidadTests` (`SaveChanges` en `RepositorioEstacionCompartidaEf`), `Dominio.ContratosFase4RigTests` (`TipoComandoRig`), `Infra.EsquemaPostgresTests` (modelo con cambios pendientes de otros PRP), `Infra.MotorExternoTests`, `Infra.ControladoresHardwarePttTests`, `Infra.GrabacionIqTests`, `Servicio.InventarioSalidasMundoRealTests` (`EmisorWebhooks`) y `Escritorio.TextosConfirmacionesTests` (`Conf_Servicio_Qrz`).

## [Hamlib] — 2026-11-26 — Proxy rigctl compatible con NET rigctl (modelo 2)

### feat: `\dump_state`, `\chk_vfo`, `\dump_caps`, `\get_powerstat` en `ServidorProxyRigctl`
- `Servicio/ControlRig/RespuestasHamlibEstaticas.cs`: tabla fija y conservadora (protocolo 1) tomada de la salida real de `rigctld -m 1` (Hamlib 4.6.1, copia de WSJT-X, solo lectura); sin funciones, niveles ni parametros anunciados.
- Nuevas ordenes de solo lectura: `s`/`\get_split_vfo`, `j`/`\get_rit`, `z`/`\get_xit`. Las ordenes que cambian la configuracion siguen rechazadas (`RPRT -9`).
- Tests: `Servicio.Tests/ControlRig/ServidorProxyRigctlDumpStateTests.cs` (14, con cliente TCP que replica `netrigctl_open`).

## [Accesibilidad] — 2026-11-26 — Auditor de accesibilidad, atajos reasignables, anuncios para lector, voz y bajo consumo (PRP `prp-plataforma-accesibilidad`, Fase 6 y parte de la 5; las demas fases del PRP NO se construyeron)

### feat: accesibilidad transversal de la app de casa y comprobacion automatica
- Compartido (`Accesibilidad/`): `AuditorAccesibilidad` (vistas Razor AX01-AX19 y CSS CSS01-CSS03), `AuditorAccesibilidadAxaml` (AXA00-AXA07), `LimitadorAnuncios`, `NormalizadorAtajo`, `GestorAtajos` (esquemas, conflictos, reservas, exportar e importar), `PreferenciasAccesibilidad`, `PerfilConsumo`, `DescriptorEstado`.
- Servicio: `ServicioPreferenciasAccesibilidad` (`accesibilidad.json`, escritura atomica), `AccesibilidadApiController` (`/api/accesibilidad`), pantalla `/Accesibilidad/Index` (tamano de texto, densidad, movimiento, anuncios, voz, bajo consumo, atajos con captura y conflictos), `accesibilidad.js` (anuncios con limitador, voz, atajos, ayuda con `?`, paleta con Ctrl+K), `accesibilidad.css`, `RecursoAccesibilidad` (es y en).
- Diseno comun (`_LayoutApp`): salto al contenido, `<main>`, regiones vivas, `aria-label` en navegacion y botones del menu, nombre accesible en el waterfall con resumen de texto, `data-consumo`. Web publica: salto al contenido y `RecursoAccesibilidadWeb`.
- Docs: ADR-029.
- Tests: `Compartido.Tests/Accesibilidad/` (166), `Servicio.Tests/Accesibilidad/` (51, con HTML renderizado de 11 pantallas).

### fix: hallazgos del primer escaneo (cambios minimos, nada borrado)
- 51 errores de vistas Razor (controles sin etiqueta, lienzos sin equivalente, tablas sin cabecera ni nombre), 2 de CSS (foco eliminado en `.tx-libre` y `.herramienta-campo input`) y 86 de AXAML (campos y botones sin nombre en 13 vistas del Escritorio y 1 del movil).
- `operacion.js`: cede los atajos al motor reasignable; en un campo de texto actuan Escape, F1-F12 y Ctrl/Alt (antes se ignoraba todo); `aria-pressed` en PTT; ganchos de conexion, decodificacion y espectro.

## [Servicios en linea] — 2026-11-26 — Indicativos, calendario, spots POTA y SOTA, premios adicionales y alertas (PRP `prp-servicios-en-linea`, construido con servidores falsos locales)

### feat: consulta de indicativos (QRZ, HamQTH), calendario de concursos, spots unificados, premios IOTA, WPX, Marathon, POTA y SOTA, alertas ampliadas y webhook
- Dominio (`ServiciosLinea/`): `FuenteServicioLinea`, `RespuestaFuente<T>`, `AjustesServiciosLinea` (sin secretos, todo desactivado), `DatosIndicativo`, `EntradaCalendarioConcurso`, `SpotActivacion`/`SpotUnificado`, `ReferenciaPremioQso` con validador de formatos, `ExtractorPrefijoWpx`, `DefinicionPremio`/`ProgresoPremio`, `ReglaNotificacion`, contratos de push y webhook. `ServicioExterno` gana `Qrz`, `HamQth` y `Webhook` y `TipoAlerta` cinco valores, todos al final.
- Aplicacion (`ServiciosLinea/`): `PuertaDeSalida`, `LimitadorDeRitmo`, `InterruptorDeCircuito`, `RegistroEstadoFuentes`, `EjecutorFuente`, `ServicioConsultaIndicativos` (cadena, cache, tope, circuito), `AutocompletadoContacto`, `GestorCredencialesServiciosLinea`, `ServicioEnriquecimientoLogbook`, `ServicioCalendarioConcursos`, `GeneradorIcalendario`, `ServicioSpotsUnificados`, `ExportadorSpotsCsv`, `MotorPremios`, `ServicioNotificaciones`, `ServicioEntregaPush`, `ServicioPaqueteSinConexion`, filtros guardados.
- Infraestructura (`ServiciosLinea/`): `ClienteQrz`, `ClienteHamQth`, `ClienteCalendarioWa7bnm`, `ClienteCalendarioIcs`, `ClientePotaSpots`, `ClienteSotaSpots`, `NotificadorWebhook`, `ProveedorPushSimulado`, almacenes JSON (configuracion, cache, copias, referencias), `MotorPremiosRecargable` con `premios.json` incrustado (todas las reglas no verificadas), `CatalogoIota` local, `AdifReferenciasPremio` (IOTA, CQZ, POTA_REF, SOTA_REF), `OrigenEnriquecimientoLogbook` y `AgregarServiciosEnLinea`.
- Servicio: `ServiciosLineaApiController` (`/api/servicios-linea/*`), segundo plano de spots y calendario, pantalla `/Operacion/ServiciosLinea` (7 pestanas, i18n es y en, solo tokens de tema), `serviciosLinea.js` y `serviciosLinea.css`.
- Docs: `docs/specs/servicios-en-linea.md`, ADR-027 y ADR-028.

### cambios en codigo existente (minimos, nada borrado)
- `ServicioExterno` y `TipoAlerta`: valores nuevos al final. `Qso`: metodo `CompletarLocalizadorSiVacio`. `ClienteDxClusterTelnet`: parametro opcional `spotsUnificados` (su comportamiento no cambia). `InventarioSalidasMundoReal`: 7 salidas nuevas. `Program.cs`, `_LayoutApp.cshtml` y `OperacionController`: registro, enlace de menu y accion. Recursos: `Conf_Servicio_Qrz`, `_HamQth` y `_Webhook` en `RecursoCompartido` (es y en) y en `ClavesConfirmaciones`.

## [Estacion compartida] — 2026-11-26 — Estacion remota compartida con roles, cuotas y turnos (PRP `prp-estacion-compartida-roles`, fases 0 a 8 sin hardware)

### feat: invitaciones, roles, limites por licencia, turnos, cuotas, reservas, corte y registro encadenado
- Dominio (`EstacionCompartida/`): roles y permisos (incluido `EscucharSdr`), limites y cuotas, entidades, `CalculadorLimitesEfectivos`, registro encadenado con verificador, contratos de turnos.
- Aplicacion: `ServicioEstacionCompartida`, `ServicioReservas`, `ServicioRegistroActividad`, repositorio en memoria.
- Infraestructura: `GeneradorQr` propio, `LibroEstacion` (CSV y ADIF con `OPERATOR`), `ProveedorInvitacionesSdrEstacion` (sustituye al minimo por defecto) y almacenes de invitaciones.
- Servicio: `PoliticaEstacionLocal` firmada, `ArbitroTurnosEstacion`, `ContadoresCuotaEstacion`, `GuardiaTerceros`, `VigilanteEstacion` (SWR, cuotas, identificacion), `GestorParesWebRtc`, API y pantalla locales (aprobar, bloquear, corte, presencia, tomar la radio).
- Web: 6 tablas en el contexto de identidad (migracion preparada, NO aplicada), `RepositorioEstacionCompartidaEf`, grupos de hub por estacion y permiso, `NotificadorEstacionHub`, presencia y mantenimiento periodicos, controlador y vistas es/en con tokens de tema.
- Compartido: `ComandoRemotoRig.ActorId` y `EstacionId` (compatibles), 8 tipos de comando nuevos al final, DTO de politica, eventos y avisos.
- Docs: `docs/specs/estacion-compartida.md`, ADR-025 y ADR-026, `docs/migraciones/postgres-estacion-compartida.md`.

### cambios en codigo existente (minimos)
- `ServicioComandosRemotosRig`: parametro opcional `terceros`; las ordenes con actor pasan por la guardia y sin ella se rechazan; el limite y la auditoria usan al actor.
- `CoordinadorPtt`: gancho opcional `AntesDeActivar` (prioridad del propietario). `ServicioSdr` y `ConfiguracionSdrServicio`: aceptan `IProveedorInvitacionesSdr` (`Sdr:Invitaciones=minimo` conserva el anterior).
- `HubRelayRig` y `HubTunelServicio`: parametros opcionales y metodos nuevos; `Sanear` borra `ActorId` y `EstacionId` del cliente.

## [Demo] — 2026-11-26 — Modo demo y sesiones (PRP `prp-modo-demo-grabacion`, fases 0 a 5 y 7, y la 6 sin panel de Escritorio)

### feat: radio, audio y libro simulados, banda sintetica, estaciones virtuales y aislamiento total
- Dominio (`Demo/`): `ModoAplicacion`, `EscenarioDemo`, `ConfiguracionDificultad`, `PerfilMedidoresDemo`, `FalloRadioDemo`, `EventoSesion`, `ManifiestoSesion`, `IServicioModoDemo`, `IParticipanteModoDemo`, `IGeneradorSenalSintetica`, `IGrabadorSesion`, `IRepositorioSesiones` e `InventarioSalidasMundoReal`.
- Aplicacion (`Demo/`): `MotorEscenarioDemo` (determinista por semilla; 7 escenarios predefinidos), `ReaccionEstacionVirtual` (secuencia FT8 y FT4), `ValidadorSesion` y `MigradorSesion` (0.9 a 1.0), `AnonimizadorSesion`, `ProveedorTiempoSesion`, `UtilidadesSesion`, `ClaveKiosco`.
- Infraestructura (`Demo/`): `ControlRigSimulado` (con fallos), `DecoradorMedidoresDemo`, `PipelineAudioSimulado`, `RepositorioQsoDemo`, `GrabadorSesionEnDisco` y `BufferCircularSesion`, `ContenidoZipSesion`, `RepositorioSesionesEnDisco` (recuperacion, importacion segura, cuota), `ReproductorSesion`, `ExportadorSesion` (archivo unico, ADIF, estilo WSJT-X), `ReprocesadorSesion` (sesiones doradas con el comparador de calidad).
- Nativo.ModosDigitales: `GeneradorSenalSintetica` (audio FT8 con ruido calibrado, sobre `ft8code` opcional).
- Servicio: `ServicioModoDemo` (conmutador), `EstadoModoDemo`, `PipelineAudioConmutable`, `RepositorioQsoConmutable`, `ServicioSesiones`, `ServicioKiosco`, `FiltroModoDemo`, `DemoApiController` (`/api/demo/*`), pantalla `/{cultura}/Operacion/Demo` con tutorial, aviso permanente `SIMULADO` en todas las pantallas, `RecursoDemo` es y en, `demo.js`, `demoAviso.js`, `demo.css`.
- Compartido: `EstadoRigRemotoDto.Simulado` (aditivo, compatible hacia atras).

### cambios en codigo existente (minimos y con la ruta real intacta)
- `ServicioConexionRig`: `ActivarControlSimuladoAsync`, `DesactivarControlSimuladoAsync` y rechazo de conectar el radio real durante la demo.
- Parametro opcional `IServicioModoDemo?` en `ClienteRelaySignalR` (calla, marca y rechaza ordenes), `ClienteDxClusterTelnet`, `ProcesadorMensajesUdp`, `ServicioAutomatizacionWavelog`, `BucleAutomatizacionConfirmaciones` y `ServicioPacket`; `HubDecodificaciones` recibe las decodificaciones simuladas; `Program.cs` (una linea y su `using`), `OperacionController` (accion `Demo`), `_LayoutApp.cshtml` (aviso, estilo, script y entrada de menu).
- Test existente ampliado: `ContratosJsonTests.EstadoRigRemotoDto_ConservaLosCamposQueLeeElRelayDeLaWeb` incluye el campo nuevo `simulado`.

### Docs
- `docs/specs/modo-demo-sesiones.md`, `docs/adr/ADR-024`, `docs/referencia/formato-rasesion.md`, `ARQUITECTURA.md`, `ESTRUCTURA.md`, `PENDIENTES.md`, `DEUDA.md`, `docs/prp/ROADMAP.md`.

## [Emergencias] — 2026-11-26 — Modo emergencia EmComm (PRP `prp-emergencias`, fases 0 a 6 sin tablet, impresora, organizacion ni Winlink/APRS reales)

### feat: formularios, mensajes con cola, registro de red, modos, acceso por PIN, intercambio y retencion
- Dominio (`Emergencias/`): `DefinicionFormulario` y `CampoFormulario` (solo datos), `MensajeEmergencia`, `SesionRed`, `CheckInRed`, `EntradaTrafico`, `EntregaMensaje`, `DispositivoAutorizado`, `ConfiguracionEmergencias`, `ICanalDeEnvio`, `IRepositorioEmergencias`, `IControlTareasSecundarias`, `IRegistradorContactoEmergencia`.
- Aplicacion (`Emergencias/`): `ValidadorDefinicionesFormulario` (analizador manual, linea y motivo, sin regex de usuario), `ValidadorMensajeEmergencia`, `FormulariosDeFabrica` (9 con fuente), `ServicioFormularios`, `ServicioMensajesEmergencia`, `ColaMensajes` (solo canales automaticos, espera creciente, pausa, ejercicio con confirmacion), `ServicioRedEmergencia` (ICS-309 derivado, logbook opcional), `GeneradorLecturaVoz`, `ServicioModoEmergencia`, `ServicioRetencion`, `CanalWinlink` (usa `IEncoladorCorreo`), `CanalAprs`, `RecepcionDesdeCorreo`, `SobreIntercambioEmergencias`.
- Infraestructura (`Emergencias/`): `ContextoEmergencias` (solo SQLite) y `RepositorioEmergencias` (numeracion transaccional, cifrado en reposo con el `IProtectorDatosLocales` de Winlink), `CifradorEmergencias`, canales manuales (`CanalPaqueteFichero`, `CanalImpresion`, `CanalLecturaVoz`), `ExportadorEmergencias` (JSON con huella, CSV protegido, HTML imprimible), `ImportadorPaquete`, `GestorPinDispositivos` (PBKDF2 con sal, bloqueo, caducidad, revocacion), `FuenteBackupEmergencias` (usa el punto de extension `IFuenteBackup`).
- Infraestructura.Sqlite: `ConfiguracionEmergenciasSqlite` y migracion revisada `InicialEmergencias` (`MigracionesEmergencias/`, historial `__historial_emergencias`).
- Servicio: `EmergenciasApiController` (`/api/emergencias/*`), `EmergenciasController` y pantalla Razor (formularios, cola, red, canales, intercambio, ajustes; vanilla JS, tokens de tema, es y en con `RecursoEmergencias`), `HubEmergencias`, `AccesoEmergenciasMiddleware` (PIN y lista cerrada de rutas), `ServicioReenvioEmergencias` (cola cada 5 s), `ControlTareasSecundarias`, `PuenteAprsEmergencias`, `RegistradorContactoEmergencia`, entrada de menu.
- `ProteccionLocalMiddleware` respeta la marca de peticion ya validada por el middleware de emergencias (cambio minimo).
- ADR-023. Spec viva `docs/specs/emergencias.md`.
- Fix durante la construccion: `InicializadorEmergencias` crea la carpeta de datos antes de migrar (SQLite no la crea).

## [Winlink] — 2026-11-25 — Correo de radio con buzon propio y pasarela Pat (PRP `prp-winlink`, fases construibles sin cuenta, Pat, TNC ni modem reales)

### feat: buzon, formato de mensaje, sesiones, credenciales protegidas y pantalla
- Dominio (`Correo/`): `MensajeCorreo`, `AdjuntoCorreo`, `SesionCorreo`, `PlantillaCorreo`, `ContactoCorreo`, `ConfiguracionCorreo`, enumerados de carpeta, estado, transporte y resultado; interfaces `IRepositorioCorreo`, `IPasarelaCorreo`, `ICodecMensajeB2f`, `IEstimadorEnvio`, `IEncoladorCorreo`, `IProtectorDatosLocales`, `IFuenteBackup`. `ServicioExterno.Winlink`.
- Aplicacion (`Correo/`): `ServicioBuzon` (borradores, cola con aviso de tamano, responder y reenviar con cita, papelera recuperable, importacion sin duplicados, exportar e importar B2F, plantillas de fabrica en es y en, libreta), `ServicioSesionCorreo` (comprobaciones previas, credenciales, reserva de la radio, una sesion a la vez, liberacion garantizada, bitacora), `EstimadorEnvio`, `PlanificadorSesiones`, `EncoladorCorreo`, `InformeDiagnosticoCorreo`.
- Infraestructura (`Correo/`, `Seguridad/`): `CodecMensajeB2f`, `ContextoCorreoRadio` (solo SQLite, WAL y sincronizacion completa) y `RepositorioCorreo` (cifrado en reposo, busqueda sin tocar blobs), `CifradorBuzon`, `ProtectorDatosLocales` (AES-GCM, clave exportable con frase de paso), `PasarelaPat` (carpeta privada por sesion, configuracion temporal borrada siempre, salida sin contrasena, limpieza de huerfanos al arrancar), `EjecutorProcesoExterno`, `VerificadorEjecutable` (huella SHA-256), `ServidorB2fSimulado` y `PasarelaSimulada`, `FuenteBackupCorreo`, `CarpetaPrivada`.
- Infraestructura.Sqlite: `ConfiguracionCorreoSqlite` y migracion revisada `InicialCorreo` (`MigracionesCorreo/`, historial `__historial_correo`).
- Servicio: `CorreoApiController` (`/api/correo/*`, solo loopback y sin cabeceras de reenvio, contrato de errores 400/403/404/409/413/502/503), `CorreoController` y pantalla Razor (bandeja, redaccion con autoguardado y estimacion, plantillas, libreta, sesiones, ajustes; vanilla JS, tokens de tema, es y en con `RecursoCorreo`), `HubCorreo`, sesiones programadas solo por Internet, notificaciones, `ArranqueCorreo` con degradacion elegante.
- `ServicioBackup` gana el parametro opcional de fuentes adicionales (comportamiento original intacto, con tests).

### fix / cambios en codigo compartido (minimos)
- `RegistroConfirmacionConfiguracion`: `Winlink` excluido de la restriccion CHECK (como `RelayWeb` y `AprsIs`) para no cambiar el modelo ya migrado. `Conf_Servicio_Winlink` en los recursos compartidos y en `TextosConfirmaciones` (Escritorio).
- Navegacion: enlace "Correo radio" en `_LayoutApp.cshtml`; `AgregarCorreoServicio` y `MapHub<HubCorreo>` en `Program.cs`.

### Docs
- `docs/specs/winlink.md`, `docs/adr/ADR-022`, `SCHEMA.md` (tercer contexto), `ARQUITECTURA.md`, `ESTRUCTURA.md`, `PENDIENTES.md` (pruebas reales y supuestos), `DEUDA.md`.

### Tests nuevos
- `Infraestructura.Tests/Correo` (codec, repositorio con corte brusco, 5000 mensajes, cifrado inspeccionado en el fichero, protector, `PasarelaPat` con ejecutable falso, ejecutor real con tiempo maximo y sin huerfanos, verificador, sesiones contra el simulador con 20 y 20 mensajes, `ServicioBuzon`, fuente de copia y `ServicioBackup`), `Aplicacion.Tests/Correo` (estimador, planificador, informe), `Servicio.Tests/Correo` (API y pagina de punta a punta, acceso solo local, recursos es/en, CSS y JS), `Web.Tests/Correo` (el buzon no existe en la Web).

## [6.16.0] — 2026-11-25 — Herramientas extra (PRP `prp-herramientas-extra`: calculadoras, memorias de radio, SatDump y simulador NEC opcionales)

### feat: calculadoras de antena y linea, con un unico motor en Dominio
- `Dominio/HerramientasExtra`: `CalculadorAntenas` (dipolo, vertical, yagi de 2 a 6 elementos por tabla orientativa, relacion de balun y baluns de cable), `CalculadorLineaTransmision` (perdida por cable, perdida extra por ROE, potencia en antena, ROE desde potencias, comparador de cables), `CalculadorComplementario` (acoplador en L, bobina de carga, radiales, horizonte, trazador de ROE), `CatalogoCables` (5 cables de serie con fuente, interpolacion log-log, fichero editable del usuario) y `DespachadorCalculos` (punto de entrada unico, 14 tipos con ejemplo precargado). Cada resultado lleva formulas, unidades, hipotesis y avisos; las entradas imposibles se rechazan con campo y codigo. Referencias: 468/f y 234/f pies a menos del 0,2 %, perdida con ROE contra balance de ondas a menos de 0,05 dB.
- Servicio: `HerramientasExtraApiController` (`/api/herramientas/*`), pantallas "Calculadoras de antena", "Memorias de radio", "Herramientas externas" y hoja imprimible, calculos guardados en JSON local con exportacion a texto, 356 textos es/en en el recurso propio `RecursoHerramientasExtra`.
- Web: `CalculadorasApiController` (`/api/calculadoras`, anonima, con el limite de `/api/`) y pagina `Utilidades/Calculadoras` con el mismo motor.

### feat: libreta de memorias de radio
- `MemoriaRadio` + tabla `MemoriasRadio` (migracion SQLite `AgregarMemoriasRadio`, CHECK en frecuencia, duplex y tipo de tono; excluida de Postgres). `ServicioMemorias` (crear, editar, agrupar, buscar, ordenar, mover, borrar con deshacer, importar con politica de duplicados, exportar), lector tolerante de CHIRP por nombre de columna, formato propio sin perdida, aviso de campos sin equivalente al exportar a CHIRP, filas rechazadas con numero de linea y motivo, limite de 5 MB y una importacion a la vez. `ServicioAplicarMemoria`: frecuencia y modo a la radio activa con aviso de licencia ANTES de cambiar.

### feat: herramientas externas opcionales
- `EjecutorHerramientaExterna` (sin shell, ruta absoluta, tiempo maximo, salida acotada, interruptor de circuito a los 3 fallos), `ServicioSatDump` (perfiles APT, LRPT y HRPT, preparar y lanzar en segundo plano, galeria segura, limpieza) y `AdaptadorSimuladorNec` + `GeneradorTarjetasNec`. Nada se incluye ni se distribuye; la licencia se muestra y se acepta. EchoLink descartado y explicado en la pantalla.

### docs
- `docs/specs/herramientas-extra.md`, ADR-021, `ARQUITECTURA.md`, `ESTRUCTURA.md`, `SCHEMA.md`, `DEUDA.md`, `PENDIENTES.md`, `ROADMAP.md`.

## [6.15.0] — 2026-11-25 — SDR avanzado (PRP `prp-sdr-avanzado`, fases construibles sin SDR real)

### feat: demodulacion, varios receptores, fuentes IQ, grabacion y comparticion
- `Nativo.Dsp/Sdr` (bloques nuevos): `DisenoFir` (Kaiser), `FiltroDiezmadorComplejo` (real o de paso banda complejo, cambio en caliente), `OsciladorNumerico`, `Remuestreador` (sinc polifasico), `DemoduladorAm`, `DemoduladorFm` (con desenfasis), `DemoduladorBandaLateral`, `DemoduladorCw`, `ControlAutomaticoGanancia`, `Silenciador`, `ReductorRuido` (NLMS), `SupresorImpulsos`, `FiltroNotch`.
- `Nativo.Sdr`: `MotorReceptores` (varios canales sobre el mismo IQ, cola acotada, carga, perdidas, espectro con frecuencias absolutas y reduccion antes de rechazar), `CanalReceptorDsp`, `FuenteIqSintetica` (tonos, AM, FM, banda lateral, CW e impulsos con ruido de SNR conocida y error de oscilador) y `FuenteIqSoapy`. `IMotorReceptores` se registra en `AgregarCapaDeSdr`.
- Dominio (`Sdr/`): `IFuenteIq`, `BloqueIq`, `ModoDemodulacion`, `ConfiguracionCanalReceptor`, `IMotorReceptores`, `IGrabadorIq`, `InvitacionSdr`, `LimitesComparticionSdr`, `BandasAficionSdr`, `IProveedorInvitacionesSdr`, memorias, perfiles y correcciones, `ISalidaAudioSdr`. `IReceptorSdr`, `ConvertidorIqAAudio` y `ServicioWaterfallSdr` se conservan.
- Infraestructura (`Sdr/`): `FuenteIqArchivo` (SigMF y WAV, pausa y saltos, archivos incompletos), `FuenteIqRtlTcp`, `FuenteIqProcesoExterno`, `FuenteIqTci`, `FuenteIqHpsdr`, `FuenteIqConReintentos` (espera creciente con tope), `GrabadorIqSigMf`, `GrabadorIqWav`, `GrabadorAudioDemodulado`, `GrabadorCircular`, cuota de disco, `AlmacenMemoriasSdr` (JSON y CSV), `RepositorioPerfilesSdr`, `FuenteIqConCorreccion`, `ProveedorInvitacionesSdrMinimo` (tokens HMAC y revocacion persistente) y `CodecPcmu`.
- Aplicacion (`Sdr/`): `PoliticaComparticionSdr`, `ServicioComparticionSdr` (oyentes, receptor propio, 20 comandos por segundo, cuotas, revocacion y expulsion, auditoria sin tokens) y `ExploradorSdr`.
- Servicio: `ServicioSdr` (dueno del SDR), `SdrApiController` (`/api/sdr/*`), `HubSdr` (`/hubs/sdr`), pantalla Razor "SDR" (es y en, 124 claves, tokens de tema, teclado, estados vacio, carga y error), audio al navegador, decodificadores por `CanalDecodificacion`, historial circular y manejadores del relay (`ClienteRelaySignalR.AgregarRegistrador`).
- Web: `HubRelaySdr` (`/hubs/relay-sdr`, `[Authorize]`, origen, longitudes, 20 comandos por segundo), `RegistroInvitadosSdr` y metodos nuevos de `HubTunelServicio` que solo atienden a los invitados del propietario. Contratos en `Compartido/Contratos/ContratosSdrCompartido.cs`.
- Escritorio: `PanelSdrViewModel` con receptores virtuales, modo demo y salida de audio local (`SalidaAudioSdrNAudio`).
- Mediciones (IQ sintetico sin hardware): SINAD AM 61,6 dB, FM estrecha 51,5, FM ancha 98,5, USB y LSB 69,4, CW 66,0 con error de tono 0,000 Hz; imagen espejo -108 dB y error de pico menor de una casilla; 4 receptores a 2,4 MS/s en 27 a 53 % del tiempo real con 0 perdidas.

### docs
- `docs/specs/sdr.md` (spec viva), ADR-019, `ARQUITECTURA.md`, `ESTRUCTURA.md`, `DEUDA.md`, `PENDIENTES.md`. `SCHEMA.md` sin cambios (el SDR no usa base de datos).

## [6.14.0] — 2026-11-25 — Packet y APRS por radio (PRP `prp-packet-kiss-direwolf`, fases construibles)

### feat: TNC por KISS y AGW, APRS por radio, transmision controlada
- Proyecto nuevo `RadioAficionado.Nativo.Packet` (ADR-018): `EnlaceTncBase` (estados, reconexion 1, 2, 4, 8 s con tope de 15 s, disyuntor a los 8 fallos, limites de 1024 bytes y 50 tramas por segundo), `ClienteKissTcp`, `ClienteKissSerie`, `ClienteAgw` (puertos y sesiones conectadas), `EnlaceTncConmutable` y `GestorProcesoDirewolf` (`ArgumentList`, objeto de trabajo de Windows, PID huerfano, disyuntor de reinicios, configuracion generada). Direwolf no se incluye ni se descarga.
- Dominio: codificacion pura de KISS (`CodificadorKiss`, `DecodificadorKiss` con tramas partidas) y AX.25 (`TramaAx25`, `DireccionAx25`, `ConversorAx25` a texto TNC2 y de vuelta, SSID, hasta 8 repetidores y marcas de repetido), `IdentificadorAprs` (variante y nombres libres; `Indicativo` intacto), `InterpreteAprs` (mensajes con `ack` y `rej`, Mic-E, meteorologia, telemetria, estado) y los contratos `IEnlaceTnc`, `IControladorTransmision`, `IReservaTransmision`, `IEmisorAprs`, `IRegistroTramas`, `IPasarelaAprsIs`, `IGestorProcesoTnc`. `PaqueteAprs` gana `Fuente` (Internet por defecto, sin romper nada) y `ServicioExterno.AprsIs`.
- Aplicacion: `ControladorTransmision` (activacion expresa, aviso legal de la region, indicativo, plan de bandas, reserva, PTT por `ICoordinadorPtt` soltado siempre, limite por minuto, registro auditado), `ConcentradorAprs` (radio e Internet en una sola lista, caducidad y tope), `GestorMensajesAprs` (numeracion, ack, reintentos 30, 60, 120 s hasta 5 intentos, persistencia), `ServicioBaliza` (intervalo minimo, ambiguedad), `ServicioDigipeater` (WIDEn-N, 30 s de deduplicacion), `ServicioIgate` (reglas de paso, `qAR`, terceros), `ConstructorPaquetesAprs`, `PresetsFrecuenciaAprs`, `ReproductorTramas`.
- Infraestructura: `InterpretePaqueteAprs`, `ClienteAprsRf` (misma interfaz `IServicioAprs`), `GrabadorTramas` (registro rotativo 5 x 5 MB), `AlmacenMensajesAprsJson`; `ClienteAprsIs` pasa a `IPasarelaAprsIs` (login verificado y envio de lineas crudas para el iGate).
- Servicio: `ServicioPacket` (orquestador y tareas de fondo), `PacketApiController` (`/api/packet/*`), `HubPacket` (`/hubs/packet`), `packet.json` y `mensajes-aprs.json`, pantalla "Packet y APRS" (es y en, 265 claves, tokens de tema, lista y mapa Leaflet local con la fuente distinguida tambien por la forma, monitor, mensajes, transmision, baliza, digipeater, iGate, Direwolf y reproduccion de capturas). Todo lo que transmite arranca desactivado y no se puede activar desde la configuracion.
- Escritorio: el panel de APRS muestra el origen con su variante y la marca `[RF]` si lo oyo un TNC.

### fix
- `ClienteAprsIs.FormatearPosicion` usaba la cultura actual: con un Windows en espanol la posicion salia con coma decimal. Ahora cultura invariante (test de caracterizacion).
- `ParserAprs.ParsearPosicion` y `ParsearObjeto` lanzaban `ArgumentOutOfRangeException` con coordenadas fuera de rango (latitud 99): devuelven `null` y la estacion se muestra sin posicion.
- **Causas raiz de la prueba intermitente de puertos de `Servicio.Tests` (proxy rigctl o UDP):** (1) un fallo REAL del producto en `ServidorProxyRigctl`: `Iniciar` lanzaba el bucle de aceptacion con `Task.Run(() => AceptarAsync(escucha, _cts.Token))`, la lambda leia el campo `_cts` que `DetenerAsync` pone a null, y si el radio compartido se activaba y desactivaba seguido la tarea caia con `NullReferenceException` (y, segun el momento, con `InvalidOperationException` "Not listening"); `DetenerAsync` la propagaba y la API devolvia 500 (fallaban `ServidorProxyRigctlTests.EstablecerAsync_ActivaYDesactiva_YGuardaElAjuste` y `ControlRigApiControllerTests.Compartir_ActivarYDesactivar_CambiaElEstadoDelProxy`, segun la carga). Arreglado capturando el token antes de lanzar la tarea y tolerando esas excepciones al cerrar; prueba de regresion con 200 ciclos que fallaba siempre antes del arreglo. (2) el patron "abrir el puerto 0, leer el numero y cerrarlo" (`PuertoLibre` en `ApoyoRed` y en `ControlRigApiControllerTests`) podia dar el mismo puerto efimero a dos clases de pruebas en paralelo, y una prueba de interoperabilidad abria el puerto fijo 2238 (choque con WSJT-X o GridTracker reales y entre ejecuciones): ahora `ApoyoRed.PuertoLibre` no entrega nunca el mismo puerto (cerrojo y registro, libre en UDP y TCP), ninguna prueba usa un puerto fijo y `ApoyoRedTests` lo comprueba. (3) `Receptor_200DatagramasHostilesPorElSocket_...` enviaba 200 datagramas UDP de hasta 4000 bytes sin pausa: desbordaban el buffer de recepcion del sistema (64 KB) y el sistema descartaba en silencio (tambien el valido) con la maquina cargada; ahora se envian a rafagas de 10 con pausa y el valido se reenvia hasta 3 veces.

### test
- 454 pruebas nuevas: Dominio 135 (KISS, AX.25 con 50 casos de ida y vuelta, interprete, validador), Aplicacion 138 (transmision, reserva, baliza, mensajes, digipeater, iGate con 20 casos no pasables, concentrador, reproductor), Infraestructura 145 (60 tramas APRS de referencia, enlaces con TNC simulado en loopback, AGW, serie con flujo simulado, registro rotativo, `ClienteAprsRf`, caracterizacion de APRS-IS con servidor falso, codigo de acceso fuera de los registros, Direwolf con fabrica simulada), Servicio 35 (API, activacion, captura, vista es y en, recursos, puertos, regresion del radio compartido), Escritorio 3. Ademas `ArquitecturaDeDependenciasTests` conoce `Nativo.Packet`.
- Totales verificados en serie: Dominio 680, Aplicacion 546, Infraestructura 1856 (4 omitidas), Servicio 1172, Escritorio 228, Compartido 289, Web 311, Mobile 273, IA 188.

### docs
- `docs/specs/packet-aprs.md` (spec viva), ADR-018, `ARQUITECTURA.md` (diagramas, capas, modulos, integraciones, invariantes), `ESTRUCTURA.md`, `DEUDA.md`, `PENDIENTES.md`.

## [6.13.0] — 2026-11-25 — Calidad de decodificadores (PRP `prp-calidad-decodificadores`, fases construibles)

### feat: banco de pruebas, motor externo opcional e importacion de historial
- `RadioAficionado.Benchmark` (consola) y `BancoDePruebas`: mide el decodificador propio y el motor de WSJT-X (`jt9`, `wsprd`) contra el historial real, la referencia viva y el material sintetico; informe determinista (`HuellaFuncional`) en JSON, CSV, Markdown y HTML local; comparacion de informes, umbrales que no retroceden (`docs/calidad/umbrales-calidad.json`), casos dorados y manifiesto con SHA-256 del material real.
- `MotorExternoWsjtx` (ADR-017): `jt9`, `wsprd` y `ft8code` de la instalacion del usuario solo como programa aparte (un proceso por WAV, sin shell, carpeta temporal propia que se borra siempre, tiempo maximo, arbol de procesos terminado, limite de simultaneos, ruta validada). Un test falla si hay binarios de WSJT-X en el repositorio.
- Estados honestos: `IDecodificadorAutodescrito` en Ft8, Ft4, Jt65, Jt9, Q65, Wspr y Ft2; el informe marca `no_disponible`, `solo_simbolos` o `sin_referencia` con motivo y nunca cuenta cero.
- Importacion idempotente de `ALL.TXT` y `ALL_WSPR.TXT` (validas, descartadas por motivo y duplicadas; 100 000 lineas en menos de 1 s), consulta por dia y comparacion de un dia con las grabaciones.
- Material sintetico propio: `SintetizadorFt8` (8-GFSK), ruido blanco gaussiano calibrado a la SNR de WSJT-X en 2500 Hz, semilla fija (WAV identicos byte a byte), hasta 30 senales superpuestas y tonos de `ft8code` (programa aparte opcional) con precarga paralela; corpus de 16 WAV en `docs/calidad/corpus-sintetico`.
- Multiflujo: `CanalDecodificacion` (cola acotada, estado y subbanda por flujo) y `PoliticaCarga`; `SugeridorMotor`, `MonitorSaludDecodificacion`, WAV sueltos, eleccion de motor por modo y perfiles de rendimiento.
- Servicio: `/api/calidad/*` (loopback y cabecera del panel) y pantalla "Calidad" (es y en, 230 claves, tokens de tema, accesible: tablas con cabeceras, resumen hablado, descripcion de la grafica), vigilante de salud y comprobacion de reloj.

### Resultados medidos (WSJT-X 2.7.0, `jt9 -8 -p 15 -d 3`; equipo de 12 CPU; ver `DEUDA.md` para lo que no se alcanza)
- **FT8 real, motor de WSJT-X frente al historial:** 92,6 % de recuperacion (474 mensajes de la referencia en 254 periodos; 35 perdidos); 882 extras, 873 plausibles (la referencia viva decodifica a mas profundidad que el WSJT-X en vivo que genero el historial).
- **FT8 sintetico, motor de WSJT-X:** umbral del 50 % en -20,6 dB y del 90 % en -19,3 dB (20 senales por nivel de -26 a -10 dB; 64,1 % de recuperacion total con 1 extra).
- **Densidad (5, 15 y 30 senales por periodo, 20 periodos de -26 a -10 dB cada una, motor de WSJT-X):** umbral del 50 % en -20,0, -20,1 y -20,1 dB y del 90 % en -18,0, -18,2 y -18,3 dB (con una senal: -20,6 y -19,3 dB): la densidad casi no degrada, con 0 extras en las tres.
- **Perfiles de profundidad (54 senales, 9 niveles de -26 a -10 dB):** profundidad 1 recupera el 59,3 % (umbral del 90 % en -13,2 dB) en 4,0 s por WAV; profundidad 2, el 64,8 % (50 %: -20,8 dB, 90 %: -19,2 dB) en 4,2 s; profundidad 3, el mismo 64,8 % en 6,1 s. En el sintetico la profundidad 2 iguala a la 3 con un tercio menos de tiempo: por eso el perfil Normal (2) es el predeterminado.
- **Decodificador propio: NO medible.** FT8 y FT4 `no_disponible` (falta `ft8_lib`); JT65, JT9, Q65, WSPR y FT2 `solo_simbolos` (no entregan mensajes). Los criterios del PRP sobre el propio (95 %, 1,5 dB, 4 flujos) quedan sin cumplir: `DEUDA.md`.
- **Determinismo:** dos ejecuciones sobre el mismo material (12 periodos reales y 9 sinteticos) dan la misma huella funcional (`45D67659...`); solo cambian la fecha y el coste (9,5 s frente a 8,0 s de media por WAV). El generador sintetico es identico byte a byte con la misma semilla y la precarga paralela de tonos produce el mismo corpus que la generacion uno a uno.
- **Material real:** 231 de 2089 WAV de `save` estan truncados (audio solo en el primer segundo), 151 de ellos entre los periodos con historial; 77 periodos con historial no tienen WAV. Este truncado era la causa del "0 decodificaciones" de `jt9` del PRP.
- Coste del motor externo (tiempo de pared por WAV, 4 procesos a la vez, 594 periodos): 4,7 s de media y 12,1 s de maximo; el coste del propio no es medible (no decodifica); la memoria del hijo no se mide (`DEUDA.md`).

### test
- 248 pruebas nuevas: Dominio.Tests 7 (`FormatoWavTests`), Aplicacion.Tests 65 (emparejado, normalizacion, extras, sensibilidad, fusion, politica de carga, banco con dobles, exportacion, umbrales, casos dorados, sugerencias, salud), Infraestructura.Tests 99 (parser e importacion del historial con 100 000 lineas en menos de 1 s y 3 s con almacen, motor externo con ejecutor falso, procesos reales sin huerfanos, generador y sintetizador, canales, licencias, corpus; la prueba pesada `Category=Benchmark` solo corre con `RA_BENCHMARK=1`) y Servicio.Tests 77 (recursos es y en, servicio, API con `WebApplicationFactory`, vista, registro en DI y salud). Suites completas: Dominio 545, Compartido 289, Aplicacion 408, Infraestructura 1715 (4 omitidas), Servicio 1137, Escritorio 224, Mobile 273, Web 311 e IA 188, todas verdes salvo un fallo aleatorio PREEXISTENTE de puertos en `Servicio.Tests` (proxy rigctl o UDP: falla un test distinto en cada ejecucion, tambien sin mis pruebas, y pasa al repetirlo).

### Otros
- `docs/specs/decodificadores.md` (nueva), `ARQUITECTURA.md`, `ESTRUCTURA.md`, `SCHEMA.md` (sin cambios de BD), `docs/adr/ADR-017`, `DEUDA.md`, `PENDIENTES.md`, `CONTEXT.md`, `SESION.md`; `ArquitecturaDeDependenciasTests` admite el proyecto `Benchmark`. El PRP y `ROADMAP.md` NO se tocaron.
- No verificado: la pantalla en un navegador (sin capturas), `wsprd` con senales reales, modos de `jt9` distintos de FT8, el motor por modo sobre audio en vivo, la prueba de 4 flujos durante 30 minutos y la medicion de 100 casos por nivel.
- Incidente: una tanda del banco se interrumpio a proposito (terminando solo mis procesos por su identificador) para acelerar el generador; sus carpetas temporales se borraron. Se ejecutaron `jt9`, `wsprd` y `ft8code` de `C:\WSJT\wsjtx\bin` en exploracion (documentado en `PENDIENTES.md`).

## [6.12.0] — 2026-11-25 — App movil de control remoto (PRP `prp-movil-control-remoto`, fases construibles sin dispositivo)

### feat: autenticacion del movil por credencial de dispositivo (Fases 0 a 2, ADR-016)
- Web: `POST /api/movil/login` (politica de bloqueo de Identity mas limite por direccion), `renovar` (credencial opaca rotada, ventana de gracia de 60 s, reutilizacion fuera de ella revoca el dispositivo, rotaciones simultaneas serializadas), `ticket-hub`, `cerrar-sesion`, `dispositivos` (listar, revocar, revocar todos), `push` y `version`. Token Bearer de 15 min protegido con Data Protection; en BD solo hashes SHA-256. Caducidad a 30 dias de inactividad y 90 absolutos; el cambio de contrasena invalida todos los telefonos (sello de seguridad).
- Revocacion inmediata: cada peticion y cada comando del hub comprueban la vigencia (cache de 3 s con invalidacion), la revocacion cierra las conexiones del dispositivo y `VigilanteConexionesMovil` cierra las inactivas de dispositivos ya no vigentes (menos de 10 s).
- `HubRelayRig` acepta cookie o ticket de un solo uso (30 s, sin token en la URL), con suscripciones de espectro y decodificaciones (navegadores suscritos por defecto, sin cambios para ellos), nivel de bajo consumo (2 lineas por segundo, 512 bins), version del protocolo y funciones del servidor, e identidad de PTT `movil:<dispositivo>` puesta por el servidor.
- Pagina web "Mis dispositivos moviles" (cookie y antifalsificacion; marca "nuevo" hasta confirmar; cerrar sesion en todos) con 23 claves es y en.
- Data Protection de la Web: `DataProtection:RutaClaves` persiste el anillo (permisos 700 en Linux) y `VerificadorAnilloClaves` avisa al arrancar si no es persistente. `appsettings.Production.json` no se toca.
- Migracion `dispositivos_movil` PREPARADA y NO aplicada (`docs/migraciones/postgres-dispositivos-movil.md` y `.sql`).
- Registro de peticiones del host a nivel Warning para que el ticket de la URL no llegue a los registros.
- Paquete `Microsoft.AspNetCore.SignalR.Client` 10.0.13 (Mobile y tests de la Web; la 10.0.8 tiene el aviso GHSA-334f-vvp4-7g6p, corregido en 10.0.13) y `Microsoft.Extensions.DependencyInjection` 10.0.13 en Mobile (Art. 22: sin vulnerabilidades).

### feat: app movil (Fases 3 a 7)
- Mobile (net10.0): `ServicioSesionMovil` (HTTPS obligatorio salvo loopback, certificado del sistema sin excepciones, credencial solo en el almacen seguro, renovacion transparente, 401 termina la sesion, sin red no la cierra), `ClienteRelayMovil` (SignalR por ticket, solo WebSockets sin negociacion, reconexion de 1 a 30 s con pausa tras 10 fallos, version, suscripciones reaplicadas, nunca reanuda una transmision), contador de datos por sesion y dia, registro local de transmisiones exportable, alertas dentro de la app y registro push preparado.
- Panel de radio: estado con "radio no disponible" y "sin conexion" con hora, frecuencia tecleada (MHz, kHz, Hz), pasos de 10 Hz a 100 kHz, bandas, modo, split, VFO, potencia, medidores con aviso de SWR configurable, perfiles (listar y activar aprobados; confirmacion si se transmite; sin aprobar nunca), favoritas locales y satelite en solo lectura.
- PTT seguro: armar (aviso de operacion remota una vez y biometria opcional), mantener pulsado, latido de 500 ms, contador y limite, liberacion al soltar, al pasar a segundo plano y al perder la conexion, deteccion de liberacion por la app de casa (limite o falta de latido) y de otro cliente transmitiendo.
- Espectro (`WaterfallMobileControl` sobre mapa de bits escribible con paleta de las paradas del tema, toque para sintonizar al paso elegido, bajo consumo, pausa en segundo plano), decodificaciones (filtros por indicativo, banda, modo y solo CQ, exportar a texto, sintonizar, ficha) y ajustes (sesion, dispositivos, datos, idioma, SWR, vibracion, biometria, una mano, modo portatil, pantalla encendida, push, registro).
- Modo demostracion: `RadioSimulada` (estado, espectro, decodificaciones, perfiles y PTT con corte a 2 s sin latido y a 180 s) y `ConmutadorRelay`.
- Temas sin colores fijos (tokens y paradas del waterfall; probado por escaneo), espanol e ingles (`TextosMovil`, cambio en caliente), objetivos tactiles de 44 o mas y nombres para el lector de pantalla (probado por escaneo de las vistas).
- Heads: `PlataformaAndroid` (Keystore con AES-GCM, BiometricPrompt, vibracion, pantalla encendida) y `PlataformaIos` (Keychain, LocalAuthentication, vibracion); `App.RegistrarPlataforma` y ciclo de vida (`IActivatableLifetime`) para liberar el PTT al pasar a segundo plano.

### test
- Web.Tests/Movil: 66 pruebas (las de integracion arrancan la aplicacion real: login, bloqueo, limite por direccion, rotacion, reutilizacion, simultaneidad, caducidad, revocacion, aislamiento entre usuarios, cambio de contrasena, ticket de un solo uso, cierre de conexiones, sin credenciales en los registros, hub con SignalR sobre TestServer).
- Mobile.Tests: sesion, cliente del relay (reconexion, versiones, comandos, latido), paneles (PTT, perfiles, espectro, decodificaciones), ajustes, conexion, ventana principal, simulada, textos es/en y reglas de diseno sobre las vistas.

### Otros
- `docs/specs/movil-control-remoto.md` (nueva), `ARQUITECTURA.md`, `ESTRUCTURA.md`, `SCHEMA.md`, ADR-016, `DEUDA.md` y `PENDIENTES.md`. El PRP y `ROADMAP.md` NO se tocaron.
- No verificado: telefono o emulador reales, iOS (solo compila el codigo gestionado), pantallas (sin capturas), envio push, produccion.

## [6.11.0] — 2026-11-25 — PTT por tarjeta CM108, pin GPIO y coordinador con liberacion garantizada (PRP `prp-ptt-gpio-cm108`, fases construibles 0 a 6)

### feat: metodos de PTT nuevos y dominio (Fases 0 y 1, ADR-015)
- `MetodoPttPerfil` gana `TarjetaCm108` y `PinGpio`; `PerfilRadio.Ptt` (`ConfiguracionPtt`, version de esquema 1): dispositivo, salida 1 a 8, chip y linea GPIO, polaridad invertida, retardo previo y cola (0 a 2000 ms), limite 10 a 180 s y deteccion de PTT pegado (apagada por defecto). Los perfiles guardados antes se leen con los valores por defecto; `MetodoPtt` y `PuertoPtt` planos se conservan.
- Contratos en `Dominio/ControlRig/Ptt/`: `IControladorPtt`, `IDispositivoHid`/`IProveedorHid`, `IPuertoGpio`/`IProveedorGpio`, `IFabricaControladoresPtt`, `ICatalogoDispositivosPtt`, `IRegistroTransmisiones`, `IAlmacenBloqueoPtt`. Dominio no referencia ninguna biblioteca de HID ni de GPIO (probado).
- `ValidadorConfiguracionPtt` (limite 10 a 180 s con el maximo y el minimo en el mensaje, tiempos, polaridad, salida, chip `gpiochipN`, linea 0 a 511, pin solo en Linux para perfiles locales) integrado en `ValidadorPerfilRadio`; exportar quita la ruta del dispositivo, importar avisa si el metodo no esta disponible; desde la web o el movil no se puede cambiar a tarjeta o pin ni tocar su hardware.
- Fase 0: tests de caracterizacion (DTR/RTS por `rigctld` envian `T` y `RtsEnable = true` heredado se conserva); el respaldo nativo fija DTR y RTS en reposo y nace en alto con polaridad invertida.

### feat: tarjetas CM108 por HID y pin de la placa (Fases 2 y 3)
- `Nativo.Rig/Ptt`: `InformeCm108` (informe de 5 bytes contrastado con `cm108.c` de Hamlib y de Direwolf, lista de tarjetas conocidas), `ControladorPttCm108` (reposo antes de usar, polaridad, vigilancia de desconexion cada 500 ms, escritura con tope de 1 s, liberar con la tarjeta ausente no lanza), `ControladorPttGpio` (la linea nace en reposo), `ProveedorHidSharp` (HidSharp 2.6.4, Apache-2.0), `ProveedorGpioSistema` (libgpiod con `System.Device.Gpio` 4.2.0, MIT) y `ProveedorGpioSysfs` (ultimo recurso, nunca desexporta), `CatalogoDispositivosHid` (compatibles, no verificadas e inaccesibles con motivo y guia de permisos por sistema), `FabricaControladoresPtt`.
- Controladores de orden, linea serie y VOX sobre `IControlRig`; `ControlRigConMetodoPtt` los usa y nunca sustituye tarjeta o pin por la orden generica; con Hamlib, `rigctld` se lanza con `-P None` para tarjeta y pin.

### feat: coordinador unico, estado seguro, vigilancia y registro (Fase 4)
- `CoordinadorPtt` ampliado: limite del perfil (10 a 180 s), retardo previo y cola, modo bloqueo persistente (423, `bloqueo-ptt.json`), comprobacion de arranque, aviso al 60 % del limite, deteccion opcional de PTT pegado, `LiberarTodoAsync` (suspension, cierre), `DispositivoDesconectadoAsync` y registro de cada transmision con su causa (`transmisiones.jsonl`, 500 visibles, CSV exportable).
- `MotivoLiberacionPtt` gana `Error`, `Suspension`, `Bloqueo`, `CierreAplicacion`, `DispositivoDesconectado`, `PttPegado` y `Arranque`; `ResultadoPtt.Bloqueado` (423).
- `ServicioEstadoSeguroPtt` (libera al arrancar antes de que el servidor escuche, probado con el host real; y al parar), `VigilanteEnergiaPtt` (evento de energia de Windows y salto de reloj como red de seguridad en todos los sistemas), `CorteDeAudioPorPtt` (la operacion digital corta el audio si el coordinador libera por su cuenta) y `BufferAvisosPtt`.
- La prueba de PTT pasa por el coordinador (se vincula mientras dura), admite la "prueba en seco" con lectura del estado y exige el token de sesion local; el `probar-ptt` anterior y `HubRig.ProbarPtt` tambien.
- `PttApiController` (`/api/control-rig/ptt/*`): estado, avisos, metodos, dispositivos, probar, bloqueo, confirmar arranque, historial y exportacion; probar, bloquear, confirmar arranque y listar dispositivos exigen la cabecera del panel y el token de sesion local.

### feat: interfaz (Fase 5)
- Pantalla de radio del Servicio: metodo ampliado (opciones no disponibles desactivadas con el motivo), dispositivos con "Actualizar", salida, chip y linea, polaridad, retardo, cola, limite y deteccion de pegado, "Prueba en seco", panel "PTT y seguridad" (estado, bloqueo, confirmar arranque), historial con exportacion CSV, y avisos con texto, dos pitidos y vibracion. 99 claves nuevas en es y en (tambien en `radioTextos.js` de la Web) y tokens de tema.
- Guia de montaje y permisos: `docs/guias/ptt-montaje-y-permisos.md`.

### fix: test intermitente del Servicio (causa raiz)
- `OperacionIntegracionTests.GetOperacionLogbook_RetornaOk` devolvia a veces 302: `ControlRigPantallaIntegracionTests` pedia `/en/Operacion/...` con la configuracion REAL (`%APPDATA%\RadioAficionado\configuracion.json`), `FiltroIdiomaGuardado` guardaba `en` y, en paralelo, una peticion sin prefijo se redirigia. Ademas las pruebas cambiaban el idioma de la aplicacion del desarrollador. Ahora ambas clases usan una configuracion en carpeta temporal (6 ejecuciones seguidas de las 207 pruebas de integracion en verde y el archivo real intacto).

### Otros
- `docs/specs/ptt.md` (nueva), `control-rig.md`, `i18n.md`, `ARQUITECTURA.md`, `ESTRUCTURA.md`, `SCHEMA.md` (sin cambios de BD), `NOTICES.md` y `docs/seguridad/licencias.md` (HidSharp, System.Device.Gpio, SystemEvents), ADR-015.
- Paquetes: `HidSharp` 2.6.4 y `System.Device.Gpio` 4.2.0 en `Nativo.Rig`; `Microsoft.Win32.SystemEvents` 10.0.0 en `Servicio`. Verificados (Art. 22): licencia, sin vulnerabilidades (`scripts/comprobar_vulnerabilidades.py` en verde) y versiones publicadas en 2025 y 2026.
- No verificado con hardware real: ninguna prueba se hizo con una tarjeta CM108 ni con una placa (ver `PENDIENTES.md`).

## [6.10.0] — 2026-11-25 — Seguimiento automatico de satelites (PRP `prp-satelites-doppler-rotor`, fases construibles 0 a 8)

### feat: modelo orbital con precision demostrada (Fases 0 y 1, ADR-014)
- `PropagadorSgp4`: SGP4 completo propio (WGS-72, sin dependencias) validado con los vectores publicos de Vallado y la STR3 (caso 00005 a 1e-4 km en la epoca); SDP4 (espacio profundo) no implementado: excepcion de dominio y respaldo al modelo antiguo.
- `GeometriaObservador`: azimut, elevacion, distancia, punto subsatelite sobre WGS-84 y **velocidad radial analitica**; `CalculadorOrbital.CalcularEstado`. El modelo anterior se conserva como `CalcularPosicionSimplificada` (medido: hasta 149 Hz de Doppler a 435 MHz, 0,5 grados y 19 km respecto de SGP4 en la ISS el primer dia).
- `PredecirPasos` refinado por biseccion (inicio y fin a menos de 1,5 s, elevacion maxima a menos de 0,05 grados contra un barrido de 1 s) y con paso ya empezado.
- `ParsearTle` con suma de verificacion opcional, epoca exacta al tick y `AnalizarTle` robusto (descarta y cuenta los corruptos, tolera lineas sueltas y elementos sin nombre).
- Fix: `Frecuencia.DesdeMHz/DesdeKHz` redondeaban hacia abajo (145,965 MHz podia dar 1 Hz menos).

### feat: Doppler, transpondedores y catalogo (Fase 2)
- `Aplicacion/Satelites`: `CalculadorDoppler`, `ReglaRelacionTranspondedor` (directo e invertido, modos de cada sentido, fuera de banda), `PlanificadorSeguimiento` (paso minimo, offset de calibracion, subida diferida mientras se transmite, seguimiento del mando).
- `TransponderSatelite` ampliado (`AnchoBandaHz`, `TonoAccesoHz`, `Verificado`, `Notas`) y catalogo con rangos lineales, tonos, repetidor FM de la ISS, ARISS y balizas (todo sin verificar con AMSAT; corregidos de memoria RS-44, FO-29, XW-2, AO-73 y CAS-4A).

### feat: rotor seguro (Fase 3)
- `LimitadorRotor` (limites confirmados, vuelta que evita el tope hasta 450 grados, flip hasta 180, cenit, velocidad maxima) y `PlanificarGiro` de un paso completo.
- `Nativo.Rotador`: `GestorProcesoRotctld` (solo `127.0.0.1` con `-T` fijo, `ArgumentList`, puerto serie validado, PID huerfano, degradacion si falta el ejecutable), `ConstructorArgumentosRotctld`, `ClienteRotctld` con recorrido extendido (`IControlRotadorExtendido`, `ObjetivoRotor`), parada confirmada y conexion sin esperar el tiempo maximo.

### feat: elementos orbitales y predicciones con la ubicacion real (Fase 4)
- `AlmacenTleEnDisco` (escritura atomica, cabecera con fecha, validacion), `ServicioSatelites` reescrito (copia local, antiguedad reciente/antigua/caducada, descarga con tamano y tiempo maximos solo HTTPS, reintentos con espera creciente, importacion que combina, descarga automatica desactivable, un unico servicio con estado en DI) e `IFuenteElementosOrbitales`.
- Ubicacion de la estacion de la configuracion (`UbicacionEstacion`, nuevas `LatitudEstacion`/`LongitudEstacion`); **adios al Madrid fijo** en la API y el panel de Escritorio (sin ubicacion no se calcula nada). `GET /api/satelites/pasos`, `pasos.ics`, `catalogo`, `traza`, `elementos` y `POST elementos/actualizar|importar`.
- Filtros por favorito (elevacion minima, solo de dia, solo alta elevacion) y por franja horaria UTC; importar y exportar ajustes sin ubicacion salvo peticion (nunca se importan la confirmacion de zona ni los limites confirmados).

### feat: servicio de seguimiento (Fase 5)
- `ServicioSeguimientoSatelite` (Servicio): maquina de estados, preparacion (modos, VFO B, split, rotor donde empieza el seguimiento), restauracion del radio, modo solo mostrar, simulacion con reloj acelerado sobre radio y rotor internos, resumen por paso, vigilante de latido, parada de emergencia en menos de 1 s (rotor confirmado + coordinador de PTT + PTT directo de respaldo), pausa por cambio de perfil de radio o modo demo, cierre seguro.
- `ServicioComandosRemotosRig`: rechaza con 409 `seguimiento_activo` las ordenes remotas de frecuencia, banda, modo, VFO y split mientras el seguimiento controla el radio; nueva `TipoComandoRig.DetenerSeguimiento` (22), unica orden remota, solo del propietario.
- `IComprobadorRelojSistema` + `ComprobadorRelojSistema` (SNTP, desactivado por defecto).

### feat: alertas y seguimiento automatico (Fase 6)
- `ServicioAlertasPasos` (antelacion y filtros, una vez por paso), seguimiento automatico (apagado por defecto; exige confirmacion de zona despejada de 24 h con rotor, hora verificada y elementos al dia), `AutodiagnosticoSeguimiento`, calendario `.ics` y lista imprimible.

### feat: interfaces (Fase 7)
- Servicio: pantalla `/Operacion/SeguimientoSatelites` (vista de cielo, mapa de traza con huella, pasos, ajustes, rotor y limites, favoritos, elementos, alertas, autodiagnostico, atajos Alt+S/P/R/X, avisos sonoros y frase para lector de pantalla, estados vacio/carga/error, temas por tokens), API local protegida con `X-Panel-Rig` y 429, y `HubSeguimiento` de solo lectura. 255 claves `Seg_*` es/en.
- Escritorio: seccion de seguimiento en `PanelSatelites` como cliente HTTP del Servicio (`ClienteSeguimientoServicio`, `TextosSeguimiento` es/en).
- Web: tarjeta de solo lectura en el control remoto (estado, azimut y elevacion; sin ubicacion ni configuracion del rotor) con el unico boton de parada del propietario.

### test
- Aplicacion: 74 nuevos (Doppler, relacion de transpondedores, limitador, planificador, alertas, filtros, solar, ics, portabilidad). Infraestructura: ~90 nuevos (SGP4 contra vectores, 50 instantes de 10 pasos, predictor contra barrido, TLE, almacen en disco, descarga sin red con reintentos, SNTP, servidor TCP falso de `rotctld`, gestor del proceso, catalogo). Servicio: 123 nuevos (servicio de seguimiento con dobles incluida la parada de emergencia en menos de 1 s, vigilante, simulacion, remoto, API e integracion, i18n, criterios de exito medidos con SGP4). Escritorio: 24. Web: 6. Dominio: 1 actualizado (`TipoComandoRig` pasa de 22 a 23).

### docs
- `docs/specs/satelites.md`, ADR-014, `ARQUITECTURA.md`, `ESTRUCTURA.md`, `DEUDA.md`, `PENDIENTES.md`, `docs/specs/control-rig.md` e `i18n.md`.

## [6.9.0] — 2026-11-25 — Internacionalizacion de la Web y de los textos de scripts (PRP `prp-i18n-web`, fases construibles 0 a 8)

### feat: infraestructura de idiomas (Compartido, Fases 0 y 1)
- `Compartido/Idiomas`: `IdiomasDisponibles` (registro unico: es por defecto, en completo, pt/ca/gl/eu registrados y ocultos), `RegistroIdiomas` (deteccion por `Accept-Language`, codigos con region, cadena de respaldo, expresion de ruta), `ReglasPlural`, `ValidadorMarcadores`, `PseudoLocalizador`, `FormatosRegionales`, `PreferenciaIdioma`, `DiccionarioJs` (lectura de recursos, combinacion con respaldo, JSON seguro, ETag) y `ra-i18n.js` embebido (`RA.i18n.t/plural/numero/fecha/frecuencia`, conjunto minimo en espanol, `window.i18n` de compatibilidad, conserva formularios al cambiar de idioma).
- Herramientas: `scripts/i18n_vistas.py` (extrae textos de vistas, los mueve a `.resx` y reescribe), `scripts/i18n_cobertura.py` (cobertura por idioma).

### feat: Web publica (Fases 3, 4 y 6)
- Localizacion con `RecursoWeb.*.resx` (es/en completos y pt/ca/gl/eu vacios), **`AddLocalization()` sin `ResourcesPath`** (mismo hallazgo que en el Servicio: con `ResourcesPath` las vistas mostrarian claves), decorador `LocalizadorConRespaldo` (cae al espanol, nunca muestra la clave; modos `Idiomas:ClavesVisibles` e `Idiomas:Pseudo` solo en desarrollo), deteccion cookie > navegador (solo idiomas visibles) > espanol, correccion de cookies no soportadas.
- 30 vistas migradas (0 literales), `<html lang dir>` dinamicos, selector de idioma en cabecera y pie (cada idioma en su idioma), `POST /idioma/establecer` (antiforgery, solo URL local, cookie y perfil), regla de idioma al iniciar sesion, nombres y descripciones de temas traducidos.
- Validaciones (`DataAnnotations`, enlace de modelo, controladores, errores de Identity) traducidas con el texto en espanol como clave; fechas por cultura y plurales (`L.Plural`).

### feat: Servicio local y scripts (Fases 2 y 5)
- `/i18n/{cultura}.js|.json` y `/i18n/ra-i18n.js` (Servicio y Web) con ETag, 304 y 404. Sustituye el `window.i18n` manual (solo escapaba la comilla simple) por el diccionario serializado con el framework; el bloque antiguo queda comentado.
- Culturas soportadas y ruta con prefijo derivadas del registro (`Program.cs` ya no fija `es|en`), respaldo al espanol, `FiltroIdiomaGuardado` (recuerda `IdiomaInterfaz`), selector con los idiomas visibles, `lang`/`dir` dinamicos.
- 34 vistas del Servicio sin literales (Herramientas, Configuracion, paneles...). 17 scripts migrados a `RA.i18n.t` (controlRemoto, mapas, herramientas, solar, operacion, logbook, propagacion, satelites, dxcc, activaciones...).

### feat: Escritorio (Fase 7)
- Selector real de idioma en la configuracion (`OpcionIdioma`, lista del registro; idioma guardado inexistente = espanol; cambio inmediato de los textos con traduccion en tiempo de ejecucion).

### test
- Compartido: 58 nuevos (registro, plurales, marcadores, pseudo, diccionario con comillas/barras/saltos/`</script>`, perfil, formatos). Web: 97 nuevos (paridad de claves y marcadores, claves usadas, escaner de literales de vistas y scripts con linea base, decorador de respaldo, servidor de prueba de localizacion, controlador, integracion con la aplicacion real). Servicio: 10 de integracion. Escritorio: 5.

### docs
- `docs/specs/i18n.md`, ADR-013, `docs/guias/anadir-idioma.md`, `ARQUITECTURA.md`, `ESTRUCTURA.md`, `DEUDA.md` y `PENDIENTES.md`.

## [6.8.0] — 2026-11-24 — Saneamiento tecnico (PRP `prp-saneamiento-tecnico`, fases construibles)

### fix: defectos conocidos (test rojo primero)
- `LogbookApiController.RegistrarQso` usa el indicativo propio configurado (antes `MI0AAA` fijo; queda como reserva si no hay configurado).
- Nuevo `GET /api/logbook/exportar-adif` (el boton "Exportar ADIF" daba 404).
- Escritorio: la importacion de ADIF ahora guarda (`ImportarDesdeFlujoAsync` con `IUnidadDeTrabajo`).
- DXCC de la API local: sin servicio de confirmaciones ya no cuenta `Sincronizado` como confirmado.
- APRS: el origen con SSID (`EA4ABC-9`) ya no se descarta; el SSID se conserva en `PaqueteAprs.Ssid`.
- Waterfall del SDR: FFT sobre la senal IQ compleja (`ProcesadorEspectroIq`), sin plegado ni imagenes falsas.
- `RepositorioPerfilesRadioJson`: reintenta ante bloqueos transitorios y ya no aparta como corrupto un archivo por un error de E/S (causa raiz del test fragil `EscriturasConcurrentes_NoPierdenPerfiles`).
- `AnalizadorPropagacionMlNet`: reloj inyectable (`TimeProvider`) y entrenamiento de un solo hilo; 100 ejecuciones seguidas en verde (causa raiz del test `SfiAlto_BandaAlta_ProbabilidadAlta`).

### chore: dependencias y CI (Fase 1)
- 0 avisos NU1903: SIPSorcery 10.0.17, `SQLitePCLRaw.lib.e_sqlite3` 2.1.14 (y `.android`/`.ios`), `Tmds.DBus.Protocol` 0.21.3.
- `Directory.Build.props` (NuGet Audit alto/critico, modo `all`), `.github/dependabot.yml` (NuGet, Actions y Docker, semanal), `scripts/comprobar_vulnerabilidades.py` + `docs/seguridad/excepciones-vulnerabilidades.json` (excepciones con fecha de revision que vuelven a fallar al vencer), inventario de paquetes (SBOM) en `ci.yml`, `docs/seguridad/licencias.md`.
- `Dockerfile` y `ci.yml` en .NET 10 estable; imagenes con `@sha256`.
- `GenerateDocumentationFile` en los 13 proyectos de biblioteca (0 avisos CS1591). `.gitignore`: `publish-*/`.

### feat: secretos (Fase 4)
- `ConnectionStrings` fuera de `appsettings*.json` de la Web (User Secrets + mensaje claro si falta, `docs/guias/secretos-desarrollo.md`).
- Clave de API de la app de casa: `ResolutorClaveRelay` (almacen cifrado, `ServicioExterno.RelayWeb`, compatible con la configuracion).
- Prueba automatica de secretos en ficheros versionados (`RepositorioSinSecretosTests`).

### feat: salud (Fase 5)
- `/health`, `/health/live` y `/health/ready` en Servicio y Web con `ComprobacionBaseDeDatos` (3 s) y `ComprobacionServicioOpcional` (degradado); cuerpo minimo sin datos internos.

### refactor: contratos, atomicidad y dependencias (Fase 6)
- `IUnidadDeTrabajoIdentidad` (foro y claves de API por una sola puerta, con transaccion en la respuesta del foro).
- La Web ya no referencia `Nativo.ModosDigitales`; prueba de arquitectura de dependencias (`ArquitecturaDeDependenciasTests`).
- `IRepositorioQso.ObtenerRecientesAsync(int)`. Pruebas de contrato del JSON de los DTO. **No se unificaron los DTO duplicados** (DEUDA.md).

### feat: migraciones de PostgreSQL PREPARADAS, NO APLICADAS (Fases 2, 3 y 7)
- `LineaBaseContextoRadioAficionado` y `FechasATimestamptz` en `Infraestructura.Postgres/Migraciones`, historial propio, fabrica de diseno sin conexion, scripts y runbooks en `docs/migraciones/`, ADR-012. Fechas `timestamptz` solo en Npgsql.
- Pruebas contra PostgreSQL real (categoria `Postgres`, 4 pruebas que se saltan sin `RADIOAFICIONADO_PG_PRUEBAS`; en CI usan el servicio existente).

### docs
- 16 especificaciones vivas por area en `docs/specs/` (15 base y `calidad-plataforma.md`), `ARQUITECTURA.md` ampliada, `CONTRIBUIR.md`, ADR-012 y notas en ADR-006 y ADR-008.

## [6.7.0] — 2026-11-24 — Interoperabilidad del log: roster, mapa en vivo, UDP de WSJT-X, Wavelog, N1MM+ y ADIF (PRP `prp-interoperabilidad-log`, Fases 0 a 7)

### feat: motor de necesidades y roster (Fases 3)
- **Aplicacion (logica pura, sin red):** `IndiceLogbook` (conjuntos con contadores, seguro entre hilos; 50 000 contactos evaluados en menos de 50 ms al p95, probado), `EvaluadorNecesidades` (9 categorias: entidad nueva, nueva en banda o modo, zona CQ nueva, cuadricula nueva y en banda, continente nuevo, ya trabajado, ya confirmado), `RosterEnVivo` (caducidad 1 a 120 min, tope de 2000 estaciones, resaltado, reevaluacion), `LimitadorAvisos`, `DetectorDuplicados` (indicativo, banda, modo y hora con tolerancia), `AnalizadorMensajeCq` (CQ DX, POTA, SOTA, TEST y region), resolucion de entidades (catalogo, `TablaPrefijos` cargable, portables `EA8/DL1ABC`) y `PublicadorQsoGuardado` (aviso de contactos guardados con su origen).
- **Dominio:** `CategoriaNecesidad`, `NecesidadIndicativo`, `EntregaQso`, `CamposAdifQso`, contratos, `ConfiguracionInteroperabilidad` (seccion nueva de `configuracion.json`, todo lo externo desactivado por defecto). `ServicioExterno.Wavelog` al FINAL del enum.
- 40 casos de necesidades (criterio del PRP) con el logbook de referencia, mas casos de zona no segura, entidad desconocida y "sincronizado nunca produce confirmado".
- **Servicio web:** pantallas `/Operacion/Roster`, `/Operacion/MapaVivo` y `/Operacion/Interoperabilidad` (es/en, temas por tokens, estados de carga, vacio y error, etiquetas con icono y texto, `aria-live`), hub `/hubs/roster`, API `/api/roster` y `/api/interop` (cabecera `X-Panel-Interop: 1`), filtros, presets guardados, alertas por categoria con limite por minuto y sonido generado en el navegador, responder con la decodificacion propia o por UDP. `ColoreadorIndicativos` y las decodificaciones del panel de operacion se alimentan del evaluador (`claseNecesidad`).
- **Escritorio:** `PanelRosterViewModel` y `PanelRoster.axaml` (pestana Roster, `TextosRoster` es/en, tokens de tema, estados vacio, carga y error).

### feat: mapa en vivo (Fase 4)
- Leaflet local con fondo GeoJSON local de contornos de paises (Natural Earth 1:110m, dominio publico, 171 KB; aviso en `NOTICES.md`), color por necesidad (tamano y trazo distintos) o por banda, edad con atenuacion, trayectos geodesicos, linea gris calculada con la posicion del sol, cambio de paleta en caliente. Teselas en linea solo como opcion explicita desactivada.

### feat: UDP de WSJT-X (Fases 1 y 2)
- Protocolo completo y verificado contra `NetworkMessage.hpp` (esquemas 2 y 3, 17 tipos): `EscritorMensajeWsjtx` ampliado, `AnalizadorMensajesWsjtx` (lector estricto para entrada no confiable) y `MapaModosWsjtx`. **Corrige defectos del servidor anterior:** `HighlightCallsign` leia el Id como si fuera el indicativo, el estado omitia `Tx Message`, la hora de la decodificacion no era UTC, el modo era el nombre en vez del caracter y el cierre y el contacto registrado nunca se emitian.
- `EmisorUdpWsjtx` (puerto efimero, destinos configurables, multicast opcional, negociacion de esquema, latido, estado sin repeticiones, decodificaciones, contacto registrado y ADIF en menos de 1 s, cierre, Replay, reintento con espera creciente, marca "-DEMO") y `ReceptorUdpWsjtx` (desactivado por defecto, loopback, 2048 bytes y 100 datagramas por segundo, conflicto de puerto explicado). `ProcesadorMensajesUdp`: ordenes con efecto real (Clear, Replay, HaltTx, HighlightCallsign, FreeText, Reply) y comprobacion del origen para las que transmiten.
- `MonitorUdp` (500 lineas, contadores, diagnosticos con causa y accion, clientes conectados), prueba de conexion, `GrabadorUdp` y `ReproductorUdp` (formato `.rudp`; los contactos de una grabacion NO se guardan en el logbook).
- `ServidorUdpWsjtx` se conserva en el codigo pero ya no se registra en DI.

### feat: Wavelog, N1MM+ y ADIF (Fases 5 a 7)
- `ClienteWavelog` (ruta, cuerpo y respuestas verificados contra el codigo fuente de Wavelog; prueba sin crear contactos con `/api/qso/true`), `ServicioEntregaWavelog` (subida incremental e idempotente en lotes, aislamiento uno a uno ante un aborto, reintentos 30 s duplicando hasta 15 min y 8 intentos, disyuntor, reenvio por rango, modo automatico en menos de 60 s) y `EstadoEntrega` por contacto. Direccion y clave solo en `IAlmacenCredenciales`; el cliente HTTP sin registradores de peticiones.
- `ParserN1mmXml` (DTD prohibido, sin resolutor, tamano y elementos acotados; formato de la documentacion oficial), `FormateadorN1mm`, `ServicioN1mm`: un contacto borrado o editado en N1MM+ se marca con una nota (`Qso.AnadirNota`), nunca se elimina.
- ADIF: `ADIF_VER` 3.1.6 (verificado en adif.org; antes 3.1.4), campos desconocidos conservados (`CamposAdifQsos`) y reexportados, perfiles generico, WSJT-X, Log4OM y N1MM+, exportacion por rango, importacion con resumen y `VigilanteCarpetaAdif` (cada fichero una sola vez).
- `CargadorPrefijos` (formato cty.dat): tabla de prefijos con excepciones de zona; un fichero danado conserva la tabla anterior.
- Migracion `20261124103436_AgregarInteroperabilidad`: tablas `EntregasQso` (indice unico contacto y destino, CHECK) y `CamposAdifQsos`; reconstruye `RegistrosConfirmacion` (con datos) para el nuevo servicio `Wavelog`.

### fix: seguridad y robustez
- Revision de seguridad dirigida de la superficie nueva: el emisor solo abre loopback si todos sus destinos lo son; el receptor y N1MM+ estan desactivados por defecto y limitan tamano y frecuencia; los errores del fichero de prefijos no repiten su contenido; las grabaciones usan nombres saneados dentro de su carpeta; una grabacion reproducida nunca escribe contactos; 0 claves en registros, respuestas y paginas (probado).

### test
- Dominio 538, Aplicacion 219, Compartido 216, Infraestructura 1381, Servicio 794, Escritorio 192, Web 137, Mobile 17, IA 86: todos verdes (2026-11-24). El test `EscriturasConcurrentes_NoPierdenPerfiles` (control de radio) fallo una vez en una ejecucion en paralelo con otras suites y paso en aislamiento y en la repeticion (fragil por E/S de ficheros; no tocado).
- Modificados por el PRP: `GeneradorAdifTests` (`ADIF_VER` 3.1.6 en lugar de 3.1.4) y dos de paridad de textos (`TextosConfirmacionesTests`, `ConfirmacionesRecursosTests`) por el nuevo servicio `Wavelog` y las claves del roster.

## [6.6.1] — 2026-11-24 — Revision de seguridad de la Fase 4 y Fase 8 construible sin red (PRP `prp-control-rig-hamlib`)

### fix: seguridad (hallazgos de la revision de la Fase 4)
- **[Alta] Servicio local abierto a otras paginas del navegador** (reasignacion de DNS y secuestro de WebSocket entre sitios): `ProteccionLocalMiddleware` rechaza `Host` que no sea localhost, 127.0.0.1 o [::1] (mas `Seguridad:HostsPermitidos`) y `Origin` que no sea el propio Servicio; va el primero de la tuberia. Antes, una pagina hostil abierta en el navegador del usuario podia llamar a los hubs y a la API local (PTT, activar perfiles) y, con reasignacion de DNS, leer el token de sesion local.
- **[Media] XSS en `controlRemoto.js`:** el registro de ordenes insertaba el mensaje de error del equipo de casa con `innerHTML`; ahora es un nodo de texto. Guardia `ControlRemotoJsSeguridadTests` (ningun script de radio asigna HTML dinamico).
- **[Media] El estado "transmitiendo" se borraba** al cerrarse cualquier pagina local aunque otro cliente siguiera transmitiendo (reiniciaba tambien la segunda barrera de 180 s de la Web): `ServicioEstadoOperacion.ClienteLocalDesconectadoAsync` sigue al arbitro.
- **[Baja] Potencia remota:** `NaN`, infinito, negativos y valores mayores de 5000 W se rechazan con 400 antes del radio.
- **[Baja] Mensajes sin eco:** los errores de formato de las ordenes remotas ya no repiten el texto recibido ("Valor no valido.") ni en la respuesta ni en la auditoria.
- **[Baja] Log:** `HubRelayRig` limpia y acorta el `UsuarioId` suplantado antes de escribirlo (anti inyeccion de lineas).
- **[Alta, dependencia] SignalR.Client del Servicio 10.0.0 a 10.0.15** (aviso NU1903 de severidad alta).
- Sin hallazgo en: suplantacion de usuario (la Web fija la identidad y el Servicio compara con el propietario), saltos del limite de 180 s (todo PTT pasa por `ICoordinadorPtt`; el proxy tambien), inyeccion en argumentos de `rigctld` (`ArgumentList` y listas blancas), ruta en la importacion de perfiles (el archivo llega como texto y no se lee ninguna ruta), credenciales en logs. Pendientes menores en `DEUDA.md`.

### feat: empaquetado de Hamlib (Fase 8)
- `Nativo.Rig/Empaquetado`: `ManifiestoHamlib`, `VerificadorPaqueteHamlib` (SHA-256 por archivo, version de `rigctld` solo tras verificar su huella, nombres sin carpetas, sin enlaces simbolicos, binarios no declarados, `rotctld` opcional con aviso) y `EmpaquetadorHamlib` (copia solo lo verificado y vuelve a comprobar la copia). Codigos de salida 0, 1, 2 y 3.
- Proyecto `RadioAficionado.Herramientas.Hamlib` (linea de comandos) y objetivo MSBuild `IncluirHamlibOficial` en `Servicio.csproj`: `dotnet publish -p:HamlibDir=<carpeta>` verifica y copia a `hamlib\bin` y `hamlib\licencias`; `-p:HamlibObligatorio=true` y `-p:HamlibExigirRotctld=true`. Los binarios no se versionan (`.gitignore`).
- `empaquetado/hamlib/hamlib-manifiesto.json` SIN RELLENAR a proposito (no se inventaron huellas): el publish con Hamlib falla hasta rellenarlo (probado).
- `NOTICES.md`: LGPL-2.1 (biblioteca), GPL-2.0 (utilidades como proceso aparte), oferta de codigo fuente. Guia `docs/referencia/hamlib-plataformas-y-empaquetado.md` (Windows, Linux, macOS).
- `docs/adr/ADR-009` (Hamlib, licencia y valores por defecto) y `ADR-010` (Servicio unico dueno del hardware); ADR-005 pasa a vigente; `ARQUITECTURA.md` creado con la arquitectura real; `docs/specs/control-rig.md` ampliado.

## [6.6.0] — 2026-11-24 — Control de radio: relay y seguridad remota, pantallas de configuracion y Escritorio como cliente (PRP `prp-control-rig-hamlib`, Fases 4 a 6)

### feat: relay y seguridad remota (Fase 4)
- `ICoordinadorPtt` (Dominio) y `CoordinadorPtt` (Servicio): arbitro y vigilante de PTT. Un unico titular; el segundo cliente recibe un rechazo explicado (409); limite de 180 s que NO se amplia repitiendo la orden; liberacion cuando el titular se desconecta; **latido** de 500 ms exigido a los clientes remotos (web y movil): sin latido durante 2 s se libera, de modo que perder la conexion libera el PTT en menos de 2 s; al caerse el tunel con la web se liberan los remotos. Reloj inyectable (`TimeProvider`).
- Todo PTT pasa por el coordinador: `ControlRigConCoordinadorPtt` envuelve el control activo (servicios internos, `ServicioOperacionDigital`, prueba de PTT), el hub local usa la conexion como cliente (`local:...`) y el relay y el proxy usan los suyos. Cambiar de perfil o cerrar el radio suelta el PTT antes de cerrar el puerto.
- `ServicioComandosRemotosRig`: atiende los comandos del relay con propietario de la estacion (403 y auditoria para otro usuario), limite de 20 comandos por segundo y usuario (429), validacion con listas blancas, perfiles que llegan de fuera SIEMPRE pendientes, pruebas de CAT y PTT solo con perfiles ya aprobados (nada llega al hardware antes de la aprobacion), contrato de errores con codigos (400, 403, 404, 409, 429, 503, 500). **No existe ningun comando para aprobar**: un tipo desconocido se rechaza (probado).
- Comandos nuevos al FINAL de `TipoComandoRig` (no se renumera nada; un test fija los valores): ListarCatalogo, ListarPerfiles, GuardarPerfil, EliminarPerfil, ActivarPerfil, ProbarCat, ProbarPtt, ObtenerEstadoControlRig, LatidoPtt, ClienteDesconectado, ListarPuertos, ProponerPerfil. `RespuestaRemotoRig` gana `CodigoHttp` y `CodigoMensaje` (parametros opcionales: compatible).
- Auditoria (`RegistroAuditoriaRemota`): usuario, hora, accion, resultado y detalle corto; sin claves, credenciales ni IP; sin saltos de linea (anti inyeccion de lineas en el log). `PropietarioEstacion` (la web comunica el propietario al conectar el Servicio; opcion `Remoto:UsuarioPropietarioId`).
- **Web:** `ControladorTimeoutPtt` CONECTADO de verdad (segunda barrera): `HubRelayRig` registra el PTT al reenviarlo y `HubTunelServicio` sigue el estado real que informa el servicio; al saltar el limite envia la orden con la clave `valor` (antes enviaba `Activar` y el servicio la ignoraba) y `forzar`. `HubRelayRig` quita del payload las claves reservadas (`clienteId`, `forzar`) y pone `web:{conexion}`; al desconectarse el navegador avisa al servicio para soltar su PTT. Tests de aislamiento entre usuarios.
- **Proxy rigctl local (radio compartido):** `ServidorProxyRigctl`, solo 127.0.0.1 (probado desde las demas direcciones del equipo), conjunto cerrado de ordenes (leer y fijar frecuencia, modo y PTT, VFO); toda orden de configuracion se rechaza (`RPRT -9`); el PTT pasa por el coordinador (el limite de 180 s no se puede saltar; probado) y se suelta al cerrarse la conexion. Desactivado por defecto; se activa desde la pantalla de radio (`ajustes-control-rig.json`). Limitacion: sin `\dump_state`.
- **Aprobacion local con token de sesion:** `IValidadorCredencialLocal` + `ServicioTokenSesionLocal` (256 bits al arrancar, permiso `control`, comparacion de tiempo constante) como minimo del middleware cuyo dueno es `prp-plataforma-accesibilidad`. `HubRig.AprobarPerfil(id, token)` y `POST /api/control-rig/perfiles/{id}/aprobar` exigen loopback Y token; la pagina de la app de casa lo recibe en una etiqueta `meta` solo si se sirve a este equipo.

### feat: pantalla de configuracion de radio estilo WSJT-X (Fase 5)
- Una unica interfaz (`radioConfigUi.js`, copia identica en Servicio y Web) con dos transportes: REST local (`radioLocal.js` + `ControlRigApiController`, `/api/control-rig`, con cabecera `X-Panel-Rig` y loopback) y relay SignalR (`controlRadio.js`). Pagina `/es|en/Operacion/Radio` en la app de casa y `/ControlRemoto/Radio` en la Web.
- Fabricante y modelo del catalogo (aviso de estabilidad), valores recomendados al elegir modelo, puertos con nombre de dispositivo, comunicacion completa, PTT, split y transverter, Probar CAT y Probar PTT (con confirmacion), perfiles (activar, editar, eliminar con confirmacion, aprobar), validacion inmediata campo a campo, textos de ayuda, estados vacio, cargando, error y "radio no disponible".
- Solo en local: aprobacion de perfiles pendientes con el detalle completo, radio compartido (activar y puerto), diagnostico de CAT copiable, auditoria de las ordenes remotas, exportar e importar perfiles.
- i18n es/en (195 claves; recursos del Servicio y `radioTextos.js` de la Web, ambos generados de la misma fuente y con test de paridad); temas con tokens `--tema-*` (`radioConfig.css`, sin colores fijos), estado con icono y texto, controles de 44 px, `aria-live`, `aria-invalid`, sin `innerHTML`.
- **Correccion (error latente del control remoto actual):** `controlRemoto.js` enviaba el comando con una forma que no era la de `ComandoRemotoRig` (`comandoId`, `creadoEn` y `payload` como texto) y el servidor lo rechazaba al deserializar. Ahora envia `id`, `payload` como diccionario (`valor`) y `fechaCreacion`, manda latidos de PTT y refleja en el boton el PTT soltado por el servicio.
- `CambiarModo` del servicio entiende `USB` y `LSB` (SSB con banda lateral).

### feat: Escritorio como cliente del Servicio (Fase 6)
- `ClienteRigServicio : IControlRig` (SignalR contra `/hubs/rig`, reconexion con espera creciente; PTT rechazado -> `InvalidOperationException` con el motivo), `LocalizadorServicioLocal` (comprueba `/health`, inicia el Servicio o explica como hacerlo; nunca bloquea ni lanza), `TextosRig` es/en y `PanelRigViewModel` en modo servicio (lista de perfiles del Servicio, modo respaldo, estados vacio y error); el audio y el waterfall siguen locales. `PanelDxClusterViewModel` sintoniza el spot por el Servicio.
- **Sin borrar nada (Art. 5):** el codigo antiguo de CAT directo del Escritorio sigue en el repositorio pero sin camino de entrada desde DI (propuesta de borrado en `PENDIENTES.md`).
- SignalR.Client 10.0.15 en Escritorio (10.0.0 tenia un aviso de severidad alta).

### test
- Servicio 566 (antes 394), Web 130 (antes 111), Dominio 529, Aplicacion 129, Compartido 216, Infraestructura 1235, Escritorio 178 (antes 120), Mobile 17: todos en verde.
- `OperacionIntegracionTests.GetApiSatelites_RetornaOkConPases` usa un doble de `IServicioSatelites` y ya no depende de la red.

### Pendiente de este PRP (no construido aqui)
- Fases 7 y 8: movil (extraida a `prp-movil-control-remoto`), empaquetado de Hamlib con licencias, ADR-009, ADR-010 y `ARQUITECTURA.md`. La spec viva se completa al archivar (se amplio con las Fases 4 a 6).

## [6.5.0] — 2026-11-24 — Control de radio universal: linea base, catalogo Hamlib, perfiles y paridad con WSJT-X (PRP `prp-control-rig-hamlib`, Fases 0 a 3)

### test: linea base (Fase 0)
- `docs/specs/control-rig.md` con el comportamiento ACTUAL del control de radio (incluidas sus carencias) y pruebas de caracterizacion (`ControlRigCaracterizacionTests`, `ServicioEstadoOperacionCaracterizacionTests`, `ControlRigRegistroCaracterizacionTests`) con un `rigctld` falso en loopback (`ServidorRigctldFalso`).
- **Hallazgo y correccion (log del 2026-04-11):** la autodeteccion del CAT nativo, si ningun protocolo respondia, dejaba la conexion "abierta" sin protocolo: `EstaConectado` era true, `ObtenerEstadoAsync` fallaba con "No hay conexion activa" y el polling se cerraba en silencio. Ahora `ClienteCatSerial.ConectarAsync` cierra el puerto y lanza un error claro. La deteccion se extrajo a `DetectorProtocoloCat` (misma logica, probada con respuestas simuladas).
- **Hallazgo:** `ClienteRelaySignalR` necesita un `IControlRig` y el Servicio no registraba ninguno (las pruebas existentes quitaban todos los servicios hospedados y no lo veian). Corregido en la Fase 2 con `ControlRigActivo`.

### feat: catalogo de radios y motor Hamlib (Fase 1)
- `ParserCatalogoHamlib` (`rigctl -l`, texto en columnas) y `ParserCapacidadesHamlib` (`rigctl -m N -u`), probados con capturas REALES de Hamlib 4.6.1 (304 modelos: 251 estables, 49 beta, 4 alfa) guardadas como fixtures. Si una version nueva cambia el formato, las pruebas y el servicio lo detectan (`FormatoHamlibInesperadoException`) y se usa la ultima copia valida.
- `ServicioCatalogoRadios`: catalogo del motor, copia en disco con la version del motor y respaldo de los 41 modelos del CAT nativo.
- `EquivalenciasModeloRadio`: tabla de los 41 modelos nativos con su id y nombre en Hamlib 4.6.1, validada contra la captura (IC-7400 y TH-D75 no existen en 4.6.1 y siguen en el respaldo; FT-1200, FT-3000 y FT-5000 se marcan como equivalencia aproximada con FTDX-1200/3000/5000).
- `LocalizadorHamlib` (variable `RADIOAFICIONADO_HAMLIB_DIR`, carpeta de la aplicacion, PATH, copia de WSJT-X, instalador de Hamlib; nunca descarga nada).
- `GestorProcesoRigctld` + `ConstructorArgumentosRigctld` + `DisyuntorMotor`: arranque de `rigctld` SIEMPRE con `-T 127.0.0.1` (verificado con el motor real), `ArgumentList` sin shell, rechazo de valores que empiecen por guion o lleven caracteres de control, puerto TCP libre, espera de aceptacion de conexiones, supervision con reinicio y espera creciente (1, 2, 4, 8 s), disyuntor de 5 fallos en 60 s ("motor no disponible"), parada limpia, objeto de trabajo de Windows (el hijo muere con el padre) y limpieza de huerfanos por archivo de PID.
- Pruebas con el motor REAL (modelo Dummy) cuando hay Hamlib: arranque, lectura y cambios, solo loopback (se prueba desde las demas direcciones del equipo), parada que libera el puerto y reinicio en menos de 10 s tras matar el proceso.
- **Hallazgo con el motor real:** `rigctld` sigue escuchando aunque no consiga abrir el radio (puerto inexistente) y su salida llega por bloques, no en vivo; por eso no se puede detectar el fallo leyendo su salida. La activacion verifica con una lectura real (ver Fase 2) y el puerto se comprueba antes de lanzarlo.

### feat: perfiles de radio y Servicio dueno unico (Fase 2)
- Dominio: `PerfilRadio` (registro), `ModeloCatalogo`, `CapacidadesModelo`, `ICatalogoRadios`, `IRepositorioPerfilesRadio`, `IGestorMotorRig`, `IEnumeradorPuertos`, `IComprobadorPuertoSerie`, `IDiagnosticoCat`. NO se crea `ICoordinadorPtt` (es de la Fase 4).
- Aplicacion: `ValidadorPerfilRadio` (listas blancas: modelo del catalogo, baudios, bits, puertos enumerados y rechazo de entradas maliciosas en perfiles de fuera; sin radios de red ni rigctld externo desde fuera), `GestorPerfilesRadio` (nombre unico, aprobacion local, borrado con confirmacion y desconexion previa), `ExportadorPerfilesRadio`, `DerivadorValoresPerfil`.
- Servicio: `RepositorioPerfilesRadioJson` (`perfiles-radio.json` atomico, sin credenciales; NO toca la base de datos), `ServicioConexionRig` (dueno unico del hardware: activar cierra por completo la conexion anterior y libera el puerto; comprueba el puerto antes de abrirlo; verifica con una lectura real que el radio contesta; libera el PTT con confirmacion si se transmite), `ControlRigActivo` (el `IControlRig` registrado en DI), `InicializadorPerfilesRadio` (migracion unica de `configuracion-rig.json` a perfiles), `TextosControlRig` (mensajes es/en por codigo).
- **Respaldo nativo:** si el motor no esta disponible y el perfil tiene modelo nativo, se usa el CAT directo con aviso en pantalla ("Modo respaldo"); si el motor cae 5 veces seguidas en 60 s se deja de reiniciar y se ofrece el respaldo (`ActivarRespaldoAsync`).
- `MigradorConfiguracionRig` + `LectorConfiguracionRigHeredada`: lee los dos formatos de `configuracion-rig.json` (Escritorio y Servicio). Una fuente da un perfil; dos iguales dan uno; dos distintas dan dos con nombres distintos y ninguno se activa solo. El perfil migrado conserva el control que ya usaba el usuario (CAT nativo o rigctld externo).
- `ServicioEstadoOperacion` y `HubRig` usan el servicio de conexion. La orden heredada `ConectarRig(ConfiguracionConexionDto)` sigue funcionando: crea o reutiliza el perfil "Conexion rapida" y lo activa (la pantalla actual no cambia).
- `HubRig`: nuevos metodos `ObtenerCatalogoRadios`, `ListarPuertos`, `ProponerPerfil`, `ListarPerfiles`, `GuardarPerfil`, `EliminarPerfil`, `AprobarPerfil`, `ActivarPerfil`, `ActivarRespaldo`, `ProbarCat`, `ProbarPtt`, `ExportarPerfiles`, `ImportarPerfiles`, `ObtenerDiagnosticoCat(Texto)` y `ObtenerEstadoControlRig`. Las que cambian la configuracion solo se aceptan desde loopback.

### feat: paridad con WSJT-X (Fase 3)
- Valores propuestos derivados de las capacidades del modelo (baudios = el mayor de la lista blanca dentro del rango anunciado; bits, paridad, parada y flujo anunciados; PTT por CAT si el modelo lo sabe y, si no, RTS).
- Comunicacion completa por perfil: baudios, bits de datos, paridad, bits de parada, control de flujo (ninguno, hardware, XON/XOFF) y estado en reposo de DTR y RTS por separado (`-C data_bits`, `stop_bits`, `serial_parity`, `serial_handshake`, `dtr_state`, `rts_state`, verificados con `rigctl -L`).
- PTT: CAT, DTR, RTS o VOX; puerto propio para DTR/RTS (`-P` y `-p`). Con el CAT nativo se manejan las lineas del puerto directamente (`ControlRigConMetodoPtt`); con VOX la aplicacion no activa el PTT.
- Split: ninguno, del radio (`ControlRigConSplit`: activa el split y pone el VFO B en frecuencia + desplazamiento) y simulado (cambia la frecuencia antes del PTT y la restaura siempre despues, aunque falle el PTT; probado con el motor real).
- Desplazamiento de transverter por perfil (`ControlRigConTransverter`): el usuario ve la frecuencia de banda y el radio recibe la de FI.
- Pruebas de CAT (lee la frecuencia en menos de 5 s o da el motivo) y de PTT (maximo 2 s, libera SIEMPRE; si no se confirma la liberacion se desconecta el radio por seguridad).
- Puertos con nombre de dispositivo (`EnumeradorPuertosSistema`: registro de Windows y sysfs de Linux), exportar e importar perfiles (sin puertos, host ni credenciales; los importados quedan pendientes), diagnostico de CAT en vivo (`RegistroDiagnosticoCat`, 500 intercambios, copiable).
- Hasta la Fase 4 el PTT conserva el comportamiento actual: sin arbitro ni limite de 180 s.

### Pendiente de este PRP (no construido aqui)
- Fases 4 a 8: relay y seguridad remota, `ICoordinadorPtt`, proxy de radio compartido, interfaces (Web y local), Escritorio como cliente, movil, empaquetado y licencias.
- El Escritorio (`PanelRigViewModel`) sigue abriendo el hardware por su cuenta hasta la Fase 6: dos aplicaciones aun pueden pelear por el mismo puerto (el Servicio ya detecta que esta ocupado).

## [6.4.0] — 2026-11-24 — Confirmaciones de QSO: interfaces y automatización (PRP `prp-confirmaciones-qso`, Fases 5 y 6)

### feat: fachada compartida del panel (Fase 5)
- `IServicioPanelConfirmaciones` + `ServicioPanelConfirmaciones` (Dominio/Infraestructura): ajustes sin secretos, credenciales cifradas (`IAlmacenCredenciales`; nunca se devuelven), comprobación de configuración (sin red), resumen por servicio, vista previa, envío, descarga, listado de contactos con estado y filtros, informe CSV y avisos. La usan el Servicio local y el Escritorio, para que hagan exactamente lo mismo.
- Ajustes persistidos en `ConfiguracionCompleta.Confirmaciones` (`configuracion.json`; solo tipos sin secretos, con test que lo impide): usuario/correo, ruta de TQSL, ubicaciones por indicativo, plantilla de argumentos, automatización. Las contraseñas y la clave de API de Club Log viven solo en el almacén cifrado; al cambiar de cuenta se borran las de la cuenta anterior. Los clientes se actualizan al guardar y antes de cada operación.
- Validación de ajustes con mensaje "campo: motivo" (correo, plantilla con `{entrada}` y `{salida}`, intervalos, servicios permitidos, longitudes y caracteres de control).
- Filtros del logbook: servicio, estado (`SinEnviar` incluye los contactos sin registro) y rango de fecha del último envío; `confirmado` solo con confirmación real (LoTW, eQSL o QSL de papel recibida; Club Log no confirma).
- `ExportadorPendientesConfirmaciones`: CSV de por enviar, enviados sin confirmar y rechazados por servicio (indicativo, fecha, banda, modo, motivo) con neutralización de fórmulas (`=`, `+`, `-`, `@`).
- `EtiquetaBanda.ObtenerEtiqueta()` ("20m", "1.25m") en Dominio para informes y listados.

### feat: panel en el Servicio web local (Fase 5)
- `ConfirmacionesApiController` (`/api/confirmaciones/*`): resumen, ajustes, credenciales, probar, vista previa, enviar, descargar, contactos, exportar pendientes, QSL en papel (enviada, recibida, pendientes) y avisos. Contrato: 400 campo y motivo, 403 sin cabecera, 404, 409 envío en curso, 503 pausa o fallo del servicio o de la firma, 500 genérico sin detalle (el detalle va al registro). Ninguna respuesta incluye credenciales.
- Las operaciones que cambian estado o gastan credenciales exigen la cabecera `X-Panel-Confirmaciones: 1` (`RequiereCabeceraPanel`): una página abierta en el mismo equipo no puede lanzar un envío contra `localhost` (la cabecera propia fuerza la comprobación previa CORS).
- Página `/Operacion/Confirmaciones` (vista, parcial, `confirmaciones.js`, `confirmacionesComun.js`, estilos solo con tokens `--tema-*`): tarjetas por servicio con contadores, configurado/sin configurar y pausa, botones Probar, Vista previa, Enviar (con confirmación) y Descargar, formularios con campos de contraseña, detección de TQSL, ubicaciones por indicativo, automatización, QSL en papel, avisos y ayuda; estados de carga, vacío y error con reintento; el estado va con icono, texto y borde (nunca solo color); todo escrito con DOM sin `innerHTML`.
- Logbook: `LogbookApiController` ya no usa `Sincronizado` como "confirmado": usa `RegistroConfirmacion` y devuelve `confirmaciones` por contacto; nuevos parámetros `servicio`, `estado`, `envioDesde`, `envioHasta`; filtros y columna de estado con chips en `_Logbook.cshtml` y `logbook.js` (estados de carga, vacío y error).
- i18n es/en: 96 claves `Nav_`/`Titulo_`/`Conf_` en los dos `.resx`, lista explícita `ClavesConfirmaciones` para el JavaScript y tests de paridad y de uso.
- **Corrección de un fallo previo encontrado al probar:** `AddLocalization` usaba `ResourcesPath = "Resources"` con el marcador `RecursoCompartido` dentro de esa carpeta; el localizador buscaba `...Resources.Resources.RecursoCompartido`, no encontraba el recurso y las vistas mostraban las CLAVES (`Nav_Logbook`...) en lugar de los textos. Corregido en `Program.cs` (una línea) con test de regresión.

### feat: panel y logbook en Escritorio (Fase 5)
- `PanelConfirmacionesViewModel`, `Vistas/PanelConfirmaciones.axaml` y pestaña nueva: mismas funciones que la web (tarjetas, ajustes, credenciales en campos de contraseña que se vacían, probar, vista previa, enviar y eliminar credenciales con segunda pulsación para confirmar, descargar, informe CSV con selector de ruta, QSL en papel, automatización, avisos), con estados de carga, vacío y error con reintento, ayuda y mensajes con icono. Solo recursos de tema.
- `TextosConfirmaciones` (es/en, español por defecto, idioma de la configuración, cambio en caliente): Escritorio no tenía sistema de recursos; usa las mismas claves `Conf_*` que el Servicio.
- Logbook: columnas "Confirmado" y "Confirmaciones" (por servicio con icono y texto), filtros por servicio, estado y fecha del último envío (con la fachada), estado vacío y de carga; sin la fachada se comporta como antes.

### feat: automatización (Fase 6)
- `EjecutorAutomatizacionConfirmaciones` + `BucleAutomatizacionConfirmaciones` + `EstadoAutomatizacionConfirmaciones`: envío "al guardar un contacto" (se detecta un contacto nuevo comparando el número de contactos cada 30 s: envío en menos de 60 s, con revisión completa cada 10 min), envío periódico (mínimo 5 min) y descarga periódica (LoTW y eQSL). TODO DESACTIVADO POR DEFECTO; con el modo desactivado el ciclo no hace ni una llamada.
- Reutiliza el disyuntor y los reintentos de `ServicioEnvioConfirmaciones` (5 fallos seguidos pausan 15 min y se avisa); la descarga tiene su propio contador (5 fallos seguidos pausan 60 min). Un fallo de un servicio no impide los demás ni tumba el bucle.
- Avisos de novedades (enviados, rechazados, confirmaciones nuevas, pausas, servicio sin configurar, errores), configurables y visibles en los dos paneles.
- Si el Servicio local y el Escritorio están abiertos a la vez solo uno automatiza (bloqueo de fichero exclusivo en la carpeta de datos del usuario), para no enviar dos veces. Alojado como `BackgroundService` en el Servicio y como tarea de fondo en Escritorio (se detiene al salir).

### Tests
- Infraestructura.Tests 1009 (78 nuevos: fachada, automatización, informe CSV, estado, DI y persistencia de ajustes), Servicio.Tests 270 (72 nuevos: API, logbook, integración HTTP con configuración y credenciales en memoria, i18n), Escritorio.Tests 120 (67 nuevos: panel, textos, logbook; los de escaneo de colores fijos siguen en verde), Dominio.Tests 515 (9 nuevos), Compartido.Tests 216 (escaneo de colores en css/js/cshtml: verde), Aplicacion 29, Web 111, Mobile 17
- IA.Tests 85 de 86: falla solo `AnalizadorPropagacionMlNetTests.SfiAlto_BandaAlta_ProbabilidadAlta` (flaky conocido, no relacionado)
- Ningún test existente cambiado

### Archivos modificados o nuevos
- Dominio: `Configuracion/ConfiguracionConfirmacionesGuardada.cs`, `ConfiguracionCompleta.cs`, `Interfaces/IServicioPanelConfirmaciones.cs`, `ObjetosDeValor/EtiquetaBanda.cs`
- Infraestructura: `Confirmaciones/{ServicioPanelConfirmaciones,ExportadorPendientesConfirmaciones,EstadoAutomatizacionConfirmaciones,EjecutorAutomatizacionConfirmaciones,ControlEnviosConfirmaciones}.cs`, `ConfiguracionServicios.cs`
- Servicio: `Controllers/{ConfirmacionesApiController,LogbookApiController,OperacionController}.cs`, `Servicios/ServicioAutomatizacionConfirmaciones.cs`, `Views/{Operacion/Confirmaciones,Paneles/_Confirmaciones,Paneles/_ConfTextos,Paneles/_Logbook,Operacion/Logbook,Shared/_LayoutApp}.cshtml`, `wwwroot/js/{confirmaciones,confirmacionesComun,logbook}.js`, `wwwroot/css/paneles.css`, `Resources/*`, `Program.cs`
- Escritorio: `ViewModels/{PanelConfirmacionesViewModel,TextosConfirmaciones,PanelLogbookViewModel,VentanaPrincipalViewModel}.cs`, `Vistas/{PanelConfirmaciones,PanelLogbook,VentanaPrincipal}.axaml`, `App.axaml.cs`

## [6.3.0] — 2026-11-24 — Sistema de temas y diseño de interfaz: catálogo, contraste, web y datos (PRP `prp-sistema-temas-ux`, Fases 0 a 3)

### docs/test: línea base (Fase 0)
- `docs/specs/interfaz-temas.md`: comportamiento ACTUAL de temas y colores (un único aspecto oscuro, variables `--color-*`/`--ra-*`, Bootstrap 5.3.3 sin tema, sin persistencia ni `prefers-*`) con el inventario medido de colores fijos
- Tests de caracterización: `ConfiguracionApiControllerCaracterizacionTests` (7, Servicio) y `ConfiguracionGeneralCaracterizacionTests` (3, Dominio); `lint_specs.py` sin errores ni avisos

### feat: catálogo de temas y contraste en Compartido (Fase 1)
- `CatalogoTemas` con los 8 temas base (azul claro POR DEFECTO, oscuro, suave oscuro, suave cálido, contraste claro y oscuro, daltonismo claro y oscuro), 28 tokens semánticos por tema (fondo, texto, borde, acento, foco y cuatro estados con base, fondo, texto y "sobre") y `PaletaDatos` (8 series, rampa del waterfall, filtro de teselas)
- `CalculadorContraste` (luminancia relativa y razón WCAG 2.x, saturación HSV), `ValidadorColor` (hexadecimal estricto `#rrggbb`, límite de 64 KB para temas importables), `GeneradorDePares` y `PreferenciasApariencia` (validación y fusión del objeto `preferencias_ui`, límite 4 KB)
- `CatalogoComandos` (atajos que ya existían en operación más navegación `g`+letra, `?` y `Ctrl+K`)
- Proyecto de tests nuevo `RadioAficionado.Compartido.Tests` (en la solución): AA 4,5:1 en todos los pares de todos los temas, AAA 7:1 en alto contraste, 3:1 en bordes, foco y series de datos, saturación ≤ 35 % y sin blancos ni negros puros en los suaves, luminosidad ≥ 3:1 del par correcto/error en daltonismo
- `RadioAficionado.Mobile` referencia ahora a Compartido (compila)
- `NOTICES.md` con el aviso MIT de Primer (estructura de referencia; valores de color propios)

### feat: temas en la app de casa y en la Web pública (Fase 2)
- `ExportadorTemaCss` genera la hoja `:root[data-tema=...]` en ejecución (sin CSS de colores escritos a mano); solo emite valores validados; `RecursosTemas` sirve `ra-temas.js`, el puente de Bootstrap y el script de arranque embebidos en Compartido (un único origen para las dos webs)
- Puente de Bootstrap 5.3.3 a los tokens (variables `--bs-*`, botones, formularios, tablas, tarjetas, menús, avisos, insignias), foco visible, iconos de estado, `prefers-reduced-motion`, `forced-colors` y `prefers-contrast`
- Script de arranque en la cabecera (sin parpadeo, sin almacenamiento del navegador) y `ra-temas.js` (IIFE): cambio en caliente, evento `ra-tema-cambiado`, "automático" que sigue al sistema
- Persistencia: app de casa en `ConfiguracionGeneral` (`Tema`, `TemaElegidoPorUsuario`, `TamanoTexto`, `Densidad`, `ReducirMovimiento`, `OnboardingCompletado`) por `POST /api/configuracion/preferencias` (400 con campo y motivo); Web en cookie `ra_tema` y `PUT /api/preferencias-ui` (401, 400, 413, 500) sobre `usuarios.preferencias_ui`
- `sitio.css` (Servicio y Web), `operacion.css` y `paneles.css` migrados a `var(--tema-*)` con los nombres antiguos conservados como ALIAS; colores de vistas Razor migrados; selector de tema con ayuda y estado en el layout de las dos webs; `data-bs-theme` ya no está fijo ni el cuerpo lleva `bg-dark text-light`
- Migración de `usuarios.preferencias_ui` PREPARADA y NO aplicada: `docs/migraciones/postgres-usuarios-preferencias-ui.md` (la lectura tolera que la columna no exista)
- Test de escaneo (`EscaneoColoresFijosTests`): falla si aparece un color fijo en hojas, scripts y vistas web, si un `--tema-*` no existe o si desaparece un alias

### feat: paletas de datos por tema (Fase 3)
- Waterfall: paleta del tema (`RaTemas.rampaWaterfall`) y recoloreado en caliente de la zona ya dibujada; cursores TX/RX con los colores del tema
- Chart.js (propagación, índice solar, estadísticas): series, ejes y rejillas del tema con repintado al cambiar (`RaTemas.registrarGrafico`)
- Leaflet: colores de bandas, marcadores y líneas desde la paleta; teselas claras u oscuras del mismo proveedor en la app de casa y filtro por tema en la Web; espectro con colores de la paleta de datos
- Paletas de los temas de daltonismo: serie de Okabe e Ito ajustada y rampa de luminosidad monótona (sin depender de rojo y verde)

### Tests
- Compartido.Tests 152 (nuevo), Dominio.Tests 506 (+6), Servicio.Tests 198 (+31, incluye 5 de integración de temas), Web.Tests 111 (+22)
- Ningún test existente cambiado

### Archivos modificados
- Compartido: `Temas/*`, `Comandos/CatalogoComandos.cs`, `Temas/Recursos/*` (recursos embebidos), `RadioAficionado.Compartido.csproj`
- Dominio: `ConfiguracionGeneral` (campos de apariencia)
- Servicio: `TemasController`, `ConfiguracionApiController` (apariencia), `_LayoutApp.cshtml`, CSS y JS migrados, recursos `Tema_*`
- Web: `TemasController`, `PreferenciasUiApiController`, `RepositorioPreferenciasUi`, `CookieTema`, `CuentaController` (cookie al iniciar sesión), `_Layout.cshtml`, CSS y JS migrados, `Program.cs`
- Mobile: referencia a Compartido

### feat: temas en Escritorio (Avalonia 11) y Móvil (Avalonia 12) (Fase 4)
- Un único catálogo: `ExportadorTemaAvalonia` (Compartido, sin dependencia de Avalonia) genera los recursos de cada tema (28 tokens como pincel y como color, velos del acento, 8 series de datos, paradas del waterfall y los 8 alias antiguos de Escritorio); `InterpoladorPaleta` genera la rampa de 256 colores del waterfall
- `ServicioTemas` + `ResolutorTemaInicial` (Compartido): tema inicial con las mismas reglas que la web (azul claro por defecto; contraste del sistema si lo pide; "automático" sigue al modo claro u oscuro), cambio en caliente, persistencia y degradación elegante si falla la lectura
- Adaptador de Avalonia en `Compartido/TemasAvalonia` (NO se compila en Compartido; lo enlazan Escritorio y Móvil y se compila contra la versión de Avalonia de cada uno): `AplicadorTemaAvalonia` (recursos de `Application` + variante Fluent clara u oscura + `SystemAccentColor`), `DetectorPreferenciasSistemaAvalonia` (modo oscuro, contraste alto y suscripción a cambios), `AlmacenPreferenciaTemaConfiguracion` (`ConfiguracionGeneral.Tema`), `TemaToken` (propiedades adjuntas para enlazar un color de tema por NOMBRE desde un ViewModel y que siga al tema) y `RegistroTemas.AgregarTemasAvalonia`
- Migración de colores fijos de las vistas con un script por matiz y rol: 513 atributos hexadecimales (Escritorio 440, Móvil 73) y 73 `Foreground="White"` pasan a `{DynamicResource Tema...}`; el texto sobre fondos rellenos usa el token "sobre-X" correspondiente; los 8 recursos de `VentanaPrincipal` pasan a alias de tema
- ViewModels de propagación, DXCC y mapa devuelven nombres de color de tema (`correcto`, `error`, `serie-6`...) en lugar de hexadecimales
- `ControlWaterfall`: paleta del tema aplicada en caliente (`AplicarPaleta`), fondo sin señal del tema y nombre accesible (`AutomationProperties`)
- Escritorio: pestaña "Apariencia" en la ventana de configuración (selector con ayuda y cambio inmediato); `ConfiguracionViewModel` conserva al guardar los ajustes de apariencia que aún no edita (antes se pisaban con el valor por defecto)
- Móvil: selector de tema en la pestaña de configuración y zonas táctiles de 44 px como mínimo (estilo global en `App.axaml`)
- `RequestedThemeVariant` ya no está fijo a Dark en ninguna de las dos apps
- Tests: `Compartido.Tests` (+64: exportador, interpolador, servicio y resolutor), `Escritorio.Tests` (+41: escaneo de colores fijos en vistas y código de Escritorio y Móvil, recursos existentes, almacén, pestaña de apariencia, colores de propagación), proyecto nuevo `Mobile.Tests` (17)

## [6.2.0] — 2026-11-23 — Confirmaciones de QSO: seguridad y firma, estado, envío y cruce (PRP `prp-confirmaciones-qso`, Fases 1 a 4)

### feat: LoTW firmado y credenciales protegidas (Fase 1)
- `IAlmacenCredenciales` + `AlmacenCredencialesProtegido` (Microsoft.AspNetCore.DataProtection 10.0.15, sin vulnerabilidades conocidas; DPAPI en Windows): credenciales cifradas en `%LOCALAPPDATA%/RadioAficionado/seguridad`, claves por servicio e indicativo
- `IFirmadorLoTW` + `FirmadorTqsl` (TQSL como proceso, `ArgumentList`, sin shell, timeout, temporales privados con borrado garantizado, errores tipados) + `IEjecutorProcesos`/`EjecutorProcesos` + `DetectorTqsl`
- `ClienteLoTW`: firma y sube el `.tq8` (campo `upfile`); sin firmador utilizable no se envía nada; el ADIF plano nunca se sube. Ruta de subida configurable (`/lotw/upload`)
- Los clientes HTTP de LoTW, eQSL y Club Log se registran sin los registradores de `IHttpClientFactory` (`AgregarClientesDeConfirmaciones`); tests que fallan si una contraseña aparece en un log
- `ConfiguracionLoTW`: plantilla de argumentos de TQSL, ubicación por indicativo (`Ubicaciones`), tiempo de espera; la contraseña en memoria se migra al almacén y se vacía

### feat: estado de confirmación por contacto y servicio (Fase 2)
- `EstadoConfirmacion`, entidad `RegistroConfirmacion` con transiciones validadas, `IRepositorioConfirmaciones` + `RepositorioConfirmaciones`, tabla `RegistrosConfirmacion` (índice único `(QsoId, Servicio)`, CHECK, FK en cascada) y migración EF; `SCHEMA.md` actualizado

### feat: envío incremental e idempotente (Fase 3)
- `ServicioEnvioConfirmaciones` (vista previa, validación previa, envío por lotes con estado guardado tras cada lote, reintentos con espera exponencial con tope, disyuntor tras 5 fallos, bloqueo de envíos simultáneos) + `ValidadorContactosEnvio` + `ControlEnviosConfirmaciones`
- Varios indicativos en LoTW: cada contacto se firma con la ubicación de su indicativo propio
- QSL en papel: `ServicioQslPapel` (enviada = Enviado, recibida = Confirmado) con el medio `ServicioExterno.QslPapel`

### feat: descarga, cruce y premios (Fase 4)
- `ParserConfirmacionesAdif`, `CruzadorConfirmaciones` (indicativo normalizado, tolerancia ±30 min configurable, banda, grupo de modo; elige el más cercano y avisa de ambigüedad; nunca marca un contacto que no corresponde), `NormalizadorIndicativo`, `GrupoModo`
- `ServicioConfirmaciones.DescargarYCruzarAsync` / `ConsultarConfirmacionesAsync`: descarga, parsea, cruza y persiste Confirmado con fecha; ya no devuelve siempre una lista vacía
- Premios: `ConfirmacionesParaPremios` + `EstadisticasAwards.CalcularTodosConfirmados`; un contacto solo Enviado no cuenta. `DxccApiController` ya no toma `Sincronizado` por confirmación

### Tests
- Dominio.Tests: cruce con 69 casos en línea, normalización, grupos de modo, transiciones, premios
- Infraestructura.Tests: almacén cifrado, firmador con ejecutable falso, ejecutor real, cliente LoTW firmado, registro HTTP sin credenciales, repositorio sobre SQLite en memoria (índice único, FK, CHECK), validación, envío (idempotencia, interrupción, reintentos, disyuntor, varios indicativos), descarga y cruce, QSL de papel, registro en DI
- Servicio.Tests: DXCC sobre confirmaciones reales

### Archivos modificados
- src/RadioAficionado.Dominio/Interfaces/IClienteLoTW.cs, IServicioConfirmaciones.cs (QslPapel, ResultadoSubida ampliado, ResultadoDescarga, métodos nuevos)
- src/RadioAficionado.Dominio/Awards/EstadisticasAwards.cs
- src/RadioAficionado.Infraestructura/Confirmaciones/ClienteLoTW.cs, ClienteEQsl.cs, ClienteClubLog.cs, ServicioConfirmaciones.cs
- src/RadioAficionado.Infraestructura/ConfiguracionServicios.cs, Persistencia/ContextoRadioAficionado.cs, RadioAficionado.Infraestructura.csproj (+DataProtection)
- src/RadioAficionado.Infraestructura.Sqlite/Migraciones/ContextoRadioAficionadoModelSnapshot.cs
- src/RadioAficionado.Servicio/Controllers/DxccApiController.cs

### Archivos creados
- Dominio: Confirmaciones/{EstadoConfirmacion,RegistroConfirmacion,NormalizadorIndicativo,GrupoModo,CruzadorConfirmaciones}.cs, Dxcc/ConfirmacionesParaPremios.cs, Interfaces/{IAlmacenCredenciales,IFirmadorLoTW,IRepositorioConfirmaciones,IServicioEnvioConfirmaciones,IServicioQslPapel,ConfiguracionConfirmaciones}.cs
- Infraestructura: Seguridad/AlmacenCredencialesProtegido.cs, Confirmaciones/{EjecutorProcesos,DetectorTqsl,FirmadorTqsl,ResolutorCredenciales,ParserConfirmacionesAdif,ControlEnviosConfirmaciones,ValidadorContactosEnvio,ServicioEnvioConfirmaciones,ServicioQslPapel}.cs, Persistencia/{RepositorioConfirmaciones.cs,Configuraciones/RegistroConfirmacionConfiguracion.cs}
- Infraestructura.Sqlite: Migraciones/20261123222810_AgregarRegistrosConfirmacion(.Designer).cs
- Tests: Dominio.Tests/Confirmaciones/*, Infraestructura.Tests/Confirmaciones/* (13 ficheros nuevos), Servicio.Tests/Controllers/DxccApiControllerConfirmacionesTests.cs

---

## [6.1.0] — 2026-06-13 — snake_case en Postgres (ADR-008 Opción A) + despliegue

### refactor: nomenclatura snake_case en PostgreSQL para `ContextoRadioAficionado`
- `EFCore.NamingConventions` 10.0.1 + `UseSnakeCaseNamingConvention()` SOLO en `AgregarPostgres()`
- Eliminado `ToTable("Qsos")`/`ToTable("Activaciones")` de la config Fluent compartida: el nombre se deriva del `DbSet`, así Postgres lo mapea a `qsos`/`activaciones` y SQLite (sin convención) lo mantiene como `Qsos`/`Activaciones` — el escritorio NO se rompe
- Tablas, columnas, índices y constraints de QSO/Activaciones ahora 100% snake_case en Postgres (Art. 23)

### deploy: migración en producción (ham.felcos.es) preservando datos
- Backup `pg_dump` previo + rename en transacción (`ALTER TABLE/COLUMN/INDEX RENAME`), tablas vacías (0 filas)
- Publish `linux-arm64` self-contained, swap de binarios preservando `appsettings.Production.json` y `logs/`
- Verificado: web 200, `/Logbook` 200, EF generando SQL snake_case sin errores

### Archivos modificados
- src/RadioAficionado.Infraestructura.Postgres/ConfiguracionPostgres.cs (+ UseSnakeCaseNamingConvention)
- src/RadioAficionado.Infraestructura.Postgres/RadioAficionado.Infraestructura.Postgres.csproj (+ EFCore.NamingConventions)
- src/RadioAficionado.Infraestructura/Persistencia/Configuraciones/QsoConfiguracion.cs (- ToTable)
- src/RadioAficionado.Infraestructura/Persistencia/Configuraciones/ActivacionConfiguracion.cs (- ToTable)

### Archivos creados
- docs/migraciones/postgres-qsos-snakecase.md (runbook, ejecutado)

---

## [6.0.0] — 2026-05-26 — WebRTC real, merge a main, verificacion migracion claves_api

### feat: WebRTC real con SIPSorcery (reemplaza stub)
- AdaptadorWebRtcAudio: RTCPeerConnection, SDP offer/answer, ICE candidates
- Audio PCM16 remuestreado a 8kHz G.711 mu-law para transmision
- Eventos RespuestaSdpGenerada y CandidatoIceGenerado
- ClienteRelaySignalR: suscripcion a eventos WebRTC, envio senalizacion via SignalR
- 9 tests unitarios

### chore: merge feature/fase-1-rig-waterfall-ft8 a main
- Fast-forward merge de 23 commits (fases 8-18)

### chore: verificacion migracion claves_api
- Tabla claves_api ya incluida en migracion inicial 20260517112250_Inicial
- No se requiere migracion adicional

### Archivos modificados
- src/RadioAficionado.Servicio/Remoto/AdaptadorWebRtcAudio.cs (reescrito)
- src/RadioAficionado.Servicio/Remoto/ClienteRelaySignalR.cs (eventos WebRTC)
- src/RadioAficionado.Servicio/RadioAficionado.Servicio.csproj (SIPSorcery 6.2.4)

### Archivos creados
- tests/RadioAficionado.Servicio.Tests/Remoto/AdaptadorWebRtcAudioTests.cs

---

## [5.0.0] — 2026-05-26 — Modos digitales adicionales: PSK250, MFSK128, THOR, DominoEX, FSQ

### feat: 5 nuevos decodificadores de modos digitales
- DecodificadorPsk250: BPSK a 250 baudios con tabla Varicode
- DecodificadorMfsk128: MFSK de 128 tonos con deteccion Goertzel
- DecodificadorThor: IFK con FEC (THOR4/8/16), 18 tonos
- DecodificadorDominoEx: IFK sin FEC (DOMINOEX4/8/16), 18 tonos
- DecodificadorFsq: MFSK conversacional (FSQ2/3/4.5/6), 33 tonos

### feat: nuevos submodos y modo FSQ
- ModoOperacion: añadido FSQ
- SubModoOperacion: añadidos PSK250, MFSK128, THOR4/8/16, DOMINOEX4/8/16, FSQ2/3/4_5/6
- ObtenerModoPrincipal(): mappings para los 12 nuevos submodos

### feat: registro DI de decodificadores
- ConfiguracionServiciosModosDigitales: 5 nuevas configuraciones + 5 decodificadores registrados

### tests: 30 tests para decodificadores adicionales
- DecodificadoresAdicionalesTests: propiedades, ciclo de vida, procesamiento audio, dispose doble, submodos

### Archivos creados
- src/RadioAficionado.Nativo.ModosDigitales/Psk250/ConfiguracionPsk250.cs
- src/RadioAficionado.Nativo.ModosDigitales/Psk250/DecodificadorPsk250.cs
- src/RadioAficionado.Nativo.ModosDigitales/Mfsk128/ConfiguracionMfsk128.cs
- src/RadioAficionado.Nativo.ModosDigitales/Mfsk128/DecodificadorMfsk128.cs
- src/RadioAficionado.Nativo.ModosDigitales/Thor/ConfiguracionThor.cs
- src/RadioAficionado.Nativo.ModosDigitales/Thor/DecodificadorThor.cs
- src/RadioAficionado.Nativo.ModosDigitales/DominoEx/ConfiguracionDominoEx.cs
- src/RadioAficionado.Nativo.ModosDigitales/DominoEx/DecodificadorDominoEx.cs
- src/RadioAficionado.Nativo.ModosDigitales/Fsq/ConfiguracionFsq.cs
- src/RadioAficionado.Nativo.ModosDigitales/Fsq/DecodificadorFsq.cs
- tests/RadioAficionado.Infraestructura.Tests/ModosDigitales/DecodificadoresAdicionalesTests.cs

### Archivos modificados
- src/RadioAficionado.Dominio/ObjetosDeValor/ModoOperacion.cs
- src/RadioAficionado.Nativo.ModosDigitales/ConfiguracionServiciosModosDigitales.cs

---

## [4.0.0] — 2026-05-26 — Calidad de vida: formato fecha, notas estacion, backup, busqueda global

### feat: formato de fecha configurable
- ConfiguracionGeneral: propiedad FormatoFecha (dd/MM/yyyy, MM/dd/yyyy, yyyy-MM-dd)
- Modal de configuracion web: selector de formato de fecha
- Preferencias se guardan via API POST /api/configuracion/preferencias

### feat: notas de estacion
- ConfiguracionEstacion: propiedad NotasEstacion (texto libre)
- Editable desde el modal de configuracion

### feat: backup automatico de configuracion y BD
- IServicioBackup: interfaz de dominio (CrearBackupAsync, LimpiarBackupsAntiguos, ObtenerBackupsDisponibles)
- ServicioBackup: implementacion con copia de configuracion.json + archivos .db
- ConfiguracionGeneral: BackupAutomatico (bool) + MaxBackups (int)
- API POST /api/configuracion/backup para backup manual
- Boton "Crear backup ahora" en modal configuracion
- 9 tests unitarios

### feat: busqueda global de indicativos
- BusquedaGlobalApiController: API GET /api/busqueda?q= que busca en logbook + catalogo DXCC
- Campo de busqueda en sidebar (visible al expandir)
- Resultados dropdown: entidad DXCC + ultimos QSOs del logbook
- Estilos integrados en operacion.css

### Archivos creados
- src/RadioAficionado.Dominio/Interfaces/IServicioBackup.cs
- src/RadioAficionado.Infraestructura/Backup/ServicioBackup.cs
- src/RadioAficionado.Servicio/Controllers/ConfiguracionApiController.cs
- src/RadioAficionado.Servicio/Controllers/BusquedaGlobalApiController.cs
- tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs
- tests/RadioAficionado.Dominio.Tests/Configuracion/ConfiguracionGeneralTests.cs

### Archivos modificados
- src/RadioAficionado.Dominio/Configuracion/ConfiguracionGeneral.cs
- src/RadioAficionado.Dominio/Configuracion/ConfiguracionEstacion.cs
- src/RadioAficionado.Infraestructura/ConfiguracionServicios.cs
- src/RadioAficionado.Servicio/Views/Operacion/_Configuracion.cshtml
- src/RadioAficionado.Servicio/Views/Shared/_LayoutApp.cshtml
- src/RadioAficionado.Servicio/wwwroot/css/operacion.css
- src/RadioAficionado.Servicio/wwwroot/js/operacion.js

## [3.9.0] — 2026-05-26 — Control avanzado rig: medidores SWR/ALC en tiempo real

### feat: lectura SWR y ALC desde rigctld
- EstadoRig: nuevas propiedades Swr y Alc
- ClienteRigctld: comandos `l SWR` y `l ALC` (solo durante TX)
- EstadoRigDto y EstadoRigRemotoDto: incluyen Swr y Alc
- ConversorEstadoRemoto: mapea Swr/Alc al DTO compartido
- ServicioEstadoOperacion: polling de SWR/ALC durante transmision

### feat: medidores SWR/ALC en la barra del rig (web)
- _BarraRig.cshtml: barras visuales SWR y ALC (ocultas cuando no se transmite)
- operacion.js: renderizado dinamico con rangos SWR 1.0-3.0:1, ALC 0-100%
- operacion.css: estilos .medidor-contenedor con gradiente verde/amarillo/rojo

### Archivos modificados
- src/RadioAficionado.Dominio/Interfaces/IControlRig.cs
- src/RadioAficionado.Nativo.Rig/ClienteRigctld.cs
- src/RadioAficionado.Servicio/Dtos/EstadoRigDto.cs
- src/RadioAficionado.Servicio/Servicios/ServicioEstadoOperacion.cs
- src/RadioAficionado.Compartido/Contratos/EstadoRigRemotoDto.cs
- src/RadioAficionado.Servicio/Remoto/ConversorEstadoRemoto.cs
- src/RadioAficionado.Servicio/Views/Operacion/_BarraRig.cshtml
- src/RadioAficionado.Servicio/wwwroot/js/operacion.js
- src/RadioAficionado.Servicio/wwwroot/css/operacion.css
- tests/RadioAficionado.Dominio.Tests/Contratos/EstadoRigRemotoDtoTests.cs

## [3.8.0] — 2026-05-26 — Sistema de awards/diplomas (WAC, WAZ, WAS, VUCC)

### feat: motor de calculo de diplomas
- EstadisticasAwards: calculo WAC (6 continentes), WAZ (40 zonas CQ), WAS (50 estados USA), VUCC (grids VHF+)
- CatalogoEstadosUsa: 50 estados con abreviatura y nombre
- TipoDiploma enum y ResumenDiploma record
- 24 tests unitarios cubriendo todos los diplomas

### Archivos creados
- src/RadioAficionado.Dominio/Awards/TipoDiploma.cs
- src/RadioAficionado.Dominio/Awards/CatalogoEstadosUsa.cs
- src/RadioAficionado.Dominio/Awards/EstadisticasAwards.cs
- tests/RadioAficionado.Dominio.Tests/Awards/EstadisticasAwardsTests.cs

## [3.7.0] — 2026-05-26 — Filtros DX Cluster + sistema de alertas + alarma configurable

### feat: filtros unificados DX Cluster
- Escritorio: filtro por modo (ComboBox 13 modos) en PanelDxClusterViewModel
- Web: filtro por indicativo en _DxCluster.cshtml + dxcluster.js

### feat: sistema de alertas DX Cluster
- AlertaDxCluster: modelo de dominio (TipoAlerta, ReglaAlerta, ResultadoAlerta)
- IServicioAlertas: interfaz con EvaluarSpot, reglas CRUD, evento AlertaDisparada
- ServicioAlertas: implementacion thread-safe con evaluacion de 5 tipos de alerta
- Integracion SignalR: alertas enviadas a clientes web via RecibirAlerta
- Web: toasts de alerta con sonido (Web Audio API oscillator)
- 21 tests unitarios para ServicioAlertas

### feat: alarma configurable en panel activaciones
- MinutosAlarma configurable (0-60 min) en PanelActivacionesViewModel
- Evaluacion automatica cada tick del cronometro

### Archivos creados
- src/RadioAficionado.Dominio/Alertas/AlertaDxCluster.cs
- src/RadioAficionado.Dominio/Interfaces/IServicioAlertas.cs
- src/RadioAficionado.Infraestructura/Alertas/ServicioAlertas.cs
- tests/RadioAficionado.Infraestructura.Tests/Alertas/ServicioAlertasTests.cs

## [3.6.0] — 2026-05-17 — Despliegue produccion + utilidades publicas + descargas corregidas

### feat: despliegue en ham.felcos.es
- Publicacion en servidor Ubuntu ARM64 con PostgreSQL, Nginx, SSL (Let's Encrypt)
- Servicio systemd radioaficionado en puerto 5700
- Migracion Identity PostgreSQL + tablas dominio (Qsos, Activaciones)

### feat: utilidades publicas web (UtilidadesController)
- Herramientas: conversor potencia, distancia grid, Maidenhead, plan bandas, RST, NATO
- Espectro: tabla espectro radioelectrico (58+ entradas, filtros por categoria)
- Propagacion Solar: dashboard NOAA tiempo real con Chart.js
- Satelites: tabla 13 satelites amateur

### feat: paginas publicas sin autenticacion
- Estadisticas, Foro (lectura), Mapa ahora publicos
- Solo Control Remoto permanece con [Authorize]
- Layout: dropdown Utilidades en navbar

### fix: descargas app corregidas
- Cambiado de RadioAficionado.Escritorio (Avalonia) a RadioAficionado.Servicio (app web local)
- PublishSingleFile: un solo ejecutable por plataforma
- Eliminados artefactos de build (BuildHost, createdump, .pdb)

### feat: favicon SVG + .gitignore seguridad
- Icono antena con ondas (gradiente verde/azul sobre fondo oscuro)
- .gitignore: excluye DESPLIEGUE.md, conexion_vm.txt, *.key, *.tar.gz, publish-*, logs

## [3.5.0] — 2026-05-17 — Control remoto completo del rig (ADR-005 Fases 1-5)

### feat: tunelado remoto — API keys, hubs SignalR, cliente relay (Fase 1)
- DTOs compartidos en RadioAficionado.Compartido: ComandoRemotoRig, RespuestaRemotoRig, EstadoRigRemotoDto, TipoComandoRig, LineaEspectroRemotaDto, MensajeDecodificadoRemotoDto, SenalizacionWebRtc
- Entidad ClaveApi en Dominio con tabla "claves_api" (hash SHA-256 + salt, prefijo, expiracion)
- ServicioApiKeys: generar/validar/desactivar claves con FixedTimeEquals
- ApiKeyAuthenticationHandler: esquema "ApiKey" custom para header X-Api-Key
- RegistroServiciosConectados: singleton ConcurrentDictionary (userId -> connectionId)
- HubTunelServicio: hub para conexion del Servicio local (auth ApiKey), reportar estado/respuestas/waterfall/decodificaciones/senalizacion
- HubRelayRig: hub para el browser (auth cookie), enviar comandos y senalizacion WebRTC
- ClienteRelaySignalR: IHostedService con reconexion exponencial, ejecuta comandos, suscribe waterfall/decodificaciones
- ConversorEstadoRemoto: mapeo EstadoRig -> EstadoRigRemotoDto

### feat: vista web de control remoto + gestion API keys (Fase 2)
- ControlRemotoController: vista con display LCD de frecuencia, S-meter, PTT, controles
- ApiKeysController: CRUD de claves API con ValidateAntiForgeryToken
- Vista ControlRemoto/Index.cshtml: display tipo LCD, modos, bandas, boton PTT con countdown 180s
- Vista ApiKeys/Index.cshtml: tabla de claves, generacion, copia, desactivacion
- controlRemoto.js: IIFE con SignalR /hubs/relay-rig, handlers de estado/respuesta/conexion
- Nav links en _Layout.cshtml para Control Remoto y API Keys (usuarios autenticados)

### feat: relay waterfall y decodificaciones (Fase 3)
- IClienteHubRelay ampliada: RecibirLineaEspectro, RecibirMensajeDecodificado, RecibirSenalizacion
- IClienteHubTunel ampliada: RecibirSenalizacion para WebRTC
- HubTunelServicio: relay throttleado de waterfall a 10fps con Stopwatch + decodificaciones
- ClienteRelaySignalR: suscripcion a IServicioWaterfall (8fps throttle) + IRegistroDecodificadores

### feat: senalizacion WebRTC audio stub (Fase 4)
- AdaptadorWebRtcAudio: stub con logging para SDP offer/answer y candidatos ICE
- HubRelayRig.EnviarSenalizacion: relay de senalizacion browser -> servicio
- SenalizacionWebRtc DTO compartido con TipoSenalizacion enum

### feat: hardening — rate limiting, PTT timeout, metricas (Fase 5)
- RateLimitingMiddleware: 20 req/seg por usuario para rutas /hubs/, respuesta 429 con Retry-After
- ControladorTimeoutPtt: singleton con timer cada 5s, desactiva PTT tras 180s via EjecutarComandoRig
- MetricasConexion: contadores atomicos Interlocked (servicios, browsers, comandos, errores)
- Endpoint /api/metricas (solo desarrollo) para snapshot de metricas

## [3.3.0] — 2026-05-16 — Dashboard solar, Mapa QSOs, Espectro, Herramientas, 39 rigs

### feat: dashboard solar con datos NOAA + N0NBH en tiempo real
- Cliente `IClienteDatosSolares` con 6 endpoints NOAA JSON + XML N0NBH en paralelo
- Cache SemaphoreSlim con double-check (5 min actual, 30 min historico)
- Fusionado en pagina Propagacion: indices solares, viento solar, escalas NOAA, condiciones HF/VHF, alertas, grafico historico SFI/Kp
- JS: `solarDashboard.js` IIFE con Chart.js
- 18 tests unitarios para parsing y cache

### feat: mapa QSOs con great circle arcs
- Leaflet + Leaflet.Geodesic para lineas de great circle
- Conversor Maidenhead, calculo Haversine, filtro por banda, toggle grid overlay
- JS: `mapaQsos.js` IIFE

### feat: tabla espectro radioelectrico (0 Hz - 250 GHz)
- 58+ entradas cubriendo todo el espectro sin huecos
- 8 categorias coloreadas: HAM, Broadcasting, Aeronautico, Militar, Telecom, Cientifico, ISM, Pirata
- Filtros: solo HAM, por categoria, busqueda texto
- JS: `espectroRadio.js` IIFE

### feat: herramientas para radioaficionados
- Conversor potencia dBm/Watts/mW con tabla de ejemplos
- Calculadora distancia entre grids Maidenhead (km, millas, azimut)
- Conversor Maidenhead <-> coordenadas con geolocalizacion
- Plan de bandas HF IARU Region 1 (160m a 2m) coloreado por modo
- Tabla codigos RST (R, S, T)
- Alfabeto fonetico NATO completo (letras + numeros)
- JS: `herramientas.js` IIFE, todo client-side

### feat: 39 modelos de radio con control CAT directo
- Yaesu: 16 modelos (FT-991, FT-891, FT-710, FTDX-10, FTDX-101, etc.)
- Icom: 12 modelos con direcciones CI-V correctas (IC-7300, IC-705, IC-9700, etc.)
- Kenwood: 8 modelos (TS-890, TS-590, TS-990, TH-D74, TH-D75, etc.)
- Elecraft: 5 modelos (K3, KX3, K4, KX2, K2)
- FlexRadio: 3 modelos (Flex-6400, 6600, 6700) — stub para soporte futuro

### feat: sidebar ampliado
- Nuevos enlaces: Mapa QSOs, Espectro, Herramientas
- Total 12 secciones en sidebar de operacion

## [3.2.0] — 2026-05-16 — Graficos, ADIF drag-drop, Docker, CI/CD

### feat: mapa mundial DXCC con Leaflet
- Mapa Leaflet 1.9.4 (local) con tema oscuro (CARTO dark_all) debajo de la tabla DXCC
- Marcadores circulares: verde para confirmados, amarillo para trabajados
- Coordenadas deterministas por hash del numero de entidad dentro de limites continentales
- Popups con nombre, prefijo y estado; se actualiza con filtros
- Archivos: `Views/Paneles/_Dxcc.cshtml`, `wwwroot/js/dxcc.js`, `Views/Operacion/Dxcc.cshtml`

### feat: grafico de propagacion con Chart.js
- Chart.js 4.4.8 (local) grafico de barras con condiciones por banda
- Barras verdes (dia) y azules (noche) con mapeo Buena=3, Regular=2, Pobre=1, Cerrada=0
- Tooltips y eje Y con etiquetas legibles, tema oscuro
- Archivos: `Views/Paneles/_Propagacion.cshtml`, `wwwroot/js/propagacion.js`, `Views/Operacion/Propagacion.cshtml`

### feat: importar ADIF por drag-and-drop
- Zona de drop con overlay visual sobre el panel de logbook
- Detecta dragenter/dragleave/drop con contador para evitar parpadeo
- Filtra extensiones .adi/.adif antes de enviar al endpoint existente
- Archivos: `Views/Paneles/_Logbook.cshtml`, `wwwroot/js/logbook.js`, `wwwroot/css/paneles.css`

### feat: Docker compose (web + PostgreSQL)
- Dockerfile multi-stage: SDK para compilar, ASP.NET runtime para ejecutar
- docker-compose.yml con servicio web (puerto 5200) y PostgreSQL 17
- .dockerignore para excluir bin/obj/logs/tests
- Archivos: `Dockerfile`, `docker-compose.yml`, `.dockerignore`

### feat: CI/CD con GitHub Actions
- Workflow `ci.yml`: compilar, testear con PostgreSQL, publicar resultados TRX
- Job Docker: compilar imagen en push a main/develop con cache GHA
- Archivos: `.github/workflows/ci.yml`

### test: 17 tests nuevos para API controllers y DX Cluster parser
- 8 tests para ClienteDxClusterTelnet (parseo de spots Telnet)
- 4 tests para PropagacionApiController (indices reales y fallback)
- 5 tests para DxccApiController (entidades, filtros, QSOs reales)
- Archivos: `tests/RadioAficionado.Servicio.Tests/`

## [3.1.0] — 2026-05-15 — Paneles conectados, Log QSO, Tests integracion, Lanzador persistido

### fix: corregir clases CSS en DXCC JS
- dxcc.js usaba `dxcc-confirmado/trabajado/necesitado` pero el CSS define `dxcc-banda-confirmado/trabajado/necesitado`
- Archivos: `wwwroot/js/dxcc.js`

### feat: barra de progreso y filtro por continente en DXCC
- Barra de progreso actualizada dinamicamente (meta 340 entidades)
- Filtro por continente (AF, AS, EU, NA, OC, SA) con botones toggle
- Archivos: `wwwroot/js/dxcc.js`

### feat: colores semaforo en indices solares de propagacion
- SFI, SN, A-Index, K-Index ahora muestran colores verde/amarillo/rojo segun umbrales
- Nueva funcion `aplicarClaseIndice` con umbrales configurables
- Archivos: `wwwroot/js/propagacion.js`

### feat: endpoint POST /api/logbook/registrar para Log QSO
- Nuevo DTO `RegistroQsoDto` con campos: Indicativo, FrecuenciaHz, Modo, RstEnviado, RstRecibido, Grid, Nombre, Comentario
- Validacion de campos obligatorios, parseo de modo, deteccion de duplicados
- Archivos: `Controllers/LogbookApiController.cs`, `Dtos/RegistroQsoDto.cs`

### feat: boton Log QSO conectado en panel de operacion
- Variables `frecuenciaActualHz` y `modoActual` actualizadas desde SignalR
- Funcion `registrarQso()` con POST fetch y notificacion temporal
- Funcion `mostrarNotificacion()` para feedback visual
- Archivos: `wwwroot/js/operacion.js`

### feat: ContestApiController con datos reales del repositorio
- Inyeccion de IRepositorioQso, QSOs de ultimas 48h, agrupacion por banda
- Multiplicadores como entidades DXCC unicas, puntos por continente, rate por hora
- Fallback a datos ejemplo si no hay QSOs
- Archivos: `Controllers/ContestApiController.cs`

### feat: configuracion persistida del lanzador WebView2
- Nueva clase ConfiguracionLanzador con JSON persistence (posicion, tamano, maximizado, puerto, DevTools)
- VentanaPrincipal carga/guarda configuracion en OnFormClosing
- Program.cs usa puerto configurable
- Archivos: `ConfiguracionLanzador.cs`, `VentanaPrincipal.cs`, `Program.cs` (Lanzador)

### test: 22 tests nuevos (1309 total, 0 fallos)
- 10 tests unitarios para RegistrarQso (LogbookApiControllerTests)
- 13 tests unitarios para ContestApiController (ContestApiControllerTests)
- 22 tests de integracion con WebApplicationFactory + InMemory DB (vistas MVC + APIs REST + POST)
- Archivos: `Controllers/LogbookApiControllerTests.cs`, `Controllers/ContestApiControllerTests.cs`, `Integracion/OperacionIntegracionTests.cs`

## [3.0.0] — 2026-05-14 — Migración a UI Web tipo WSJT-X (Fases A-G)

### feat: RadioAficionado.Servicio — Host Kestrel + SignalR (Fase A)
- Nuevo proyecto web .NET 10 con DI idéntica al escritorio Avalonia
- 4 hubs SignalR: HubRig, HubWaterfall, HubDecodificaciones, HubEstado
- ServicioEstadoOperacion: singleton con lógica extraída de PanelRigViewModel
- Dtos: EstadoRigDto, ConfiguracionConexionDto, LineaEspectroDto, MensajeDecodificadoDto, SpotDxDto
- Health check en /health, Kestrel en localhost:5200

### feat: Panel de operación tipo WSJT-X con Canvas 2D (Fase B)
- Vista Razor completa: _BarraRig, _PanelDecodificaciones, _PanelTx, _PanelQso, _Configuracion
- waterfall.js: Canvas 2D con paleta 256 colores, click-to-tune, cursores TX/RX
- operacion.js: conexión a 4 hubs SignalR, bindings UI, atajos F1-F6/Esc
- operacion.css: CSS Grid oscuro, frecuencia LED, S-meter, tema radio

### feat: Auto-sequencing FT8 (Fase C)
- IServicioOperacionDigital: interfaz + FaseQsoFt8 enum (7 estados)
- ServicioOperacionDigital: máquina de estados CQ→respuesta→reporte→RRR→73
- GeneradorAudioFt8: 79 tonos FT8 a PCM 16-bit (6.25Hz spacing, 12.64s)
- ColoreadorIndicativos: colores por estado DXCC (rojo CQ, verde nuevo, etc.)

### feat: Protocolo UDP WSJT-X compatible (Fase D)
- EscritorMensajeWsjtx + LectorMensajeWsjtx: serialización binaria QDataStream big-endian
- ServidorUdpWsjtx: BackgroundService en puerto 2237 (heartbeat, status, decode)
- Compatible con JTAlert, GridTracker, N1MM+

### feat: Split VFO + PTT DTR/RTS (Fase E)
- IControlRig: +ActivarSplitAsync, +CambiarFrecuenciaVfoBAsync, +CambiarPttDtrAsync/RtsAsync
- EstadoRig: +SplitActivo, +FrecuenciaVfoB
- IProtocoloCat: +ComandoActivarSplit/LeerSplit/ParsearSplit/CambiarFrecuenciaVfoB
- Implementado en Yaesu (FT0/FT1/FB), Icom CI-V (0x0F), Kenwood (FT/FB)
- ClienteRigctld: split via comando S, VFO B vía cambio temporal
- ClienteCatSerial: PTT DTR/RTS por control directo de SerialPort

### feat: Lanzador WebView2 (Fase F)
- RadioAficionado.Lanzador: WinForms + Microsoft.Web.WebView2
- Lanza Servicio como proceso hijo, espera health check, abre WebView2
- F11 pantalla completa, sin barra de navegación

### feat: Paneles secundarios web (Fase G)
- 7 partial views: Logbook, DX Cluster, DXCC, Propagación, POTA/SOTA, Contest, Satélites
- LogbookApiController: API REST paginada con búsqueda por indicativo
- logbook.js + dxcluster.js: interactividad AJAX y SignalR

### test: 127+ tests (59 Servicio + 68 Infraestructura Rig)
- Tests: hubs, dtos, estado operación, auto-sequencing, protocolo UDP, split VFO
- Build limpio: 0 errores

## [2.4.0] — 2026-04-12 — Audio USB + Waterfall en vivo + Conexión CAT robusta

### feat: Integración audio del radio al ciclo de conexión (Escritorio)
- DispositivoAudioVm: ViewModel para selector de dispositivos de audio en UI
- PanelRigViewModel: ahora recibe IAudioPipeline + IServicioWaterfall por DI
- RefrescarDispositivosAudioAsync(): enumera dispositivos NAudio, restaura selección persistida
- IniciarCapturaAudioAsync(): inicia captura + arranca waterfall FFT 2048 automáticamente
- DetenerCapturaAudioAsync(): detiene waterfall + audio al desconectar
- GuardarConfiguracion(): ahora persiste DispositivoAudioEntrada y TasaDeMuestreoHz
- ConfiguracionConexionRig: campos DispositivoAudioEntrada y TasaDeMuestreoHz
- Archivos: ViewModels/DispositivoAudioVm.cs, ViewModels/PanelRigViewModel.cs, ConfiguracionConexionRig.cs

### feat: Waterfall conectado al flujo de audio real (Escritorio)
- VentanaPrincipal.axaml.cs: suscribe waterfall cabecera a LineaEspectroRecibida
- PanelWaterfall.axaml.cs: suscribe waterfall pestaña con DataContextChanged
- Conversión LineaEspectroEventArgs → LineaEspectro + Dispatcher.UIThread.Post
- Flujo: Radio USB → NAudio → ServicioWaterfall FFT → ControlWaterfall.AgregarLinea()
- Archivos: Vistas/VentanaPrincipal.axaml.cs, Vistas/PanelWaterfall.axaml.cs

### feat: Selector de audio en panel de configuración (Escritorio)
- Sección AUDIO: ComboBox dispositivos entrada, tasa muestreo (12k/24k/48k), botón refrescar
- Indicador LED verde/rojo con AUDIO ON/OFF
- DispositivoAudioEntradaVm para binding correcto en Avalonia ComboBox
- Archivos: Vistas/VentanaPrincipal.axaml

### test: 822 tests (658 Infraestructura + 67 Web + 85 IA + 12 Escritorio)
- 1 fallo preexistente (ML.NET flaky SfiAlto_BandaAlta_ProbabilidadAlta)
- Build limpio: 0 errores

## [2.3.0] — 2026-04-11 — WSPR/FT2/Q65 + SDR→Waterfall + Modelos ONNX + Auditoría completa

### feat: Decodificadores WSPR, FT2, Q65 (Nativo.ModosDigitales)
- DecodificadorWspr: 4-FSK ultra-lento (110.6s, 1.4648 Hz spacing), señales débiles
- DecodificadorFt2: 4-GFSK experimental (6s ventana, 6.25 Hz spacing)
- DecodificadorQ65: 65-FSK con submodos A/B/C/D/E (15s-300s), señales hasta -28 dB SNR
- SubModoQ65 enum con extensiones para duración de período
- ModoOperacion actualizado: FT2 añadido, submodos Q65A-E
- Total: 13 decodificadores digitales
- Tests: DecodificadorWsprTests (10), DecodificadorFt2Tests (10), DecodificadorQ65Tests (14+)

### feat: Integración SDR → Waterfall (Nativo.Sdr)
- IConvertidorIqAAudio: convierte muestras IQ a audio mono (magnitud + ganancia + normalización)
- IServicioWaterfallSdr: waterfall alimentado directamente desde SDR
- FuenteDeDatosWaterfall enum: Ninguna, Audio, Sdr
- ConvertidorIqAAudio: sqrt(I²+Q²), ganancia digital, normalización [-1,1]
- ServicioWaterfallSdr: suscripción a SDR, buffer 50% overlap, frecuencias centradas en Fc
- PanelSdrViewModel: inicia/detiene waterfall SDR, comando cambiar fuente Audio↔SDR
- App.axaml.cs: AgregarCapaDeSdr() + PanelSdrViewModel registrados
- Tests: ConvertidorIqAAudioTests (11), ServicioWaterfallSdrTests (10)

### feat: Entrenador de modelos ONNX (RadioAficionado.IA)
- IEntrenadorModelosIa: entrenar y exportar clasificador + analizador como ONNX
- EntrenadorModelosIa: entrenamiento real con 12000+ muestras (clasificador) y 3500+ (analizador)
- GeneradorDatosSinteticos: espectros realistas CW/SSB/FM/FT8/AM/Ruido con ruido gaussiano multi-SNR
- MetricasClasificacion, MetricasRegresion: records con accuracy, R², RMSE, etc.
- Tests: EntrenadorModelosIaTests (10), GeneradorDatosSinteticosTests (8)

### refactor: Auditoría completa de interfaces y DI
- 30 interfaces documentadas con XML completo (qué es, cómo se usa, implementaciones, registro DI, configuración, dependencias)
- 4 decodificadores corregidos en DI (CW, WSPR, FT2, Q65 no estaban registrados)
- IRepositorioActivaciones: añadido EliminarAsync faltante (CRUD completo)
- RepositorioActivaciones: implementado EliminarAsync

### fix: Auditoría — problemas críticos e importantes corregidos
- Error handler roto: acción Error() añadida a InicioController
- DI escritorio: AgregarModosDigitales() + AgregarCapaDeIa() en App.axaml.cs
- DI web: AgregarModosDigitales() + AgregarCapaDeIa() en Program.cs + referencias .csproj
- Connection string: fallback hardcodeado → throw InvalidOperationException
- EstadoSincronizacionViewModel: registrado en DI
- CORS: política PermitirEscritorio configurada para API
- appsettings.json: cadena de conexión añadida

### feat: Vistas de escritorio faltantes
- PanelSdr.axaml: panel SDR con controles de dispositivo, frecuencia, ganancia, fuente waterfall
- PanelWaterfall.axaml: panel con ControlWaterfall, botones iniciar/detener, selector FFT
- VentanaPrincipal.axaml: pestañas SDR y Waterfall añadidas
- VentanaPrincipalViewModel: PanelSdr + EstadoSincronizacion inyectados

### test: 1120 tests (308 Dominio + 618 Infraestructura + 67 Web + 29 Aplicacion + 12 Escritorio + 86 IA)
- +65 tests nuevos: Compartido (15), Audio (8), Rotador (13), Rig (8), Mobile (13), ForoController (8)
- 0 fallos, 0 omitidos

## [2.2.0] — 2026-04-11 — SDR + JT65/JT9/Olivia/SSTV + ONNX Runtime + Vistas web

### feat: SDR con SoapySDR (Nativo.Sdr — proyecto nuevo)
- IReceptorSdr: interfaz de dominio con eventos MuestrasRecibidas, control de frecuencia/ganancia/ancho de banda
- DispositivoSdr, ConfiguracionSdr: records de dominio en Dominio/Sdr
- SoapySdrNativo: P/Invoke completo a SoapySDR (enumerate, make, stream, read)
- ReceptorSoapySdr: implementacion con hilo dedicado de lectura IQ, thread-safe, IDisposable
- PanelSdrViewModel: ViewModel escritorio con Conectar/Desconectar/BuscarDispositivos
- ConfiguracionServiciosSdr: AgregarCapaDeSdr() extension DI
- Tests: ReceptorSoapySdrTests (10), ConfiguracionSdrTests (5), DispositivoSdrTests (5)

### feat: Modos digitales — JT65, JT9, Olivia, SSTV (Nativo.ModosDigitales)
- DecodificadorJt65: 65-FSK, simbolos de 0.372s, analisis Goertzel multi-tono (65 frecuencias)
- DecodificadorJt9: 9-FSK, simbolos de 0.576s, tonos espaciados 1.7361 Hz
- DecodificadorOlivia: MFSK con Walsh-Hadamard, modos 4/8/16/32/64/128/256 tonos × 125-2000 Hz BW
- DecodificadorSstv: Scottie1/2, Martin1/2, Robot36, deteccion VIS, mapeo frecuencia→luminancia
- RegistroDecodificadores actualizado: 10 decodificadores totales
- ConfiguracionServiciosModosDigitales actualizado con DI
- Tests: DecodificadorJt65Tests (10), DecodificadorJt9Tests (10), DecodificadorOliviaTests (10), DecodificadorSstvTests (10)

### feat: ONNX Runtime (RadioAficionado.IA)
- IMotorInferenciaOnnx: interfaz de dominio para inferencia con modelos ONNX
- ResultadoInferencia, ConfiguracionOnnx: records de dominio
- MotorInferenciaOnnx: cache de InferenceSession, thread-safe con SemaphoreSlim por modelo
- ClasificadorSenalesOnnx: clasificador con fallback a ML.NET si no hay modelo ONNX
- ExportadorModeloOnnx: exportacion de modelos ML.NET a formato ONNX
- Paquetes: ML.NET 5.0.0, OnnxConverter 0.23.0, OnnxTransformer 5.0.0
- Tests: MotorInferenciaOnnxTests (12), ClasificadorSenalesOnnxTests (8), ExportadorModeloOnnxTests (5)

### feat: Vistas web completadas
- Views/Operadores/Perfil.cshtml: breadcrumb, tarjetas estadisticas, mapa Leaflet
- Views/Operadores/_OperadorCard.cshtml: partial view para directorio
- wwwroot/js/mapa-operador.js: carga datos via fetch, marcadores Leaflet con popups
- Tests: OperadoresControllerIndexTests (5)

### fix: Mobile Android/iOS
- MainActivity.cs: corregido AvaloniaMainActivity (no genérica en Avalonia 12.x)
- AppDelegate.cs: removido WithInterFont() inexistente

### test: 978 tests (308 Dominio + 502 Infraestructura + 59 Web + 29 Aplicacion + 12 Escritorio + 68 IA)
- +95 tests nuevos respecto a v2.1.0
- 0 fallos, 0 omitidos
- Build limpio: 0 errores

## [2.1.0] — 2026-04-11 — Proyecto Mobile (Android + iOS) con Avalonia

### feat: Proyecto mobile compartido (RadioAficionado.Mobile)
- App.axaml.cs: Application Avalonia con DI (sin servicios de hardware: rig, audio, rotador)
- VentanaPrincipalMobileViewModel: navegacion por pestanas (Logbook, Mapa, Propagacion, Config)
- PanelLogbookMobileViewModel: lista de QSOs con busqueda, filtros, paginacion, creacion manual de QSO
- PanelMapaMobileViewModel: estadisticas de contactos por continente (QSOs, DXCC, bandas, modos)
- PanelPropagacionMobileViewModel: indices solares (SFI, Kp, Ap, SSN) y predicciones por banda
- 4 vistas AXAML: VentanaPrincipalMobile (TabControl inferior), PanelLogbookMobile (FAB para nuevo QSO), PanelMapaMobile, PanelPropagacionMobile
- Tema oscuro consistente con escritorio (#1a1a2e, #16213e, #e94560)

### feat: Proyecto Android (RadioAficionado.Mobile.Android)
- MainActivity: AvaloniaMainActivity<App> con soporte de orientacion y UI mode
- SplashActivity: splash screen simple con redireccion automatica
- TargetFramework: net10.0-android, ApplicationId: com.radioaficionado.app

### feat: Proyecto iOS (RadioAficionado.Mobile.iOS)
- AppDelegate: AvaloniaAppDelegate<App>
- Main.cs: punto de entrada iOS
- TargetFramework: net10.0-ios

### infra: Solucion actualizada
- RadioAficionado.slnx: 3 proyectos mobile añadidos en carpeta /mobile/

## [2.0.0] — 2026-04-11 — Fase 5: Waterfall + FFTW3 + FT8 + Modos digitales + IA + Logbook privado + Perfiles publicos

### feat: Waterfall en vivo (Nativo.Dsp + Escritorio)
- IServicioWaterfall: interfaz con eventos LineaEspectroGenerada, IniciarAsync/DetenerAsync
- ServicioWaterfall: suscripcion a IAudioPipeline, buffer con solapamiento 50%, ProcesadorEspectro
- PanelWaterfallViewModel: comandos IniciarWaterfall/DetenerWaterfall, binding a UI
- Registrado en DI (App.axaml.cs): IServicioWaterfall → ServicioWaterfall
- Tests: ServicioWaterfallTests (10 tests)
- Archivos: Dominio/Interfaces/IServicioWaterfall.cs, Nativo.Dsp/ServicioWaterfall.cs, Escritorio/ViewModels/PanelWaterfallViewModel.cs

### feat: FFTW3 nativa con fallback (Nativo.Dsp)
- Fftw3Nativo: P/Invoke a libfftw3-3 (PlanearRealAComplejo, Ejecutar, DestruirPlan, AsignarMemoria, LiberarMemoria)
- TransformadaFftw3: implementacion ITransformadaFourier con buffers SIMD-aligned, plan R2C FFTW_ESTIMATE, thread-safe
- FabricaTransformadaFourier: factory estatica FFTW3 → fallback Cooley-Tukey, cache de disponibilidad
- ProcesadorEspectro actualizado para usar FabricaTransformadaFourier en vez de Cooley-Tukey directo
- Tests: FabricaTransformadaFourierTests (10 tests)
- Archivos: Nativo.Dsp/Fftw3Nativo.cs, TransformadaFftw3.cs, FabricaTransformadaFourier.cs

### feat: Migracion PostgreSQL Identity (Web + Infraestructura.Postgres)
- FabricaContextoIdentidadEnDiseño: IDesignTimeDbContextFactory en Web/Data para EF Core CLI
- Program.cs: UseNpgsql con MigrationsAssembly("RadioAficionado.Infraestructura.Postgres")
- Infraestructura.Postgres.csproj: paquetes Identity.EntityFrameworkCore y EF Design añadidos
- Archivos: Web/Data/FabricaContextoIdentidadEnDiseño.cs

### feat: Logbook privado (Web)
- LogbookPrivadoController: [Authorize], CRUD completo, filtros por IndicativoPropio del usuario autenticado
- ViewModels: CrearQsoViewModel, EditarQsoViewModel, LogbookPrivadoIndexViewModel
- Vistas Razor: Index (tabla paginada con filtros), Crear, Editar, Detalle
- Link "Mi Logbook" en _Layout.cshtml para usuarios autenticados
- Tests: LogbookPrivadoControllerTests (15 tests)
- Archivos: Controllers/LogbookPrivadoController.cs, ViewModels/Crear+Editar+LogbookPrivadoIndexViewModel.cs, Views/LogbookPrivado/*.cshtml

### feat: Modos digitales — FT4, RTTY, PSK31, JS8 (Nativo.ModosDigitales)
- DecodificadorFt4: reutiliza Ft8Nativo con ventana de 7.5s
- DecodificadorRtty: filtro Goertzel dual mark/space, tabla Baudot ITA2
- DecodificadorPsk31: deteccion de fase BPSK, tabla Varicode
- DecodificadorJs8: reutiliza Ft8Nativo con multiples velocidades (Normal/Turbo/Lento/Ultra)
- RegistroDecodificadores: IRegistroDecodificadores con 5 decodificadores registrados (CW, FT8, FT4, RTTY, PSK31, JS8)
- ConfiguracionServiciosModosDigitales actualizado con DI de todos los decodificadores
- Tests: DecodificadorRttyTests (14), DecodificadorPsk31Tests (17), RegistroDecodificadoresTests (10)
- Archivos: Nativo.ModosDigitales/Ft4/*.cs, Rtty/*.cs, Psk31/*.cs, Js8/*.cs, RegistroDecodificadores.cs

### feat: IA con ML.NET (RadioAficionado.IA — proyecto nuevo)
- IAnalizadorPropagacion: interfaz para prediccion de propagacion por banda HF
- IClasificadorSenales: interfaz para clasificacion de tipo de senal (CW, SSB, FM, FT8, ruido)
- AnalizadorPropagacionMlNet: regresion FastTree con ~880 datos sinteticos, prediccion por banda, MUF estimado, hora optima
- ClasificadorSenalesMlNet: clasificacion SdcaMaximumEntropy con 800 datos sinteticos, binning de espectro, modos alternativos
- PrediccionPropagacionIa, ResultadoClasificacion: records en Dominio/IA
- ConfiguracionServiciosIa: AgregarCapaDeIa() extension para DI
- Tests: AnalizadorPropagacionMlNetTests (15), ClasificadorSenalesMlNetTests (14) — nuevo proyecto RadioAficionado.IA.Tests
- Archivos: IA/*.cs, Dominio/IA/*.cs, Dominio/Interfaces/IAnalizadorPropagacion.cs, IClasificadorSenales.cs

### feat: Perfiles publicos de operadores (Web)
- OperadoresController: Index (directorio paginado con busqueda), Perfil (detalle con estadisticas, bandas favoritas, ultimos QSOs), MapaDatosOperador (JSON para mapa)
- ViewModels: OperadoresIndexViewModel, OperadorResumenViewModel, PerfilPublicoViewModel, BandaFavoritaViewModel
- Tests: OperadoresControllerTests (5 tests)
- Archivos: Controllers/OperadoresController.cs, ViewModels/Operadores*.cs

### test: 883 tests (308 Dominio + 437 Infraestructura + 54 Web + 29 Aplicacion + 12 Escritorio + 43 IA)
- +159 tests nuevos respecto a v1.3.0
- 0 fallos, 0 omitidos
- Build limpio: 0 errores

## [1.3.0] — 2026-03-23 — CW Decoder + APRS + Satelites + QSL Generator

### feat: Decodificador CW (Nativo.ModosDigitales/Cw)
- DecodificadorCw: decodificacion de Morse a texto usando filtro Goertzel
- FiltroGoertzel: deteccion de tono a frecuencia especifica (alternativa liviana a FFT)
- TablaMorse: tabla completa de simbolos Morse internacionales
- ConfiguracionCw: velocidad WPM, frecuencia de tono, umbral de deteccion
- Archivos: Nativo.ModosDigitales/Cw/DecodificadorCw.cs, FiltroGoertzel.cs, TablaMorse.cs, ConfiguracionCw.cs

### feat: APRS — Automatic Packet Reporting System (Dominio + Infraestructura)
- Dominio/Aprs: PaqueteAprs, PosicionAprs, MensajeAprs, ObjetoAprs, TipoPaqueteAprs (enum), ConfiguracionAprs
- IServicioAprs: interfaz en Dominio/Interfaces
- ClienteAprsIs: cliente TCP al servidor APRS-IS (Infraestructura/Aprs)
- ParserAprs: parser de paquetes APRS en formato AX.25/TCP
- Archivos: Dominio/Aprs/*.cs, Dominio/Interfaces/IServicioAprs.cs, Infraestructura/Aprs/ClienteAprsIs.cs, Infraestructura/Aprs/ParserAprs.cs

### feat: Satelites amateur (Dominio + Infraestructura + Escritorio)
- Dominio/Satelites: SateliteAmateur, TransponderSatelite, PasoSatelite, PosicionSatelite
- IServicioSatelites: interfaz en Dominio/Interfaces
- Infraestructura/Satelites: CatalogoSatelites (~30 satelites amateur), CalculadorOrbital (prediccion de pasos), Tle (parser Two-Line Elements), ServicioSatelites
- PanelSatelitesViewModel: prediccion de pasos, tracking en tiempo real
- Archivos: Dominio/Satelites/*.cs, Infraestructura/Satelites/*.cs, Escritorio/ViewModels/PanelSatelitesViewModel.cs

### feat: Generador de tarjetas QSL (Dominio + Infraestructura)
- Dominio/Qsl: PlantillaQsl, DatosQsl, FormatoExportacion (enum: PNG, PDF, SVG)
- IGeneradorQsl: interfaz en Dominio/Interfaces
- GeneradorQslSkia: generador de tarjetas QSL con SkiaSharp (Infraestructura/Qsl)
- Archivos: Dominio/Qsl/*.cs, Dominio/Interfaces/IGeneradorQsl.cs, Infraestructura/Qsl/GeneradorQslSkia.cs

### test: 724 tests (308 Dominio + 344 Infraestructura + 31 Web + 29 Aplicacion + 12 Escritorio)
- Nuevos: FiltroGoertzelTests, DecodificadorCwTests, ParserAprsTests, CatalogoSatelitesTests, CalculadorOrbitalTests, GeneradorQslSkiaTests
- 0 fallos, 0 omitidos

## [1.2.0] — 2026-03-23 — Identity + API REST + Sincronizacion + Mapa + Foro + Estadisticas + Tests completos

### feat: API REST para sincronizacion escritorio-web (Web/Api)
- QsoApiController: CRUD completo de QSOs via REST, [Authorize], paginacion, filtros
- AdifApiController: importacion/exportacion de archivos ADIF via API, limite 5 MB
- DTOs: QsoDto, FiltroQsoDto, ResultadoSincronizacionDto
- MapeadorQsoDto: conversion bidireccional entre Qso y QsoDto
- Archivos: Api/QsoApiController.cs, Api/AdifApiController.cs, Api/Dtos/*.cs, Api/Mapeadores/MapeadorQsoDto.cs

### feat: Servicio de sincronizacion bidireccional (Dominio + Infraestructura + Escritorio)
- IServicioSincronizacion: interfaz con SincronizarAsync, ObtenerEstadoAsync, ConfigurarAsync
- ConfiguracionSincronizacion, ResultadoSincronizacion, EstadoSincronizacion (records en Dominio)
- ServicioSincronizacion: cliente HTTP que sincroniza QSOs locales con la API web
- EstadoSincronizacionViewModel: indicador de estado en escritorio, sincronizacion manual
- Archivos: Dominio/Interfaces/IServicioSincronizacion.cs, Infraestructura/Sincronizacion/ServicioSincronizacion.cs, Escritorio/ViewModels/EstadoSincronizacionViewModel.cs

### feat: Mapa de contactos con Leaflet (Web)
- Logbook/Mapa.cshtml: mapa interactivo con marcadores de contactos
- MapaContactoViewModel: datos de QSOs con coordenadas para el mapa
- mapa-contactos.js: logica Leaflet con marcadores, popups, clustering
- Leaflet local en wwwroot/lib/leaflet (sin CDN)
- Archivos: Views/Logbook/Mapa.cshtml, ViewModels/MapaContactoViewModel.cs, wwwroot/js/mapa-contactos.js

### feat: Dashboard de estadisticas con Chart.js (Web)
- EstadisticasController: datos agregados + endpoints JSON para graficos
- EstadisticasViewModel: estadisticas por banda, modo, continente, hora, mes
- estadisticas.js: graficos Chart.js (barras, donut, lineas)
- Chart.js local en wwwroot/lib/chartjs (sin CDN)
- Archivos: Controllers/EstadisticasController.cs, ViewModels/EstadisticasViewModel.cs, wwwroot/js/estadisticas.js

### feat: Foro de la comunidad (Web + Dominio)
- Entidades de dominio: CategoriaForo (enum), HiloForo, RespuestaForo
- ForoController: listado paginado, detalle, crear hilo, responder (con [Authorize])
- ViewModels: ForoIndexViewModel, HiloDetalleViewModel, HiloResumenViewModel, CrearHiloViewModel, ResponderHiloViewModel, RespuestaViewModel
- Vistas: Foro/Index, Foro/Detalle, Foro/CrearHilo
- Archivos: Dominio/Entidades/CategoriaForo.cs+HiloForo.cs+RespuestaForo.cs, Controllers/ForoController.cs, ViewModels/Foro*.cs, Views/Foro/*.cshtml

### test: 608 tests (308 Dominio + 228 Infraestructura + 31 Web + 29 Aplicacion + 12 Escritorio)
- Nuevos: ServicioSincronizacionTests, QsoApiControllerTests, InicioControllerTests, LogbookControllerTests, PanelLogbookViewModelTests
- 0 fallos, 0 omitidos

## [1.1.0] — 2026-03-23 — ASP.NET Identity: Registro, Login, Perfil de usuario

### feat: ASP.NET Identity con UsuarioRadio (Web + Dominio)
- UsuarioRadio (hereda IdentityUser): Indicativo, Localizador, Nombre, FechaRegistro, Biografia, RegionItu
- ContextoIdentidadRadioAficionado: DbContext separado para Identity (no modifica el compartido con escritorio)
- CuentaController: Registrar, IniciarSesion, CerrarSesion, Perfil, EditarPerfil
- ViewModels: RegistrarViewModel, IniciarSesionViewModel, PerfilViewModel, EditarPerfilViewModel
- Vistas Razor: Registrar, IniciarSesion, Perfil, EditarPerfil (tema oscuro consistente)
- _Layout.cshtml: navbar con Login/Register o indicativo del usuario logueado
- Program.cs: Identity configurado con password policy, lockout, cookie auth
- Paquetes: Microsoft.Extensions.Identity.Stores (Dominio), Microsoft.AspNetCore.Identity.EntityFrameworkCore (Web)
- Tabla "usuarios" con indicativo unico, CHECK constraint para RegionItu (1-3)
- Traduccion de errores de Identity al espanol
- Archivos: Dominio/Entidades/UsuarioRadio.cs, Web/Data/ContextoIdentidadRadioAficionado.cs, Web/Controllers/CuentaController.cs, Web/ViewModels/Registrar+IniciarSesion+Perfil+EditarPerfilViewModel.cs, Web/Views/Cuenta/*.cshtml

## [1.0.0] — 2026-03-23 — Confirmaciones externas + Propagacion + Contest UI + Propagacion UI + Configuracion UI

### feat: Clientes LoTW/eQSL/ClubLog + ServicioConfirmaciones (Dominio + Infraestructura)
- IClienteLoTW, IClienteEQsl, IClienteClubLog: interfaces en Dominio/Interfaces
- IServicioConfirmaciones: orquestador de confirmaciones multifuente
- ClienteLoTW: cliente HTTP para subir/descargar QSOs de Logbook of The World
- ClienteEQsl: cliente HTTP para subir/descargar QSOs de eQSL.cc
- ClienteClubLog: cliente HTTP para subir QSOs a Club Log
- ServicioConfirmaciones: coordina las 3 fuentes de confirmacion
- Archivos: Dominio/Interfaces/ICliente*.cs, IServicioConfirmaciones.cs, Infraestructura/Confirmaciones/*.cs

### feat: ServicioPropagacion (Dominio + Infraestructura)
- IndicesSolares (record): SFI, indices K/A, manchas solares
- PrediccionBanda: prediccion de apertura por banda HF
- NivelPropagacion: enum con niveles de propagacion
- IServicioPropagacion en Dominio/Interfaces
- ServicioPropagacion en Infraestructura/Propagacion (modelo basado en SFI)
- Archivos: Dominio/Propagacion/*.cs, Infraestructura/Propagacion/ServicioPropagacion.cs

### feat: Panel de Contest UI (Escritorio)
- PanelContestViewModel: gestion de contests activos, QSOs en contexto, puntaje en tiempo real
- PanelContest.axaml: vista con tema oscuro, configuracion de contest, log de QSOs, marcador
- Archivos: Escritorio/ViewModels/PanelContestViewModel.cs, Escritorio/Vistas/PanelContest.axaml(.cs)

### feat: Panel de Propagacion UI (Escritorio)
- PanelPropagacionViewModel: indices solares, predicciones por banda, actualizacion periodica
- PanelPropagacion.axaml: vista con indicadores SFI/K/A, tabla de bandas HF
- Archivos: Escritorio/ViewModels/PanelPropagacionViewModel.cs, Escritorio/Vistas/PanelPropagacion.axaml(.cs)

### feat: Ventana de Configuracion (Escritorio)
- ConfiguracionViewModel: gestion de preferencias de estacion, audio y generales
- VentanaConfiguracion.axaml: ventana con pestanas para cada seccion de configuracion
- Archivos: Escritorio/ViewModels/ConfiguracionViewModel.cs, Escritorio/Vistas/VentanaConfiguracion.axaml(.cs)

## [0.9.1] — 2026-03-23 — Migracion inicial EF Core SQLite

### feat: Migracion inicial de base de datos (Infraestructura.Sqlite)
- Migracion "Inicial" con tablas Activaciones y Qsos, FK, indices
- FabricaContextoEnDiseño (IDesignTimeDbContextFactory) para EF Core CLI
- MigrationsAssembly configurado en ConfiguracionSqlite y FabricaContextoEnDiseño
- Paquete Microsoft.EntityFrameworkCore.Design añadido al proyecto Sqlite
- Archivos: FabricaContextoEnDiseño.cs, Migraciones/20260323100132_Inicial.cs (+Designer +Snapshot)

## [0.9.0] — 2026-03-23 — Web MVP: Homepage + Logbook Publico

### feat: Controladores MVC (Web/Controllers)
- InicioController: pagina de inicio con estadisticas generales (total QSOs, indicativos unicos, bandas, modos, ultimos 5 contactos)
- LogbookController: logbook publico con paginacion (25/pagina) y filtros (indicativo, modo, banda, rango de fechas) + vista de detalle de QSO
- Archivos: Controllers/InicioController.cs, Controllers/LogbookController.cs

### feat: ViewModels (Web/ViewModels)
- InicioViewModel, QsoResumenViewModel: estadisticas y listado resumido
- LogbookIndexViewModel: paginacion, filtros, listas de modos/bandas disponibles
- QsoDetalleViewModel: detalle completo con duracion calculada
- Archivos: ViewModels/InicioViewModel.cs, LogbookIndexViewModel.cs, QsoDetalleViewModel.cs

### feat: Vistas Razor con tema oscuro (Web/Views)
- _Layout.cshtml: layout responsive con navbar, footer, Bootstrap 5 local, tema oscuro
- Inicio/Index.cshtml: hero section, 4 tarjetas de estadisticas, tabla de ultimos QSOs, seccion de features
- Logbook/Index.cshtml: tabla paginada con filtros, paginacion completa con ellipsis
- Logbook/Detalle.cshtml: detalle de QSO con breadcrumb, datos del contacto, senales, potencia, notas, metadatos
- Archivos: Views/Shared/_Layout.cshtml, Views/Inicio/Index.cshtml, Views/Logbook/Index.cshtml, Views/Logbook/Detalle.cshtml

### feat: CSS tema oscuro (Web/wwwroot/css)
- sitio.css: variables CSS personalizadas (--ra-*), tema oscuro consistente con colores azul/gris
- Archivo: wwwroot/css/sitio.css

## [0.8.1] — 2026-03-23 — Panel DXCC UI

### feat: Panel de tracking DXCC (Escritorio)
- PanelDxccViewModel: carga datos desde IRepositorioQso, calcula estadisticas con EstadisticasDxcc
- EntidadDxccVm con indicadores visuales: verde=confirmada, amarillo=trabajada, gris=no trabajada
- Filtros reactivos: continente (Todos/AF/AS/EU/NA/OC/SA), estado (Todas/Trabajadas/NoTrabajadas/Confirmadas)
- ResumenContinenteVm y ResumenBandaVm con barras de progreso
- PanelDxcc.axaml: barra de estadisticas, filtros, DataGrid de entidades, panel lateral con resumenes
- Tema oscuro consistente, compiled bindings, integrado como pestana "DXCC" en VentanaPrincipal
- Archivos: Escritorio/ViewModels/PanelDxccViewModel.cs, Escritorio/Vistas/PanelDxcc.axaml(.cs)

## [0.8.0] — 2026-03-23 — Tracking DXCC y Premios

### feat: Catalogo DXCC (Dominio/Dxcc)
- EntidadDxcc (record): Numero, Nombre, Prefijo, Continente, ZonaCq, ZonaItu, Latitud, Longitud, Eliminada
- CatalogoDxcc: catalogo estatico con ~170 entidades DXCC (todas las mas activas + eliminadas historicas)
- Busqueda por prefijo (exacta + progresiva), por indicativo, listado completo, solo activas
- Prefijos alternativos registrados para USA, Rusia, Japon, Alemania, China, Canada, Brasil, Argentina, Espana, Francia, Italia, Inglaterra, Australia, Mexico, India, Corea
- ConfirmacionQso + TipoConfirmacion (LoTW, QSL fisica, eQSL, directa, bureau)
- Archivos: Dominio/Dxcc/EntidadDxcc.cs, CatalogoDxcc.cs, ConfirmacionQso.cs

### feat: Estadisticas DXCC (Dominio/Dxcc)
- EstadisticasDxcc: calculo de entidades trabajadas, confirmadas, por banda, por modo, faltantes
- ResumenDxcc (record): TotalTrabajadas, TotalConfirmadas, PorBanda, PorModo, PorContinente
- Archivo: Dominio/Dxcc/EstadisticasDxcc.cs

### test: Tests DXCC (27 tests)
- CatalogoDxccTests: 15 tests (busqueda por prefijo principal/alternativo, por indicativo, case-insensitive, eliminadas)
- EstadisticasDxccTests: 12 tests (trabajadas, confirmadas, por banda, por modo, faltantes, resumen)
- Archivos: Dominio.Tests/Dxcc/CatalogoDxccTests.cs, EstadisticasDxccTests.cs

## [0.7.1] — 2026-03-23 — Panel de Activaciones POTA/SOTA UI

### feat: Panel de Activaciones (Escritorio)
- PanelActivacionesViewModel con comandos Crear/Iniciar/Completar/Cancelar
- ActivacionVm para representacion visual del historial
- Cronometro en tiempo real para activacion en curso
- PanelActivaciones.axaml con tema oscuro, 3 secciones: nueva, en curso, historial
- Archivos: Escritorio/ViewModels/PanelActivacionesViewModel.cs, Escritorio/Vistas/PanelActivaciones.axaml(.cs)

### feat: RepositorioActivaciones (Infraestructura)
- Implementacion EF Core de IRepositorioActivaciones con Include de QSOs
- ObtenerTodasAsync, ObtenerActivaAsync, ObtenerPorTipoAsync, ObtenerPorIdAsync
- Archivo: Infraestructura/Persistencia/RepositorioActivaciones.cs

## [0.7.0] — 2026-03-23 — Motor de Contests + POTA/SOTA + PSK Reporter + Configuracion

### feat: Motor de Contests (Dominio/Contests)
- MotorContest: evaluacion completa de QSOs en contexto de contest
- ReglaContest, ConfiguracionContest, ResultadoContest
- TipoContest, TipoIntercambio, MetodoMultiplicador, Intercambio
- Archivos: Dominio/Contests/*.cs

### feat: GeneradorCabrillo (Infraestructura/Contests)
- Generador de logs en formato Cabrillo para envio a contests
- Archivos: Infraestructura/Contests/GeneradorCabrillo.cs

### feat: Activaciones POTA/SOTA (Dominio + Infraestructura)
- Entidad Activacion (Dominio/Activaciones/Activacion.cs)
- Objetos de valor: ReferenciaPota, ReferenciaSota, EstadoActivacion, TipoActivacion
- Interfaces: IRepositorioActivaciones, IServicioActivaciones
- Implementacion: ServicioActivaciones (Infraestructura/Activaciones/)
- Archivos: Dominio/Activaciones/*, ObjetosDeValor/ReferenciaPota.cs, ReferenciaSota.cs, EstadoActivacion.cs, TipoActivacion.cs

### feat: PSK Reporter (Dominio + Infraestructura)
- Interfaz IPskReporter en Dominio/Interfaces
- ClientePskReporter en Infraestructura/PskReporter/
- Archivos: Dominio/Interfaces/IPskReporter.cs, Infraestructura/PskReporter/ClientePskReporter.cs

### feat: Configuracion persistente (Dominio + Infraestructura)
- Modelos: ConfiguracionCompleta, ConfiguracionEstacion, ConfiguracionAudio, ConfiguracionGeneral
- IServicioConfiguracion en Dominio/Interfaces
- ServicioConfiguracionJson en Infraestructura/Configuracion/
- Archivos: Dominio/Configuracion/*.cs, Infraestructura/Configuracion/ServicioConfiguracionJson.cs

## [0.6.0] — 2026-03-23 — Logbook + DX Cluster + Compliance + ADIF

### feat: ADIF parser/generador (Infraestructura/Adif)
- RegistroAdif: modelo de registro ADIF con campos tipados
- ParserAdif: parser completo de archivos ADIF (.adi)
- GeneradorAdif: generador de archivos ADIF con header
- ConvertidorAdifQso: conversion bidireccional entre RegistroAdif y Qso
- Archivos: Infraestructura/Adif/*.cs

### feat: Logbook UI (Escritorio)
- PanelLogbookViewModel: DataGrid paginado, filtros, import/export ADIF
- PanelLogbook.axaml: vista con DataGrid, controles de paginacion y filtros
- FiltroQso: objeto de valor para filtrado de QSOs
- IRepositorioQso ampliado con paginacion (ContarAsync, ObtenerPaginadoAsync)
- Archivos: Escritorio/ViewModels/PanelLogbookViewModel.cs, Escritorio/Vistas/PanelLogbook.axaml*

### feat: DX Cluster (Dominio + Infraestructura + Escritorio)
- IDxCluster: interfaz en Dominio/Interfaces
- ClienteDxCluster: cliente TCP/Telnet en Infraestructura/DxCluster
- PanelDxClusterViewModel: ViewModel con filtros, spots en tiempo real
- PanelDxCluster.axaml: vista con DataGrid de spots
- Archivos: Dominio/Interfaces/IDxCluster.cs, Infraestructura/DxCluster/ClienteDxCluster.cs, Escritorio/ViewModels+Vistas

### feat: ServicioCompliance regulatorio (Infraestructura/Compliance)
- PlanDeBandaItu: planes de banda IARU para 3 regiones
- ServicioCompliance: verificacion de frecuencia/modo contra plan de banda
- Archivos: Dominio/Compliance/PlanDeBandaItu.cs, Infraestructura/Compliance/ServicioCompliance.cs

### feat: ViewModels conectados a DI real (Escritorio)
- PanelRigViewModel: polling real al rig con timer
- PanelRegistroQsoViewModel: registro de QSOs via MediatR
- VentanaPrincipalViewModel: navegacion entre paneles
- Archivos: Escritorio/ViewModels/*.cs

## [0.5.0] — 2026-03-23 — ControlWaterfall con SkiaSharp

### feat: ControlWaterfall (Escritorio/Controles)
- Control Avalonia custom con renderizado SkiaSharp via ICustomDrawOperation
- SKBitmap interno con scroll vertical (unsafe Buffer.MemoryCopy)
- Paleta de 256 colores precalculada: negro → azul → verde → amarillo → rojo
- Metodo AgregarLinea(LineaEspectro) thread-safe (~25 FPS)
- Propiedades: AnchoFft, DbMinimo, DbMaximo
- Archivos: Controles/ControlWaterfall.cs, Vistas/VentanaPrincipal.axaml

## [0.4.0] — 2026-03-22 — Tests capa nativa + UI escritorio

### test: 201 tests (161 Dominio + 40 Infraestructura)
- TransformadaCooleyTukeyTests: 10 tests (seno puro, silencio, tamanos, dispose)
- ProcesadorEspectroTests: 10 tests (PCM, bloques, solapamiento, validacion)
- VentanasDspTests: 10 tests (Hann, Hamming, Blackman-Harris extremos/centro/simetria)
- MapeadorModosTests: 30 tests (29 modos rigctld, S-meter dBm→S, VFO)

### feat: UI escritorio completa
- ViewModels MVVM: VentanaPrincipal, PanelRig, PanelMensajes, PanelRegistroQso
- Layout: barra rig (frecuencia, modo, S-meter, PTT), waterfall placeholder, mensajes digitales, formulario QSO
- Tema oscuro personalizado, compiled bindings con x:DataType

## [0.3.0] — 2026-03-22 — Capa nativa: Rig, DSP, Audio, Rotador

### feat: ClienteRigctld (Nativo.Rig)
- Cliente TCP a rigctld con polling 500ms, SemaphoreSlim thread-safe
- MapeadorModos: conversion bidireccional rigctld ↔ ModoOperacion/SubModoOperacion
- S-meter: conversion dBm → unidades S
- ConfiguracionRig: host, puerto, intervalo, potencia maxima

### feat: TransformadaCooleyTukey (Nativo.Dsp)
- FFT managed radix-2 DIT con twiddle factors pre-computados
- ITransformadaFourier: interfaz para swap futuro a FFTW3 nativa
- ProcesadorEspectro: PCM 16-bit → LineaEspectro (magnitudes dB, resolucion)
- VentanasDsp: Hann, Hamming, Blackman-Harris

### feat: PipelineAudioNAudio (Nativo.Audio)
- Captura/transmision con NAudio WaveInEvent/WaveOutEvent
- Pipeline pub/sub para multiples consumidores simultaneos
- Enumeracion de dispositivos de entrada/salida

### feat: ClienteRotctld (Nativo.Rotador)
- Cliente TCP a rotctld con polling 1s
- Soporte AZ/EL, deteccion de cambio por umbral

## [0.1.0] — 2026-03-22 — Fase 0: Cimientos

### feat: Estructura de solucion completa (14 proyectos + 5 test)
- Clean Architecture compartida entre escritorio y web
- Proyectos: Compartido, Dominio, Aplicacion, Infraestructura (+Sqlite, +Postgres), Nativo.Dsp, Nativo.ModosDigitales, Nativo.Audio, Nativo.Rig, Nativo.Rotador, IA, Escritorio, Web

### feat: Objetos de valor del dominio
- Indicativo, Frecuencia, Localizador, Coordenadas
- BandaRadio (24 bandas 2200m→1.2cm), ModoOperacion (48 modos ADIF + 43 submodos)
- RegionItu, NivelLicencia, LicenciaOperador

### feat: Modelo de compliance regulatorio
- PlanDeBanda, SegmentoBanda, ResultadoCompliance, IServicioCompliance

### feat: Interfaces del dominio
- IControlRig, IControlRotador, IAudioPipeline, IDecodificadorDigital, IRegistroDecodificadores
- IRepositorioQso, IUnidadDeTrabajo

### feat: Entidad Qso + MediatR + EF Core
- Qso.Crear/Completar + RegistrarQsoComando/Handler/Validador
- ContextoRadioAficionado + RepositorioQso + UnidadDeTrabajo
- Proveedores SQLite (escritorio) + PostgreSQL (web)

### test: 89 tests unitarios del dominio

- feat(web): rediseno de marca ETER (cabecera, hero, pie con insignia EA4IPV, fuentes Oswald/Inter locales, variables --marca-* por tema, tema Eter, PWA basica). ADR-036.

- feat(movil): pestana "Mas" con estacion compartida (unirse con codigo, enlace o QR, turno, radio en vivo de solo lectura), emergencias (5 formularios, borrador automatico, cola local sin conexion con reintentos), servicios en linea (indicativos, spots POTA/SOTA, calendario de concursos con copia local) y consulta rapida del logbook con registro de un toque; ajustes de accesibilidad (tamano de interfaz, reducir movimiento); `ClienteApiMovil`, textos es/en y 141 pruebas nuevas en Mobile.Tests.
