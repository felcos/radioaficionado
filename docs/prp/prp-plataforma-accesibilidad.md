# PRP: Plataforma y accesibilidad (configuracion portable, API y CLI, diagnostico, atajos, extensiones, actualizador seguro, accesibilidad total y telemetria opcional)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el usuario pueda llevar su estacion de un equipo a otro con un solo fichero y copias automaticas, automatizar y ampliar el producto con una interfaz documentada y una herramienta de linea de comandos, pedir ayuda enviando un paquete de diagnostico sin datos sensibles, reasignar los atajos de teclado, instalar extensiones con permisos explicitos, actualizar la aplicacion con garantia de que el paquete es autentico y con vuelta atras, usar todo el producto con teclado y lector de pantalla, y, solo si lo decide, compartir informes de fallos anonimos.

## Por Que

| Problema | Solucion |
|----------|----------|
| Cambiar de equipo o reinstalar obliga a reconfigurar todo a mano | Un fichero con toda la configuracion y los perfiles que se exporta e importa |
| Hay copia de seguridad, pero no se puede restaurar desde la aplicacion ni programar con calendario | Copias automaticas periodicas con retencion, comprobacion de integridad y restauracion guiada |
| No hay forma documentada de conectar otros programas ni de automatizar tareas | Interfaz documentada y herramienta de linea de comandos con las operaciones principales |
| Pedir ayuda exige describir el problema a ciegas y mandar ficheros que pueden contener datos privados | Paquete de diagnostico con vista previa y datos sensibles ocultados |
| Los atajos de teclado son fijos y no se pueden descubrir ni cambiar | Atajos configurables con deteccion de conflictos |
| Nadie puede ampliar el producto sin tocar su codigo | Extensiones de datos y de proceso externo con permisos declarados y revocables |
| Actualizar es descargar e instalar a mano, sin comprobar que el paquete es el oficial | Actualizador con verificacion de firma, aviso previo y reversion automatica |
| Las personas con discapacidad visual o motriz no pueden operar buena parte de la aplicacion | Operacion completa con teclado, soporte de lectores de pantalla y avisos por voz |
| No se sabe por que falla la aplicacion en equipos ajenos | Informes de fallo opcionales y anonimos, apagados por defecto |

## Criterios de Exito

- [ ] Exportar toda la configuracion y los perfiles genera 1 fichero; importarlo en un equipo limpio reproduce la configuracion en el 100 % de las opciones cubiertas por el test de ida y vuelta.
- [ ] Por defecto el fichero exportado contiene 0 contrasenas, claves ni certificados; si el usuario las incluye, van cifradas con una frase de paso.
- [ ] La copia automatica se ejecuta con la frecuencia elegida, conserva solo las ultimas N copias (N es `MaxBackups`, hoy 10 por defecto) y verifica su integridad; el 100 % de las copias de prueba se restaura correctamente.
- [ ] Restaurar una copia crea antes una copia de seguridad del estado actual (0 restauraciones sin red de seguridad).
- [ ] La interfaz documentada describe el 100 % de los puntos de acceso publicos, con ejemplos, y es accesible sin conexion y sin servicios externos.
- [ ] La herramienta de linea de comandos cubre, al menos, estado, listar y anadir contactos, exportar a formato ADIF, copia de seguridad, exportar e importar configuracion y diagnostico, con codigos de salida distintos para exito, error de uso y error de servicio.
- [ ] El paquete de diagnostico contiene 0 contrasenas, claves, tokens ni direcciones de red privadas (verificado con datos sensibles sembrados en un test) y se genera en menos de 30 s.
- [ ] El 100 % de las acciones con atajo se puede reasignar, y un conflicto de atajos nunca se guarda sin aviso.
- [ ] Una extension sin permiso concedido no puede leer ni escribir ningun dato (0 accesos no autorizados en las pruebas) y la revocacion surte efecto en menos de 5 s.
- [ ] El 100 % de las actualizaciones con firma o suma de control invalida se rechaza antes de instalar algo, y una actualizacion que no arranca vuelve sola a la version anterior en menos de 60 s.
- [ ] El 100 % de las funciones de las pantallas existentes se puede operar solo con teclado y el orden de tabulacion sigue el orden visual; 0 trampas de foco.
- [ ] Cada pantalla web tiene marcas de estructura, etiquetas en todos los controles y avisos legibles por lector de pantalla para los cambios de estado importantes, comprobado con un test automatico y una revision manual con lector (esta ultima anotada como pendiente).
- [ ] La telemetria esta apagada por defecto y, mientras lo este, se envian 0 bytes; si se activa, el usuario ve el contenido exacto antes de cada envio.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario exporta su configuracion e importa el fichero en otro equipo **ENTONCES** encuentra su estacion como la dejo, salvo los secretos si no los incluyo.
- [ ] **CUANDO** una copia automatica falla **ENTONCES** el usuario recibe un aviso con la causa y la copia anterior sigue intacta.
- [ ] **CUANDO** una extension pide un permiso **ENTONCES** el usuario lo ve explicado y decide concederlo o no.
- [ ] **CUANDO** el paquete de una actualizacion no coincide con su firma **ENTONCES** no se instala y se avisa.
- [ ] **CUANDO** el usuario navega solo con teclado **ENTONCES** llega a todas las funciones y siempre ve donde esta el foco.

## Restricciones

- Los secretos (contrasenas, claves de servicios, certificados) nunca salen del equipo salvo en una exportacion que el usuario pida con frase de paso, y nunca en diagnosticos ni en telemetria.
- Ninguna extension puede ejecutar codigo dentro de la aplicacion en este PRP: las extensiones son datos o procesos externos con permisos.
- Ninguna actualizacion se instala sin consentimiento del usuario (por defecto solo se avisa).
- La telemetria es opcional, anonima y desactivada por defecto; no se envia nada sin accion explicita.
- No se elimina funcionalidad existente (Art. 5): la copia de seguridad actual se conserva y se amplia.
- Todo funciona sin conexion salvo la comprobacion de actualizaciones y el envio opcional de informes.
- Sin servicios externos de terceros para documentacion, diagnostico o telemetria (Art. 6).
- Cumplimiento de privacidad: el usuario puede ver, exportar y borrar lo que se haya guardado sobre el.

## Dependencias

- Sistema de temas (catalogo de atajos, tamano de texto y aspecto de las pantallas nuevas) e i18n (textos traducibles).
- Perfiles de radio del PRP de control de radio (se incluyen en la exportacion cuando existan) y credenciales de confirmaciones (se excluyen por defecto).
- Un lugar donde publicar el manifiesto firmado de actualizaciones (la web publica del proyecto) y la custodia de la clave de firma por parte del usuario: pendientes de confirmar (se asume que el usuario custodia la clave y que se publica en la web publica; se anota en `PENDIENTES.md`).
- Cambia la fila "Auth" del Servicio local de ADR-007 (de "ninguna" a credenciales locales para clientes externos); ADR-005 (relay) queda intacto porque el Servicio es el cliente saliente del relay.

---

## Comportamiento Esperado

### Flujo Principal

1. Configuracion portable: en Ajustes > Copia y migracion el usuario pulsa "Exportar", elige que incluir (configuracion, perfiles, memorias, atajos, temas propios, plantillas, opcionalmente el logbook y los secretos con frase de paso) y recibe un fichero. En otro equipo pulsa "Importar", ve una vista previa de los cambios y los aplica o los rechaza, deshaciendo si algo falla.
2. Copias automaticas: elige frecuencia (cada hora, diaria, semanal), cuantas conservar y carpeta; la aplicacion las crea, comprueba su integridad y avisa de los fallos; en "Restaurar" elige una copia, ve su contenido y restaura todo o solo una parte.
3. Interfaz documentada y herramienta de linea de comandos: el usuario abre la documentacion de la interfaz desde la propia aplicacion, genera una credencial de acceso con permisos acotados y la usa con la herramienta de linea de comandos o con otros programas.
4. Diagnostico: ante un problema pulsa "Crear paquete de diagnostico", ve la lista de lo que contiene y de lo ocultado, lo guarda y lo envia a quien le ayuda.
5. Atajos: en Ajustes > Atajos ve todas las acciones, reasigna con un clic y una tecla, ve los conflictos y exporta o importa su esquema; puede tener esquemas distintos (por ejemplo, concurso).
6. Extensiones: instala una extension desde un fichero o carpeta local, ve sus permisos, concede o niega, la activa, la desactiva o la desinstala.
7. Actualizaciones: la aplicacion comprueba si hay version nueva, avisa con las novedades, y el usuario elige instalar; se verifica el paquete, se instala al reiniciar y, si no arranca, se vuelve a la version anterior.
8. Accesibilidad: el usuario opera con teclado y lector de pantalla; puede activar avisos por voz de eventos clave (llamada recibida, mensaje, alerta DX).
9. Telemetria: en el recorrido inicial y en Ajustes se le explica y se le pregunta; por defecto "no".

### Casos Limite

- Si el fichero importado es de una version posterior: se avisa y solo se importa lo reconocible, nunca se pierde el fichero.
- Si el fichero esta corrupto o fue manipulado: se rechaza con motivo y no se cambia nada.
- Si falta espacio o permisos al crear una copia: aviso con la causa; la copia anterior no se borra.
- Si la frase de paso es incorrecta: no se importa ningun secreto y se informa; el resto se puede importar.
- Si un programa externo llama con credencial caducada o revocada: se rechaza sin detalle sobre el motivo exacto.
- Si dos programas llaman a la vez: las operaciones de escritura se ordenan y no hay datos corruptos.
- Si el diagnostico incluye una ruta con el nombre del usuario del sistema: se sustituye por un marcador.
- Si se restaura una copia con la base de datos en uso: la restauracion cierra las conexiones o pide reiniciar el servicio, restaura y verifica antes de reabrir; si falla, se recupera la copia previa creada antes de restaurar.
- Si la direccion de un webhook apunta a un destino no permitido (por ejemplo la red de metadatos de la nube o una direccion que no es http o https): se rechaza al configurarla y no se siguen redirecciones.
- Si una extension se cuelga: se corta su acceso y el resto de la aplicacion sigue funcionando.
- Si la actualizacion se interrumpe a medias: la version actual permanece intacta y se puede reintentar.
- Si no hay conexion para comprobar actualizaciones: se omite sin molestar y se reintenta mas tarde.
- Si el lector de pantalla anuncia demasiadas novedades (decodificaciones, spots): se resume y se limita su frecuencia.

---

## Delta de Especificacion

> No existen `docs/specs/plataforma.md` ni `docs/specs/accesibilidad.md`: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual de copias y configuracion.

**Spec viva afectada:** `docs/specs/plataforma.md`

### AÑADIDO

#### Requisito: Exportar e importar la configuracion
El sistema DEBE exportar la configuracion, los perfiles y los datos elegidos a un solo fichero e importarlos en otro equipo con vista previa y reversion.

- **CUANDO** el usuario exporta **ENTONCES** obtiene un fichero con lo elegido.
- **CUANDO** importa en un equipo limpio **ENTONCES** la configuracion queda igual salvo los secretos no incluidos.
- **CUANDO** la importacion falla a medias **ENTONCES** se vuelve al estado previo sin cambios.
- **CUANDO** el fichero es de una version posterior **ENTONCES** se importa solo lo reconocible y se avisa.

#### Requisito: Secretos fuera de la exportacion
El sistema NO DEBE incluir contrasenas, claves ni certificados en una exportacion salvo peticion expresa con frase de paso.

- **CUANDO** el usuario exporta sin marcar secretos **ENTONCES** el fichero no contiene ninguno.
- **CUANDO** incluye secretos **ENTONCES** van cifrados y no se importan con una frase de paso incorrecta.

#### Requisito: Copia automatica periodica, integridad y restauracion
El sistema DEBE crear copias periodicas con retencion, comprobar su integridad y permitir restaurarlas total o parcialmente.

- **CUANDO** llega la hora programada **ENTONCES** se crea una copia y se verifica.
- **CUANDO** una copia falla **ENTONCES** se avisa y la anterior se conserva.
- **CUANDO** el usuario restaura **ENTONCES** se crea antes una copia del estado actual.
- **CUANDO** restaura solo una parte **ENTONCES** el resto no cambia.

#### Requisito: Interfaz documentada
El sistema DEBE ofrecer una interfaz de programacion documentada con descripcion formal y visor local, sin recursos externos.

- **CUANDO** el usuario abre la documentacion **ENTONCES** ve todos los puntos de acceso con ejemplos, sin conexion.
- **CUANDO** se anade un punto de acceso sin documentar **ENTONCES** la bateria de pruebas falla.

#### Requisito: Acceso local protegido
El sistema DEBE exigir una credencial con permisos acotados a todo programa externo que use la interfaz y proteger las operaciones de escritura frente a paginas web ajenas.

- **CUANDO** un programa llama sin credencial **ENTONCES** se rechaza.
- **CUANDO** una pagina web ajena intenta una operacion de escritura **ENTONCES** se rechaza.
- **CUANDO** el usuario revoca una credencial **ENTONCES** deja de funcionar en menos de 5 s.
- **CUANDO** una credencial tiene permiso solo de lectura **ENTONCES** no puede escribir.

#### Requisito: Herramienta de linea de comandos
El sistema DEBE ofrecer una herramienta de linea de comandos que ejecute las operaciones principales con salida legible por personas y por programas y codigos de salida distintos.

- **CUANDO** el usuario ejecuta la ayuda **ENTONCES** ve los comandos con ejemplos.
- **CUANDO** el servicio no esta en marcha **ENTONCES** la herramienta devuelve un codigo de error de servicio y un mensaje claro.
- **CUANDO** se pide salida para programas **ENTONCES** se obtiene en formato estructurado.

#### Requisito: Paquete de diagnostico sin datos sensibles
El sistema DEBE crear un paquete de diagnostico con registros, versiones, estado y configuracion saneada, con vista previa, y NO DEBE incluir secretos ni datos privados.

- **CUANDO** el usuario lo crea **ENTONCES** ve la lista de contenidos y de lo ocultado antes de guardarlo.
- **CUANDO** hay secretos en la configuracion o en los registros **ENTONCES** el paquete no los contiene.
- **CUANDO** el paquete incluye rutas con el nombre del usuario **ENTONCES** se sustituyen por un marcador.

#### Requisito: Atajos de teclado configurables
El sistema DEBE permitir reasignar todos los atajos, detectar conflictos y exportar e importar esquemas.

- **CUANDO** el usuario asigna un atajo ya usado **ENTONCES** se le avisa y elige sustituir o cancelar.
- **CUANDO** restaura los valores por defecto **ENTONCES** los atajos vuelven al esquema original.
- **CUANDO** cambia de esquema **ENTONCES** los atajos cambian al instante.

#### Requisito: Extensiones con permisos
El sistema DEBE permitir instalar extensiones de datos y de proceso externo con permisos declarados, concedidos por el usuario y revocables, y NO DEBE ejecutar codigo de extensiones dentro de la aplicacion.

- **CUANDO** el usuario instala una extension **ENTONCES** ve sus permisos y decide.
- **CUANDO** una extension intenta algo sin permiso **ENTONCES** se rechaza y se registra.
- **CUANDO** el usuario desinstala una extension **ENTONCES** se retiran sus datos y sus credenciales.
- **CUANDO** el manifiesto es invalido **ENTONCES** no se instala y se explica el motivo.

#### Requisito: Actualizacion segura con reversion
El sistema DEBE comprobar actualizaciones, verificar firma y suma de control antes de instalar, instalar solo con consentimiento y volver a la version anterior si la nueva no arranca.

- **CUANDO** hay una version nueva **ENTONCES** se avisa con las novedades y no se instala sin consentimiento.
- **CUANDO** la firma o la suma de control no coinciden **ENTONCES** no se instala y se avisa.
- **CUANDO** la version nueva no arranca **ENTONCES** se vuelve a la anterior automaticamente.
- **CUANDO** no hay conexion **ENTONCES** se omite la comprobacion sin molestar.

#### Requisito: Operacion completa con teclado
El sistema DEBE permitir operar todas las funciones con teclado, con foco siempre visible y orden coherente.

- **CUANDO** el usuario navega con tabulador **ENTONCES** recorre los controles en orden visual y siempre ve el foco.
- **CUANDO** abre un dialogo **ENTONCES** el foco entra en el y vuelve al cerrar.
- **CUANDO** pulsa la tecla de salto **ENTONCES** puede saltar la navegacion y llegar al contenido.

#### Requisito: Compatibilidad con lectores de pantalla
El sistema DEBE ofrecer estructura, etiquetas y avisos para lectores de pantalla en la web y en las aplicaciones de escritorio y movil.

- **CUANDO** cambia un estado importante (conexion, transmision, error) **ENTONCES** el lector lo anuncia.
- **CUANDO** llegan muchas novedades seguidas **ENTONCES** se resumen y se limita la frecuencia.
- **CUANDO** un control no tiene texto visible **ENTONCES** tiene una etiqueta accesible.

#### Requisito: Avisos por voz opcionales
El sistema DEBE ofrecer avisos hablados opcionales de eventos clave con voz del sistema y alternativa visual.

- **CUANDO** el usuario activa avisos por voz y se recibe una llamada **ENTONCES** se anuncia.
- **CUANDO** la voz no esta disponible **ENTONCES** queda el aviso visual.

#### Requisito: Telemetria de fallos opcional y anonima
El sistema DEBE ofrecer informes de fallos anonimos, desactivados por defecto, con vista previa y sin datos personales.

- **CUANDO** la telemetria esta desactivada **ENTONCES** no se envia nada.
- **CUANDO** el usuario la activa y ocurre un fallo **ENTONCES** ve el contenido exacto del informe antes de enviarlo.
- **CUANDO** el usuario la desactiva **ENTONCES** se borran los informes pendientes y el identificador de instalacion.
- **CUANDO** el usuario lo pide **ENTONCES** puede ver y borrar todo lo guardado.

#### Requisito: Registro de cambios de configuracion
El sistema DEBE registrar los cambios de configuracion importantes con fecha y origen.

- **CUANDO** se importa una configuracion, se restaura una copia o se concede un permiso **ENTONCES** queda anotado y visible para el usuario.

#### Requisito: Webhooks de eventos
El sistema DEBE poder avisar a una direccion local elegida por el usuario cuando ocurra un evento (contacto guardado, alerta) con firma del mensaje.

- **CUANDO** se guarda un contacto y hay un aviso configurado **ENTONCES** se envia el evento firmado a la direccion elegida.
- **CUANDO** la direccion no responde **ENTONCES** se reintenta con espera creciente y se pausa tras fallos repetidos.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **Copia de seguridad actual:** `IServicioBackup` (`CrearBackupAsync`, `LimpiarBackupsAntiguosAsync`, `ObtenerBackupsDisponibles`) en `Dominio/Interfaces`, implementado por `Infraestructura/Backup/ServicioBackup.cs` (carpeta `%APPDATA%/RadioAficionado/backups/`). **No hay operacion de restaurar.** `ConfiguracionGeneral` tiene `BackupAutomatico` y `MaxBackups` y `ConfiguracionApiController` expone crear y listar.
- **Configuracion:** `ServicioConfiguracionJson` (`%APPDATA%/RadioAficionado/configuracion.json`), con `ConfiguracionCompleta` (Estacion, Rig, Rotador, Audio, DxCluster, General). No hay version de esquema en el fichero (no verificado en el serializador).
- **API local:** `Servicio` expone `api/configuracion`, `api/logbook`, `api/dxcc`, `api/contest`, `api/activaciones`, `api/propagacion`, `api/satelites`, `api/busqueda` en `http://localhost:5200`. No se ve `[Authorize]`, ni configuracion de CORS, ni paquete de OpenAPI en `Program.cs` ni en los `.csproj`. Un sitio web ajeno abierto en el mismo equipo podria enviar escrituras al servicio local (por ejemplo formularios entre origenes); la validacion de origen no esta verificada.
- **Web publica:** ya tiene claves de API para control remoto (`ClaveApi`, `ApiKeysController`, `ServicioApiKeys`, `hash_clave`, `salt`, prefijo) y un `RateLimitingMiddleware`: patron reutilizable para las credenciales locales.
- **Atajos:** solo `operacion.js` (`manejarAtajoTeclado`: F1 a F6 y Escape, ignorados en campos de texto) y el Lanzador; sin ayuda ni reasignacion.
- **Accesibilidad:** 28 usos de `aria-` en todas las vistas web, 0 `AutomationProperties` en las vistas de Avalonia; el `_LayoutApp` no marca regiones ni salto al contenido (no verificado en detalle). `waterfall.js` y `ControlWaterfall` son graficos sin equivalente de texto.
- **Actualizador:** no hay ninguno. Existe `RadioAficionado.Lanzador` (arranca procesos con `Process.Start`) y la web publica ofrece descargas en `/descargas/*.tar.gz` (`_Layout.cshtml`). `Servicio` se publica como un solo fichero.
- **Registro:** Serilog con ficheros en `logs/` por aplicacion y `CorrelationId`.
- **Almacen de secretos:** el PRP de confirmaciones introduce `IAlmacenCredenciales` en Dominio (aun sin commit): los secretos de este PRP (frase de paso no se guarda; secreto HMAC de webhooks, destino de telemetria con clave) usan ese almacen en vez de `configuracion.json`.
- **Ficheros verificados:** `ServicioConfiguracionJson` existe en `Infraestructura/Configuracion`; las descargas de la web son `/descargas/RadioAficionado-*-x64.tar.gz` (Windows y Linux); `Lanzador/Program.cs` usa `Process.Start`; no existe `RadioAficionado.Cli`.
- **Terceros:** la plataforma .NET incluye ECDSA P-256 y SHA-256 en su biblioteca base; no se conoce soporte nativo de Ed25519 (no verificado para .NET 10). Se elige ECDSA P-256 para no depender de paquetes.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Formato del paquete de configuracion | Fichero comprimido con extension propia, un manifiesto con version de esquema, version de la aplicacion y lista de contenidos, y una carpeta por area; los secretos, si se incluyen, en un fichero aparte cifrado con frase de paso (derivacion de clave con PBKDF2 y cifrado autenticado AES-GCM de la biblioteca base) |
| Que incluye por defecto | Configuracion, perfiles, memorias, atajos, temas propios, plantillas; NO secretos NI logbook (el logbook se exporta como ADIF o se marca de forma explicita) |
| Copias | Se amplia `IServicioBackup` (sin quitar nada) con restaurar, verificar y programar; el planificador es una tarea en segundo plano del Servicio y del Escritorio (si ambos corren a la vez sobre la misma carpeta, un bloqueo de fichero evita copias duplicadas) |
| API | Documento de descripcion generado con el paquete oficial de OpenAPI de ASP.NET (a verificar con Art. 22) y visor propio, ligero y local; sin Swagger UI descargada de CDN |
| Seguridad local | Credenciales locales con permisos (`lectura`, `escritura-log`, `control`, `config`) guardadas como hash; cabecera de credencial para clientes externos; validacion de `Origin` y `Host` (tambien en las conexiones SignalR de `/hubs/*`) y antiforgery para las escrituras del navegador propio; la interfaz de la propia aplicacion, el Escritorio como cliente del Servicio y el Lanzador reciben una credencial de sesion local automatica al arrancar (la misma que el PRP de control de radio llama "token de sesion local": un solo mecanismo, no dos) y no piden credencial manual |
| CLI | Proyecto nuevo `RadioAficionado.Cli` (consola, un solo fichero) que usa la interfaz documentada; no accede a la base de datos directamente |
| Diagnostico | Paquete comprimido con vista previa; reglas de saneado centralizadas y probadas con datos sembrados |
| Atajos | Catalogo de comandos del PRP de temas; esquemas guardados en la configuracion JSON; reasignacion en este PRP |
| Extensiones | Solo datos (temas, idiomas, plantillas, tablas) y procesos externos con credenciales locales de permisos acotados y manifiesto; sin cargar ensamblados en proceso (queda como PRP futuro con aislamiento) |
| Instalacion de extensiones | Solo desde fichero o carpeta local; sin tienda en linea |
| Actualizador | Manifiesto firmado con ECDSA P-256 (clave publica incrustada), suma SHA-256 por paquete, descarga por HTTPS, instalacion en carpeta paralela y cambio atomico con el Lanzador, copia de la version anterior y comprobacion de arranque; por defecto solo avisa. Alcance: Escritorio, Servicio y Lanzador; la app Movil se actualiza por las tiendas de aplicaciones y queda fuera |
| Carpeta de datos | La ubicacion elegida (modo portable o unidad externa) se guarda en un puntero pequeno fuera de esa carpeta (en `%APPDATA%/RadioAficionado/`, nombre a fijar en la Fase 1, no verificado), porque `configuracion.json` vive dentro de la carpeta movida |
| Webhooks | Los de este PRP son un emisor generico de eventos de la estacion (`EmisorWebhooks`); `prp-servicios-en-linea` define un canal de push por webhook (`ProveedorPushWebhook`): al implementar el segundo se reutiliza el emisor de este PRP en lugar de duplicarlo |
| Canales | Estable y beta, elegibles |
| Telemetria | Solo informes de fallo (tipo de excepcion, trazas sin rutas ni argumentos, version, sistema operativo, identificador de instalacion aleatorio y regenerable); vista previa; desactivada; el destino es configurable y sin destino no se envia nada |
| Voz | Sintesis del navegador en la web (sin servicios en linea); en escritorio queda para despues (depende de la plataforma) |
| Webhooks | Direccion local o de la red del usuario, firma HMAC del cuerpo, reintentos con espera creciente |

### Arquitectura Afectada

- **Capa Dominio:** `PaqueteConfiguracion` y su manifiesto, `ICreadorPaquetes`, `IImportadorPaquetes`, `IServicioBackup` ampliado (restaurar, verificar), `ICredencialLocal` y `IRepositorioCredencialesLocales`, `EsquemaAtajos`, `IServicioAtajos`, `ManifiestoExtension`, `IGestorExtensiones`, `ManifiestoActualizacion`, `IVerificadorActualizaciones`, `ConfiguracionTelemetria`. Sin dependencias nuevas.
- **Capa Aplicacion:** casos de uso de exportar, importar con vista previa, restaurar, crear diagnostico, concederse y revocar permisos, comprobar y preparar actualizacion.
- **Capa Infraestructura:** `CreadorPaquetesZip`, `ImportadorPaquetes`, `CifradorFrasePaso`, `SaneadorDiagnostico`, `ServicioBackup` modificado, `PlanificadorBackups`, `AlmacenCredencialesLocales`, `GestorExtensiones`, `VerificadorFirmaActualizacion`, `ServicioActualizaciones`, `EnviadorTelemetria`, `EmisorWebhooks`.
- **Servicio:** documento y visor de la interfaz, middleware de credencial local y validacion de origen, controladores de paquetes, copias, diagnostico, atajos, extensiones, actualizaciones y telemetria; marcas de estructura y salto al contenido en el diseno comun; avisos para lectores (regiones vivas).
- **Web publica:** estructura accesible y voz opcional; endpoint opcional de recepcion de informes de fallo y alojamiento del manifiesto de actualizaciones (despliegue diferido).
- **Escritorio y Movil:** vistas de copia y migracion, atajos, extensiones, actualizaciones y privacidad; `AutomationProperties` y orden de tabulacion en todas las vistas.
- **Nuevo proyecto:** `RadioAficionado.Cli` y su proyecto de pruebas (o carpeta en uno existente).
- **Lanzador:** aplicar actualizacion y revertir.

### Modelo de Datos

Verificado contra `SCHEMA.md`: no hay tablas nuevas en `ContextoRadioAficionado` ni en el contexto de identidad. La informacion nueva vive en ficheros del usuario, en la carpeta de datos de la aplicacion:

| Fichero | Contenido |
|---------|-----------|
| `configuracion.json` | Se amplia con `Atajos` (esquemas), `Copias` (frecuencia, retencion, carpeta), `Actualizaciones` (canal, modo), `Telemetria` (activada, destino) y version de esquema |
| `credenciales-locales.json` | Prefijo, hash con sal, permisos, fecha, ultimo uso; nunca el valor de la credencial |
| `extensiones/<id>/extension.json` | Manifiesto: id, nombre, version, permisos, tipo; mas los datos de la extension |
| `auditoria-config.jsonl` | Registro de cambios de configuracion importantes (fecha, tipo, origen) |
| `telemetria/pendientes/*.json` | Informes pendientes con vista previa (se borran al enviar o desactivar) |

Si la web publica recibiera informes de fallo, se guardaran como ficheros con retencion de 30 dias y sin tabla (despliegue diferido; no verificado).

### Integraciones

- Servidor de actualizaciones: la web publica (manifiesto firmado y paquetes). Despliegue diferido (Regla 4).
- Paquete de OpenAPI de ASP.NET: a verificar con Art. 22.
- Sintesis de voz del navegador: local al sistema, sin servicio en linea.
- Webhooks: direcciones elegidas por el usuario.
- Sin servicios de terceros para telemetria; el destino es propio.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros o fichero invalido (manifiesto, version, extension) | 400 | Campo y motivo |
| Credencial ausente, caducada o revocada | 401 | "No autorizado" (sin motivo exacto) |
| Credencial sin el permiso necesario o origen no permitido | 403 | "Permiso insuficiente" |
| Copia, extension o credencial no encontrada | 404 | "No encontrado" |
| Importacion, restauracion o actualizacion ya en curso | 409 | "Operacion en curso" |
| Fichero de importacion demasiado grande (mayor de 200 MB) | 413 | "Fichero demasiado grande" |
| Firma o suma de control de actualizacion invalida | 422 | "Paquete no autentico, no se instalo" |
| Sin espacio, sin permisos de escritura o sin servidor de actualizaciones | 503 | Causa y accion recomendada |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin secretos |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (verificado el 2026-11-23: no existe todavia; lo crea `prp-saneamiento-tecnico`. Si ya existe al archivar este PRP se actualiza; si no, se crea con la arquitectura vigente mas este delta).

- **AÑADIDO:** `PaqueteConfiguracion`, `CreadorPaquetesZip`, `ImportadorPaquetes`, `CifradorFrasePaso`, `PlanificadorBackups`, `SaneadorDiagnostico`, `AlmacenCredencialesLocales`, middleware de credencial local, documento y visor de la interfaz, `RadioAficionado.Cli`, `ServicioAtajos`, `GestorExtensiones`, `VerificadorFirmaActualizacion`, `ServicioActualizaciones`, `EnviadorTelemetria`, `EmisorWebhooks`, ADR de credenciales locales y proteccion de la interfaz local (provisional ADR-015), ADR de actualizador firmado (provisional ADR-016), ADR de extensiones sin codigo en proceso (provisional ADR-017); varios PRP proponen los mismos numeros, se asigna el siguiente libre al archivar. Actualiza ademas la fila de autenticacion de ADR-007.
- **MODIFICADO:** `IServicioBackup` y `ServicioBackup` (restaurar, verificar, programar; sin quitar metodos), `ConfiguracionGeneral` y `ConfiguracionCompleta` (campos nuevos), `Program.cs` del Servicio (middleware, documento de API), `ConfiguracionApiController`, `operacion.js` (atajos desde el esquema), diseno comun web (estructura accesible), vistas de escritorio y movil (accesibilidad), `Lanzador` (aplicar y revertir).
- **ELIMINADO:** nada.

Invariantes: Dominio sin dependencias de infraestructura; ningun secreto en paquetes, diagnosticos ni telemetria por defecto; sin carga de codigo de extensiones en proceso; toda instalacion de actualizacion tras verificar firma; webhooks solo a destinos validados y sin seguir redirecciones; no contradice ADR-001 a ADR-008 salvo la fila de autenticacion de ADR-007, que se actualiza.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo existente (Art. 5 y 7).
**Entregable:** `docs/specs/plataforma.md` con el comportamiento actual de copias y configuracion; tests de caracterizacion de `ServicioBackup`, `ServicioConfiguracionJson` y `ConfiguracionApiController`; inventario de atajos y de puntos de acceso de la interfaz local.
**Depende de:** nada.

### Fase 1: Paquete de configuracion y copias
**Objetivo:** Exportar, importar, programar y restaurar.
**Entregable:** `PaqueteConfiguracion`, creador e importador con vista previa y reversion, cifrado de secretos con frase de paso, version de esquema con migracion de campos, `ServicioBackup` ampliado (restaurar y verificar), `PlanificadorBackups` con retencion por antiguedad (diarias, semanales y mensuales), restauracion parcial, carpeta de datos configurable (modo portable y carpeta compartida con bloqueo), registro de cambios de configuracion, asistente "restaurar en equipo nuevo", puntos de acceso de exportar, importar y copias en la interfaz local (los usa la herramienta de linea de comandos), tests de ida y vuelta.
**Depende de:** Fase 0

### Fase 2: Seguridad local y documentacion de la interfaz
**Objetivo:** Proteger la interfaz local y documentarla.
**Entregable:** credenciales locales con permisos y revocacion, validacion de origen, antiforgery en escrituras, documento de descripcion formal, visor local, test que exige documentar cada punto de acceso nuevo.
**Depende de:** Fase 0

### Fase 3: Herramienta de linea de comandos
**Objetivo:** Automatizar sin interfaz grafica.
**Entregable:** `RadioAficionado.Cli` con estado, contactos, ADIF, copia, configuracion, diagnostico y ayuda; codigos de salida; salida estructurada (JSON) en todos los comandos; pruebas.
**Depende de:** Fase 2

### Fase 4: Paquete de diagnostico
**Objetivo:** Pedir ayuda sin filtrar datos.
**Entregable:** `SaneadorDiagnostico`, vista previa, pagina de salud del sistema (herramientas externas detectadas, espacio en disco, puertos, permisos, versiones), tests con datos sensibles sembrados en cada campo secreto conocido, incluidos el secreto de webhooks y las credenciales locales.
**Depende de:** Fase 1

### Fase 5: Atajos configurables y avisos
**Objetivo:** Teclado a la medida y eventos externos.
**Entregable:** `ServicioAtajos`, esquemas por actividad (concurso, DX, activacion) y compatibilidad con teclados programables, conflictos, importar y exportar, `operacion.js` sobre el esquema; webhooks firmados con validacion de destino y reintentos con espera creciente.
**Depende de:** Fase 2 y PRP de temas (catalogo de atajos)

### Fase 6: Accesibilidad total
**Objetivo:** Operar con teclado y lector.
**Entregable:** estructura y salto al contenido en el diseno comun, orden de tabulacion, foco visible, atrapado de foco en dialogos, regiones vivas con limitacion de frecuencia, texto equivalente de waterfall y grafica de estado, etiquetas en todos los controles, `AutomationProperties` en Avalonia, avisos por voz del navegador, test automatico de estructura y lista de revision manual con lector. Reparto con `prp-sistema-temas-ux`: aquel PRP pone `AutomationProperties` en los controles que crea o toca; este las pone en el resto de las vistas y en las web.
**Depende de:** Fase 5

### Fase 7: Extensiones
**Objetivo:** Ampliar sin tocar el codigo.
**Entregable:** manifiesto, instalacion local, permisos concedidos y revocables por credencial local, extensiones de datos (temas, idiomas, plantillas, tablas), extensiones de proceso externo, vista de gestion, pruebas de rechazo. El formato de un paquete de idioma lo fija `prp-i18n-web` (no verificado: los `.resx` no se cargan en caliente, por lo que se necesita una capa de superposicion en JSON; se coordina al implementar).
**Depende de:** Fases 2 y 5

### Fase 8: Actualizador seguro
**Objetivo:** Actualizar con garantia y reversion.
**Entregable:** manifiesto firmado, `VerificadorFirmaActualizacion`, descarga con suma de control, instalacion en carpeta paralela, aplicacion y reversion con el Lanzador, comprobacion de arranque, canales, aviso previo; publicacion de la lista de componentes con sus sumas de control en cada version; herramienta de firma para el mantenedor; clave y publicacion anotadas como pendientes.
**Depende de:** Fase 1

### Fase 9: Telemetria opcional
**Objetivo:** Informes de fallo anonimos y bajo control.
**Entregable:** `EnviadorTelemetria`, vista previa, pantalla de privacidad con ver y borrar, recepcion opcional en la web publica (despliegue diferido) con limite de tamano por informe (64 KB) y el limite de peticiones existente, pruebas de 0 bytes cuando esta apagada.
**Depende de:** Fase 4

### Fase 10: Cierre
**Objetivo:** Documentar.
**Entregable:** los tres ADR (credenciales locales, actualizador, extensiones), actualizacion de ADR-007, `docs/specs/plataforma.md`, `docs/specs/accesibilidad.md`, guias para extensiones y para la linea de comandos, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md.
**Depende de:** Fases 6, 7, 8 y 9

---

## Pre-Mortem

1. **Riesgo tecnico:** el actualizador deja la aplicacion inservible (fichero en uso, antivirus, permisos) o la reversion falla, y el usuario pierde su instalacion.
2. **Riesgo funcional:** la exportacion o el diagnostico filtra un secreto por un campo olvidado, o la importacion de una configuracion antigua deja una configuracion inconsistente.
3. **Riesgo operativo:** las credenciales locales y los permisos complican el uso normal (la aplicacion grafica deja de funcionar) o abren una puerta; o las extensiones externas con permisos amplios se usan para extraer datos.

**Mitigaciones:**
- Riesgo 1: instalacion en carpeta paralela con cambio atomico, copia de la version anterior hasta confirmar el arranque, comprobacion de arranque con tiempo limite y reversion automatica; pruebas con paquetes corruptos y arranques fallidos; por defecto solo avisa.
- Riesgo 2: lista de campos secretos centralizada, saneado por reglas y por patrones, test con datos sembrados en cada campo conocido, vista previa y version de esquema con migraciones probadas con ficheros de versiones anteriores.
- Riesgo 3: la interfaz grafica propia se autentica por origen y antiforgery sin credencial manual; permisos acotados y por defecto de solo lectura; revocacion inmediata y registro de cambios visibles; las extensiones piden permisos uno a uno con explicacion.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
1. Copias con calendario y retencion por antiguedad (diarias, semanales, mensuales) y comprobacion de integridad.
2. Restauracion parcial (solo atajos, solo temas, solo perfiles) con vista previa.
3. Modo portable: carpeta de datos configurable junto al ejecutable o en una unidad externa.
4. Pagina de salud del sistema con herramientas externas detectadas, espacio en disco, permisos y versiones.
5. Comparador de configuraciones (que cambia entre el fichero y la instalacion actual).

### Ronda 2 — Lo que se escapa a otros
1. Webhooks firmados para integrarse con automatizaciones domesticas y de estacion.
2. Carpeta de datos compartible entre equipos mediante sincronizadores de ficheros del propio usuario, con bloqueo para evitar escrituras simultaneas.
3. Avisos por voz con la sintesis del navegador para operadores ciegos o que operan sin mirar la pantalla.
4. Perfiles de atajos por actividad (concurso, DX, activacion) y compatibilidad con teclados programables.
5. Salida legible por programas en todos los comandos de la herramienta para scripts y tareas programadas.

### Ronda 3 — Lo que nadie ha pensado
1. Registro de auditoria de cambios de configuracion visible para el usuario.
2. Asistente "restaurar en equipo nuevo" que guia paso a paso (instalar, importar, comprobar radios y herramientas externas).
3. Lista de componentes y sumas de control publicadas con cada version para que cualquiera verifique la descarga.
4. Modo kiosco o solo lectura para estaciones de club y demostraciones.
5. Perfil de rendimiento exportable (uso de CPU y memoria durante una sesion) para diagnostico.

**Se incorporan al alcance:** R1 puntos 1 a 4 (Fases 1, 4 y 6); R2 puntos 1, 2, 3, 4 y 5 (Fases 1, 3, 5 y 6); R3 puntos 1, 2 y 3 (Fases 1, 4 y 8).
**Pasan a PRP futuro (ROADMAP):** R1 punto 5 (comparador de configuraciones, depende de la vista previa de importacion ya incluida; se amplia despues), R3 punto 4 (kiosco y solo lectura, con el PRP de estacion compartida y roles) y punto 5 (perfil de rendimiento, con el PRP de calidad de decodificadores). Extensiones con codigo en proceso y aislamiento: nuevo PRP `prp-extensiones-codigo`; avisos por voz en escritorio y movil: PRP futuro por depender de la plataforma.

**Escenarios de las ideas incorporadas (completan el Delta):**

- **CUANDO** el usuario elige retencion por antiguedad **ENTONCES** se conservan las diarias, semanales y mensuales indicadas y se borran las demas.
- **CUANDO** el usuario cambia la carpeta de datos a una unidad externa **ENTONCES** la aplicacion usa esa carpeta y avisa si no esta disponible.
- **CUANDO** dos equipos intentan usar a la vez la carpeta compartida **ENTONCES** el segundo ve un aviso de bloqueo y no escribe.
- **CUANDO** el usuario abre la pagina de salud **ENTONCES** ve el estado de cada herramienta externa y de los recursos del equipo.
- **CUANDO** el usuario usa el asistente de equipo nuevo **ENTONCES** se le guia hasta comprobar que radio y herramientas funcionan.
- **CUANDO** se publica una version **ENTONCES** se publican tambien las sumas de control de sus componentes.
- **CUANDO** el usuario cambia de esquema de atajos por actividad **ENTONCES** los atajos cambian al instante.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`; JS con `'use strict'`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A.
- **Testing:** unitarios (paquetes, cifrado, saneado, firma, atajos, permisos), integracion (interfaz local con credenciales, copias, actualizador con paquetes corruptos) y de estructura accesible; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/plataforma.md`, `docs/specs/accesibilidad.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Servicio y Escritorio; `RadioAficionado.Cli` en la solucion; sin migraciones de base de datos.
- **Seguridad:** `/project:seguridad` ejecutado; 0 secretos en paquetes, diagnosticos y telemetria; firma verificada antes de instalar; extensiones sin acceso sin permiso.
- **Accesibilidad:** test automatico de estructura y revision manual con lector (pendiente del usuario, anotada).
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, los tres ADR nuevos y la actualizacion de ADR-007, guias.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `IServicioBackup` no tiene restaurar: una copia que no se puede restaurar no es una copia.
- La interfaz local no exige credencial ni valida el origen de las escrituras.
- No verificado: soporte nativo de Ed25519 en .NET 10 (se usa ECDSA P-256).

### Anti-Patrones Descubiertos
- Atajos de teclado fijos en el codigo de una pantalla y sin ayuda ni alternativa.

### Soluciones Utiles
- (2026-11-26, construccion parcial: Fase 6 y atajos de la Fase 5) Un auditor estatico puro (texto entra, hallazgos salen) con tres capas de escaneo (ficheros reales, HTML renderizado, estructura del diseno comun) convierte la accesibilidad en una regresion que rompe un test. Primer escaneo: 51 errores en Razor, 2 en CSS y 86 en AXAML, todos corregidos con cambios minimos.
- Las reglas de atajos (formato, reservas, conflicto por igualdad y por prefijo) viven solo en C#; el navegador pide y pinta. Un conflicto devuelve 409 y no guarda nada hasta confirmar.
- `placeholder` o `Watermark` como unico nombre se trata como aviso (los lectores lo leen, pero desaparece al escribir), no como error, para no bloquear a otros PRP; la linea base de avisos solo puede bajar.
- Gotcha: `#acc-...` coincide con un color hexadecimal; los escaneos de colores en JS deben exigir comillas alrededor.
- Gotcha: `aria-hidden` en un control enfocable es peor que no poner nada: el teclado llega y el lector no lo dice (regla AX15).

### Ampliaciones propuestas por la construccion (3 rondas; el PRP ya traia las suyas, estas son nuevas)
- **Ronda 1 (lo que falta):** resumen de texto vivo del waterfall del Escritorio; `aria-live` global en la Web publica; localizacion de los nombres accesibles de AXAML; auditar el marcado generado por JavaScript; llamar a `ajustarIntervalo()` desde los temporizadores existentes; ayuda contextual `?` por pantalla.
- **Ronda 2 (lo que se escapa a otros):** modo de lectura por voz continua para operar sin pantalla (una tecla informa frecuencia, modo y S-meter); atajos para teclados programables y macropads con perfiles por actividad y deteccion del dispositivo; salto entre regiones con teclas (`F6` estilo Windows); anuncio sonoro opcional (tonos) para TX y RX como los lectores de radio para ciegos; subtitulos de las decodificaciones.
- **Ronda 3 (lo que nadie ha pensado):** modo de operacion para personas con temblor (retardo y confirmacion en el PTT, objetivos tactiles de 44 px y antirrebote); prueba automatica de recorrido por teclado con navegador sin cabeza en CI (tabulador por todas las pantallas, sin trampas de foco); guion de revision con lector (30 comprobaciones) generado desde el auditor; perfil de movimiento vestibular (sin parpadeos ni desplazamientos automaticos en la cascada).
- Las ideas se anotan en `DEUDA.md` y las grandes pasan a `docs/prp/ROADMAP.md` como futuros PRP.

### Aprendizajes de la construccion de las Fases 0-4 y 7-9 (2026-11-26)
- **Gotcha (perdida de datos evitada):** `ServicioBackup` nombra cada copia con la hora en segundos; restaurar una copia y crear justo antes la "copia del estado actual" en el mismo segundo SOBRESCRIBIA los ficheros de la copia que se iba a restaurar. Ahora se espera a que no exista una carpeta con el nombre de la nueva y, si coincidiera, no se restaura (`copia_previa_en_conflicto`). Test: `Restaurar_Total_CreaAntesUnaCopiaDelEstadoActual`.
- **Gotcha:** en Windows un antivirus puede bloquear un instante el fichero de destino de un `File.Move(..., overwrite: true)`; la escritura atomica de JSON reintenta unas veces antes de fallar (un test de sesion local fallaba de forma intermitente con la bateria completa).
- **Gotcha:** una prueba de revision de secretos del repositorio vigila `password=valor` en cualquier fichero versionado: los valores sembrados en pruebas deben llevar `Ejemplo` (o similar) para quedar fuera.
- **Decision que ahorro trabajo:** `Sec-Fetch-Site` (cabecera que las paginas no pueden falsificar) mas la validacion de `Origin` que ya existia sustituyen al antiforgery por formulario del PRP sin tocar ninguna vista (ADR-032).
- **Solucion util:** generar OpenAPI desde `IApiDescriptionGroupCollectionProvider` y los comentarios XML evita un paquete y convierte la documentacion en una regresion: un punto de acceso nuevo sin `<summary>` rompe un test (linea base vacia).
- **Solucion util:** una sola tabla probada (`PoliticaPermisosApi`) que cierra por defecto (`config`) en vez de listas de permisos repartidas por los controladores.
- **Solucion util:** los guardias existentes del repositorio (dependencias en `ARQUITECTURA.md`, inventario de salidas del modo demo) cazaron dos olvidos reales: el proyecto `Cli` sin reglas y `EmisorWebhooks` sin cierre en demo. Todo componente que sale a la red debe recibir `IServicioModoDemo`.
- **Anti-patron evitado:** el manifiesto del actualizador se firma como TEXTO exacto (sin canonicalizar JSON) y se verifica antes de interpretarlo.
- **Pendiente de verificar con terceros:** soporte nativo de Ed25519 en .NET 10 (se uso ECDSA P-256) y el paquete oficial `Microsoft.AspNetCore.OpenApi` (no se adopto, Art. 22).
