# PRP: Modo emergencia (EmComm): formularios, mensajes sin conexion con cola y reenvio, registro de red y exportacion abierta

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Construido (fases 0 a 6, 2026-11-26; ADR-023; pruebas reales en `PENDIENTES.md`; falta el panel de Escritorio y la fase 2)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que un grupo de radioaficionados en una emergencia o un simulacro pueda rellenar formularios normalizados, guardar mensajes sin conexion y reenviarlos por el canal que haya disponible, y llevar el registro de la red (quien se registro, que trafico paso), todo sin depender de Internet y exportable en formatos abiertos.

## Por Que

| Problema | Solucion |
|----------|----------|
| En una emergencia se escribe en papel y se pierde, se duplica o no se puede reenviar | Formularios digitales normalizados con numeracion y copia local inmediata |
| Sin Internet, muchas herramientas no sirven | Todo funciona sin conexion: la app no necesita ningun servicio externo |
| Un mensaje preparado hoy debe salir cuando haya un canal, por el que sea | Cola de mensajes con reenvio automatico por el canal disponible y estado visible |
| El registro de la red (check-ins, trafico) se lleva a mano y luego hay que pasarlo a limpio | Registro de red con check-ins, trafico y horas, y exportacion al instante |
| Cada organizacion usa formularios distintos | Formularios definidos por datos: se pueden anadir y adaptar sin tocar el programa |
| En la urgencia, la interfaz habitual distrae | Modo emergencia: pantalla simplificada, de alto contraste y con los paneles imprescindibles |
| Los datos de emergencia pueden ser personales y delicados | Cifrado opcional en reposo, retencion configurable y purga con confirmacion |
| No hay forma de entrenar sin una emergencia real | Datos y modo de simulacro, marcados claramente como ejercicio |

## Criterios de Exito

- [ ] El 100 % de los mensajes guardados permanece tras un corte brusco de la aplicacion (prueba con cierre forzado); el borrador se guarda al menos cada 5 s mientras se escribe.
- [ ] Rellenar y guardar un formulario ICS-213 de 8 campos con 5 pruebas de usuario tarda menos de 3 min en media la primera vez y menos de 1 min a la tercera.
- [ ] Un mensaje en cola sin canal disponible se entrega por el primer canal automatico (Winlink, APRS o un canal de prueba en los tests) que quede disponible en menos de 60 s desde que aparece, en el 100 % de los casos de prueba; los canales manuales (fichero, impresion, voz) solo se ofrecen, nunca se usan solos.
- [ ] Enviar dos veces el mismo mensaje por el mismo canal crea 0 duplicados en el receptor (identificador unico por mensaje).
- [ ] Una red de 50 check-ins se registra y se exporta en menos de 5 s y el fichero exportado se reimporta con 0 perdidas.
- [ ] La app arranca, muestra todos los formularios y permite guardar con 0 conexiones de red activas.
- [ ] Con el cifrado en reposo activo, 0 mensajes ni check-ins legibles en el fichero de base de datos en la prueba de inspeccion.
- [ ] Cada fallo de canal (sin conexion, sin TNC, sin pasarela) muestra que paso y que hacer, sin perder el mensaje.
- [ ] Todas las pantallas del modo emergencia cumplen contraste AAA en alto contraste y se manejan con objetivos tactiles de al menos 44 px.
- [ ] 0 accesos a rutas ajenas a emergencias (control del radio, PTT, configuracion, buzon de Winlink) desde un dispositivo autorizado por PIN, en las pruebas de rutas.
- [ ] Un PIN no se puede recuperar de la base de datos de dispositivos en la prueba de inspeccion (solo existe una huella con sal y coste alto).

**Criterios como escenario:**

- [ ] **CUANDO** el usuario guarda un formulario sin ningun canal disponible **ENTONCES** queda en la cola como "pendiente" y no se pierde.
- [ ] **CUANDO** aparece un canal disponible **ENTONCES** los mensajes pendientes se envian y su estado pasa a "entregado".
- [ ] **CUANDO** se registra un check-in **ENTONCES** aparece en el registro de la red con su hora.
- [ ] **CUANDO** el usuario exporta el registro **ENTONCES** obtiene un fichero en formato abierto que se puede reimportar.
- [ ] **CUANDO** el modo ejercicio esta activo **ENTONCES** todo lo que se crea queda marcado como ejercicio y nunca se envia por un canal real sin confirmacion.

## Restricciones

- Todo funciona sin conexion a Internet y sin ningun servicio externo; ningun dato de emergencia sale a la web publica.
- Los formularios son definiciones de datos, no codigo: no pueden ejecutar nada.
- Los formularios de fabrica reproducen la estructura de campos de formularios publicos; no se copia material con derechos de terceros y se indica la fuente de cada uno.
- La app no sustituye a los procedimientos oficiales ni a los avisos de proteccion civil: lo indica de forma visible.
- El contenido que se transmite por radio no se cifra (restriccion legal de la radioaficion); el cifrado es solo para el almacenamiento local.
- Los datos personales (salud, ubicacion de personas) se tratan segun la normativa del pais: la app informa y permite retencion y purga, no decide por el usuario.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).
- Debe funcionar en Windows; Linux y macOS como plataformas secundarias.

## Dependencias

- **Parte independiente (este PRP):** formularios, mensajes y cola, registro de red, modo emergencia, exportacion, ejercicio y simulacro, con los canales "fichero o memoria USB", "impresion" y "lectura por voz".
- **Parte dependiente (se activa cuando existan los PRP):** el canal de Winlink (PRP 14) y el canal de APRS por radio (PRP 6). Sin ellos, esos canales aparecen como "no disponibles" con una explicacion y el resto funciona igual.
- El sistema de temas del PRP 2 (alto contraste y objetivos grandes) para el modo emergencia; hasta entonces se usan los estilos actuales.
- El almacen de credenciales del PRP 1 (`IAlmacenCredenciales`, ya existe en `Dominio/Interfaces`) y el componente comun de cifrado local `IProtectorDatosLocales` que comparte con el PRP 14 (cifrado en reposo; lo crea el primero que se implemente).
- El logbook existente para registrar opcionalmente los check-ins como contactos.

---

## Comportamiento Esperado

### Flujo Principal

1. El responsable activa el modo emergencia (o el modo ejercicio) y la app muestra la pantalla simplificada con los paneles de formularios, cola, registro de red y estado de canales.
2. Abre una sesion de red: indica nombre, frecuencia o canal, modo, estacion de control y hora de inicio.
3. Registra check-ins (indicativo, nombre, lugar, estado, si trae trafico) y anota el trafico que pasa.
4. Para cada mensaje, elige un formulario, lo rellena (con ayuda de campos obligatorios y comprobaciones) y lo guarda: recibe un numero y queda en la cola.
5. La app envia por el canal disponible y muestra el estado de cada mensaje (pendiente, enviando, entregado, fallido) y la lista de canales con su estado.
6. Los mensajes recibidos (por fichero o por los canales conectados) se guardan, se marcan como no leidos y pueden responderse con otro formulario.
7. Al cerrar la sesion, exporta el registro de la red y los mensajes (para papel, para la organizacion o para otro programa) y, pasado el evento, purga los datos con confirmacion.

### Casos Limite

- Si ningun canal esta disponible: el mensaje queda pendiente y se ofrece sacarlo por fichero, impresion o lectura por voz.
- Si el mismo mensaje llega dos veces por canales distintos: se guarda uno solo.
- Si falta un campo obligatorio de un formulario: no se guarda como "listo para enviar", pero si como borrador.
- Si una definicion de formulario es invalida (campo desconocido, regla incorrecta): se rechaza al cargarla y se explica la linea y el motivo; las demas siguen funcionando.
- Si se cae la corriente o la app: al reabrir se recupera todo, borradores incluidos.
- Si el equipo es compartido en la red local (un tablet que usa el servicio de la estacion): solo accede quien tenga el PIN valido, y por defecto no hay acceso desde la red.
- Si el usuario purga datos por error: se pide confirmacion con el recuento y se ofrece exportar antes.
- Si el modo ejercicio esta activo y se intenta enviar por un canal real: se pide confirmacion expresa.

---

## Delta de Especificacion

> La spec viva `docs/specs/emergencias.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual de los puntos que se tocan (configuracion, copia de seguridad, avisos).

**Spec viva afectada:** `docs/specs/emergencias.md`

### AÑADIDO

#### Requisito: Formularios normalizados de emergencia
El sistema DEBE ofrecer formularios de fabrica con numeracion automatica: mensaje general (ICS-213), solicitud de recursos (ICS-213RR), registro de actividad (ICS-214), registro de comunicaciones (ICS-309), plan de radio (ICS-205), radiograma de trafico, bienestar y salud, evaluacion de danos y registro de check-in.

- **CUANDO** el usuario abre la lista de formularios **ENTONCES** ve los de fabrica con su descripcion y su fuente.
- **CUANDO** el usuario crea un mensaje desde un formulario **ENTONCES** recibe un numero de mensaje unico dentro del incidente (por defecto el de la sesion de red).
- **CUANDO** no hay formularios propios **ENTONCES** se muestran solo los de fabrica.

#### Requisito: Formularios definidos por datos
El sistema DEBE permitir anadir y adaptar formularios mediante definiciones de datos (campos, tipos, obligatoriedad, listas, validaciones, idiomas) que se validan al cargar y no pueden ejecutar codigo.

- **CUANDO** el usuario carga una definicion valida **ENTONCES** el formulario aparece disponible y se puede usar.
- **CUANDO** la definicion es invalida **ENTONCES** se rechaza con la linea y el motivo y no se altera ningun formulario existente.
- **CUANDO** el usuario adapta un formulario de fabrica **ENTONCES** se guarda como copia propia y el original no cambia.

#### Requisito: Rellenado con comprobaciones y borrador automatico
El sistema DEBE comprobar los campos obligatorios y los formatos al rellenar un formulario y guardar el borrador de forma automatica.

- **CUANDO** el usuario escribe en un formulario **ENTONCES** el borrador se guarda al menos cada 5 s.
- **CUANDO** falta un campo obligatorio **ENTONCES** el mensaje no puede marcarse listo para enviar y se indica cual falta.
- **CUANDO** la aplicacion se cierra de golpe **ENTONCES** al reabrir se recupera el borrador.

#### Requisito: Cola de mensajes con reenvio
El sistema DEBE guardar los mensajes listos para enviar en una cola con estado (borrador, pendiente, enviando, entregado, fallido, cancelado) y enviarlos por el canal disponible con reintentos de espera creciente y con tope.

- **CUANDO** hay mensajes pendientes y aparece un canal disponible **ENTONCES** se envian y pasan a "entregado" al confirmarse.
- **CUANDO** un canal falla **ENTONCES** el mensaje sigue pendiente y se reintenta con espera creciente.
- **CUANDO** un canal falla 5 veces seguidas **ENTONCES** se pausa ese canal y se avisa.
- **CUANDO** el usuario cancela un mensaje pendiente **ENTONCES** queda "cancelado" y no se envia.

#### Requisito: Canales de salida
El sistema DEBE ofrecer como canales de salida el fichero o memoria USB, la impresion y la lectura por voz, y los canales de APRS y Winlink cuando existan, mostrando el estado de cada uno.

- **CUANDO** el usuario elige el canal de fichero **ENTONCES** se genera un paquete con los mensajes seleccionados en un formato abierto.
- **CUANDO** el canal es manual (fichero, impresion o voz) **ENTONCES** el mensaje solo pasa a "entregado" cuando el operador lo confirma y queda marcado como confirmado por el operador.
- **CUANDO** el usuario elige la lectura por voz **ENTONCES** se muestra un texto para dictar con el alfabeto fonetico, el recuento de palabras y la hora.
- **CUANDO** el canal de Winlink o de APRS no esta disponible **ENTONCES** aparece como no disponible con una explicacion y no bloquea los demas.

#### Requisito: Recepcion sin duplicados
El sistema DEBE identificar cada mensaje por un identificador unico y no guardar dos veces el mismo, aunque llegue por canales distintos.

- **CUANDO** llega un mensaje con un identificador ya guardado **ENTONCES** no se duplica.
- **CUANDO** se importa dos veces el mismo paquete **ENTONCES** la segunda vez no crea mensajes nuevos.

#### Requisito: Registro de red
El sistema DEBE permitir abrir y cerrar sesiones de red con su nombre, frecuencia o canal, modo, estacion de control y horas, y registrar en ellas los check-ins y el trafico.

- **CUANDO** el usuario abre una sesion de red **ENTONCES** queda registrada con su hora de inicio.
- **CUANDO** el usuario registra un check-in **ENTONCES** se guardan indicativo, nombre, lugar, estado, si trae trafico y la hora.
- **CUANDO** el usuario cierra la sesion **ENTONCES** queda registrada la hora de fin y un resumen con el numero de estaciones y de mensajes.
- **CUANDO** el mismo indicativo se registra dos veces en la misma sesion **ENTONCES** se actualiza su registro y se conserva el historial de horas.

#### Requisito: Registro de comunicaciones derivado
El sistema DEBE generar el registro de comunicaciones (ICS-309) a partir de los mensajes y del trafico de la sesion.

- **CUANDO** el usuario pide el registro de comunicaciones de una sesion **ENTONCES** se genera con todos los mensajes y anotaciones en orden de hora.

#### Requisito: Check-ins como contactos del logbook
El sistema DEBE permitir, de forma opcional y desactivada por defecto, registrar los check-ins como contactos en el logbook.

- **CUANDO** la opcion esta activa y se registra un check-in **ENTONCES** se propone el contacto con su frecuencia, modo y hora para confirmar o descartar.
- **CUANDO** la opcion esta desactivada **ENTONCES** los check-ins no se guardan en el logbook.

#### Requisito: Modo emergencia
El sistema DEBE ofrecer un modo emergencia con pantalla simplificada, alto contraste, objetivos tactiles grandes, paneles fijos de formularios, cola, registro de red y estado de canales, y sin tareas secundarias en segundo plano.

- **CUANDO** el usuario activa el modo emergencia **ENTONCES** se muestra la pantalla simplificada con el tema de alto contraste.
- **CUANDO** el modo emergencia esta activo **ENTONCES** se suspenden el DX cluster, PSK Reporter, la sincronizacion con la web, el analisis de IA y la propagacion, y nunca la cola, el autoguardado ni los canales.
- **CUANDO** el modo emergencia esta activo **ENTONCES** se mantiene la pantalla encendida si el dispositivo lo permite y se suspenden las tareas secundarias.
- **CUANDO** el usuario desactiva el modo **ENTONCES** se restaura la configuracion previa.

#### Requisito: Modo ejercicio
El sistema DEBE ofrecer un modo ejercicio con datos marcados como ejercicio, separados de los reales y con confirmacion expresa para cualquier envio por un canal real.

- **CUANDO** el modo ejercicio esta activo **ENTONCES** todo lo creado lleva la marca de ejercicio en pantalla, en exportaciones y en impresion.
- **CUANDO** el usuario intenta enviar un mensaje de ejercicio por un canal real **ENTONCES** se pide confirmacion expresa.
- **CUANDO** el usuario purga el ejercicio **ENTONCES** se borran solo los datos de ejercicio.

#### Requisito: Acceso desde otros dispositivos de la red local
El sistema DEBE, de forma opcional y desactivada por defecto, permitir que otros dispositivos de la red local usen la aplicacion con un PIN por dispositivo, con caducidad.

- **CUANDO** el acceso desde la red local esta desactivado **ENTONCES** solo se acepta el propio equipo.
- **CUANDO** un dispositivo introduce el PIN valido **ENTONCES** accede hasta que el PIN caduque o se revoque, y solo a las rutas de emergencias.
- **CUANDO** un dispositivo autorizado por PIN pide una ruta que no es de emergencias (control del radio, PTT, configuracion, buzon de Winlink) **ENTONCES** se rechaza con 403 y se registra.
- **CUANDO** se crea un PIN **ENTONCES** tiene al menos 6 digitos, se muestra una sola vez y solo se guarda su huella con sal.
- **CUANDO** hay 5 intentos de PIN fallidos seguidos **ENTONCES** se bloquea ese origen durante un tiempo.

#### Requisito: Exportacion e importacion en formatos abiertos
El sistema DEBE exportar mensajes y registros de red a CSV, JSON y HTML imprimible, e importar los paquetes de mensajes y de registro de red que el propio sistema exporta.

- **CUANDO** el usuario exporta una sesion de red **ENTONCES** obtiene CSV, JSON y una version imprimible con la marca de ejercicio si la hay.
- **CUANDO** el usuario importa un paquete valido **ENTONCES** los datos aparecen sin duplicar.
- **CUANDO** el paquete es invalido o esta danado **ENTONCES** se explica el motivo y no se altera ningun dato.

#### Requisito: Proteccion y retencion de datos
El sistema DEBE ofrecer cifrar en reposo los mensajes y registros (activado por defecto), configurar cuanto tiempo se conservan, y purgar con confirmacion y recuento.

- **CUANDO** el cifrado esta activo **ENTONCES** el contenido no es legible en el fichero de base de datos.
- **CUANDO** vence la retencion configurada **ENTONCES** se avisa y se ofrece exportar y purgar; nada se borra sin confirmacion.
- **CUANDO** el usuario purga **ENTONCES** se muestra cuantos elementos se borraran antes de confirmar.

#### Requisito: Aviso de uso y avisos legales
El sistema DEBE mostrar de forma visible que no sustituye a los procedimientos oficiales y avisar de la normativa sobre datos personales y trafico de terceros antes del primer uso.

- **CUANDO** el usuario entra por primera vez en el modo emergencia **ENTONCES** debe aceptar el aviso.
- **CUANDO** el usuario exporta datos con informacion personal **ENTONCES** se muestra una advertencia.

#### Requisito: Inclusion en la copia de seguridad
El sistema DEBE incluir los datos de emergencia en la copia de seguridad de la aplicacion y avisar de que la clave de cifrado se guarda aparte.

- **CUANDO** el usuario hace una copia de seguridad **ENTONCES** se incluyen formularios propios, mensajes y registros.
- **CUANDO** la copia incluye datos cifrados **ENTONCES** se avisa de que sin la clave no podran leerse.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **No existe codigo de emergencias** en el repositorio ni se menciona en `CONTEXT.md`; es una funcion nueva. En el mapa (`ROADMAP.md`) figura como PRP 18, con dependencia parcial de Winlink (PRP 14).
- **Piezas reutilizables:** `ServicioConfiguracionJson`, `ServicioBackup`, los hubs de SignalR del Servicio, el patron de contexto SQLite con migraciones, `Infraestructura.Sqlite`, el servicio de alertas (`IServicioAlertas`, `ServicioAlertas`) y el logbook (`Qso`, `ConvertidorAdifQso`) para el registro opcional de check-ins.
- **Pieza del PRP 1 que ya existe:** `IAlmacenCredenciales` (verificado en `Dominio/Interfaces`).
- **Solapes con otros PRP:** el PRP 14 (Winlink) tambien cifra en reposo, encola mensajes con estados y deduplicacion, y modifica `ServicioBackup`; el PRP 16 (plataforma) propone un middleware de credencial local con permisos y tambien modifica `ServicioBackup`. Este PRP no duplica esos mecanismos: comparte `IProtectorDatosLocales` con el PRP 14, usa `IEncoladorCorreo` del PRP 14 para su canal de Winlink y, si el PRP 16 ya ofrece el middleware de credencial local, implementa el PIN de dispositivo como un tipo de credencial de ese middleware con permiso limitado a las rutas de emergencias.
- **Piezas de otros PRP, aun no existentes:** almacen de claves (PRP 1), temas de alto contraste (PRP 2), `IEnlaceTnc` y mensajes APRS (PRP 6), buzon y cola de Winlink (PRP 14), estacion compartida con roles (PRP 17). Este PRP define su propia abstraccion de canal para no depender de ellos.
- **Formularios publicos (conocimiento previo, no verificado en esta sesion):** los formularios ICS son documentos del gobierno de Estados Unidos y se consideran de dominio publico; el radiograma de trafico sigue la estructura del sistema de trafico de la ARRL (preambulo con numero, precedencia, estacion de origen, recuento de palabras, lugar, hora y fecha). Antes de incluir cada formulario de fabrica, la Fase 1 comprueba su fuente y su licencia y la anota; si alguno no es seguro, se sustituye por una estructura de campos propia y generica.
- **Navegador (conocimiento previo, no verificado):** la API de bloqueo de pantalla (Wake Lock) existe en navegadores modernos y requiere contexto seguro (HTTPS o localhost); el acceso desde otro dispositivo por HTTP en la red local puede no disponer de ella. Se trata como mejora opcional con degradacion.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Alcance independiente | Todo salvo los canales de Winlink y APRS, que entran como adaptadores cuando existan |
| Formularios | Definiciones en JSON validadas con un esquema, mostradas con Razor y vanilla JS; sin scripts en las definiciones |
| Datos | Nuevo contexto de base de datos **solo SQLite** (`ContextoEmergencias`), separado del compartido y del de Winlink, para que sea independiente y no llegue a la web ni a Postgres (ADR-007) |
| Canales | Abstraccion `ICanalDeEnvio` (identificador, disponibilidad, tipo Automatico o Manual, enviar, confirmar); canales iniciales (manuales): paquete de fichero, impresion, lectura por voz; adaptadores automaticos de APRS y Winlink despues. La cola reenvia sola solo por canales automaticos; en los manuales el mensaje pasa a "Entregado" cuando el operador confirma (queda registrado como confirmado por el operador). Los tests usan un canal automatico de prueba en memoria |
| Numeracion | El numero legible es un contador por incidente y sentido (columna `Incidente`, por defecto el nombre de la sesion de red; sin sesion se usa "General"), asignado en una transaccion; indice unico (Incidente, Direccion, Numero) |
| Acceso desde la red | Desactivado por defecto; PIN de 6 digitos como minimo generado por la app, por dispositivo y con caducidad (por defecto 12 h); huella con PBKDF2 (`Rfc2898DeriveBytes`, nativo de .NET) con sal por dispositivo y coste alto, comparada en tiempo constante; limite de intentos y bloqueo (5 fallos, 5 min). El acceso por PIN solo abre una lista cerrada de rutas de emergencias (formularios, cola, registro de red, canales, estado); nunca control del radio, PTT, configuracion, buzon de Winlink ni nada de otros modulos; solo HTTP local salvo que el usuario configure HTTPS |
| Modo emergencia: tareas secundarias | Se suspenden DX cluster, PSK Reporter, sincronizacion con la web, analisis de IA y propagacion; nunca la cola, el autoguardado de borradores ni los canales |
| Retencion | Por defecto aviso a los 90 dias del cierre del incidente (solo aviso, nunca borrado automatico); ajustable |
| Cifrado en reposo | Contenido con Data Protection de .NET, activado por defecto; metadatos minimos en claro para listar y ordenar |
| Identificadores | GUID por mensaje (deduplicacion) y numero de mensaje legible por sesion o incidente (para los formularios) |
| UI | Servicio web local (Razor + vanilla JS) como principal; el modo emergencia es una vista y un tema; panel en Escritorio despues |
| Exportacion | CSV, JSON y HTML imprimible con hoja de estilos de impresion (sin librerias de PDF) |
| Ejercicio | Marca de ejercicio como columna en todas las tablas, no una base de datos aparte |

### Arquitectura Afectada

- **Capa Dominio:** `DefinicionFormulario`, `CampoFormulario`, `MensajeEmergencia`, `EstadoMensajeEmergencia`, `SesionRed`, `CheckInRed`, `EntradaTrafico`, `CanalEnvio` y la interfaz `ICanalDeEnvio`; `IRepositorioEmergencias`.
- **Capa Aplicacion:** `ValidadorDefinicionesFormulario`, `ServicioFormularios` (numeracion, validacion, borrador), `ColaMensajes` (reintentos, circuit breaker, deduplicacion), `ServicioRedEmergencia` (sesiones, check-ins, trafico, derivacion de ICS-309), `GeneradorLecturaVoz` (alfabeto fonetico y recuento de palabras), `ServicioModoEjercicio`, `ServicioRetencion`.
- **Capa Infraestructura:** `CanalPaqueteFichero`, `CanalImpresion`, `CanalLecturaVoz`, `ExportadorCsv`, `ExportadorJson`, `ExportadorHtmlImprimible`, `ImportadorPaquete`, `CifradorEmergencias`, `RepositorioEmergencias`, `GestorPinDispositivos`.
- **Infraestructura.Sqlite:** `ContextoEmergencias` con su carpeta de migraciones y migracion revisada (Art. 15).
- **Servicio:** controlador API y vistas Razor (formularios, cola, registro de red, canales, modo emergencia, ajustes), hub de estado de cola y canales, tarea en segundo plano de reenvio, middleware de acceso por PIN para la red local.
- **Escritorio:** panel del modo emergencia (fase posterior).
- **Web publica:** sin cambios.

### Modelo de Datos

Nuevo contexto `ContextoEmergencias` (solo SQLite). `SCHEMA.md` documenta hoy dos contextos; se anade este (y el de Winlink, si se archiva antes) sin colision de nombres con `Qsos`, `Activaciones`, `usuarios`, `hilos_foro`, `respuestas_foro`, `claves_api`. PascalCase como las tablas SQLite existentes; fechas como texto ISO "O"; sin `ToTable(...)` fijo salvo necesidad (ADR-008).

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| FormulariosEmergencia | Id | guid, PK | Identificador |
| FormulariosEmergencia | Codigo | texto, indice unico | Codigo del formulario (por ejemplo ICS-213) |
| FormulariosEmergencia | Definicion | texto (JSON) | Definicion validada |
| FormulariosEmergencia | DeFabrica | bool | Si viene de fabrica |
| FormulariosEmergencia | Fuente | texto | Origen y licencia |
| SesionesRed | Id | guid, PK | Identificador |
| SesionesRed | Nombre, Canal, Modo, EstacionControl | texto | Datos de la red |
| SesionesRed | Incidente | texto | Incidente al que pertenece la sesion (numeracion compartida entre sesiones del mismo incidente) |
| SesionesRed | Inicio, Fin | texto ISO "O", Fin nulo | Horas |
| SesionesRed | Ejercicio | bool | Marca de ejercicio |
| CheckInsRed | Id | guid, PK | Identificador |
| CheckInsRed | SesionId | guid, FK a SesionesRed (cascada) | Sesion |
| CheckInsRed | Indicativo | texto | Estacion |
| CheckInsRed | Nombre, Lugar, Estado | texto | Datos y estado (OK, en espera, prioridad, otro) |
| CheckInsRed | TraeTrafico | bool | Si trae trafico |
| CheckInsRed | Hora | texto ISO "O" | Hora del registro |
| CheckInsRed | (SesionId, Indicativo) | indice unico | Un registro por estacion y sesion |
| EntradasTrafico | Id, SesionId, Hora, Descripcion, MensajeId (nulo) | varios | Anotaciones de trafico |
| MensajesEmergencia | Id | guid, PK | Identificador unico (deduplicacion) |
| MensajesEmergencia | Incidente | texto | Incidente al que pertenece la numeracion (por defecto "General") |
| MensajesEmergencia | Numero | texto | Numero legible dentro del incidente y sentido; indice unico (Incidente, Direccion, Numero) |
| MensajesEmergencia | SesionId | guid, FK nula | Sesion |
| MensajesEmergencia | FormularioCodigo | texto | Formulario usado |
| MensajesEmergencia | Contenido | blob | Campos rellenados (cifrado por defecto) |
| MensajesEmergencia | Cifrado | bool | Si el contenido esta cifrado |
| MensajesEmergencia | Estado | texto, CHECK (Borrador, Pendiente, Enviando, Entregado, Fallido, Cancelado, Recibido) | Estado |
| MensajesEmergencia | Direccion | texto, CHECK (Saliente, Entrante) | Sentido |
| MensajesEmergencia | Ejercicio | bool | Marca de ejercicio |
| MensajesEmergencia | Creado, Actualizado | texto ISO "O" | Fechas |
| EntregasMensaje | Id, MensajeId (FK), Canal, Estado, Intentos, FechaIntento, Motivo | varios | Historial por canal |
| DispositivosAutorizados | Id, Nombre, HuellaPin, Sal, Iteraciones, Caduca, Revocado | varios | Dispositivos con acceso por PIN (huella PBKDF2 con sal por dispositivo, nunca el PIN) |

La configuracion (canales activos, retencion, modo, preferencias) va a JSON local; las claves de cifrado, al almacen del PRP 1.

### Integraciones

- Ninguna externa obligatoria: todo es local.
- Canales opcionales: Winlink (PRP 14, a traves de la cola del buzon) y APRS por radio (PRP 6, mensajes cortos o resumen de 67 caracteres, a verificar en la Fase 6).
- Logbook existente para el registro opcional de check-ins.
- Data Protection de .NET (paquete oficial; a verificar con Art. 22). Sin otros paquetes nuevos (el HTML imprimible no necesita librerias).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Formulario, mensaje o definicion invalidos | 400 | Campo o linea y motivo |
| No autenticado / PIN invalido o caducado | 401 | "PIN no valido o caducado" |
| Acceso no permitido desde la red | 403 | "Acceso desde la red desactivado" |
| Mensaje, sesion o formulario no encontrado | 404 | "No encontrado" |
| Conflicto (indicativo ya registrado, sesion ya abierta) | 409 | Detalle |
| Paquete de importacion demasiado grande | 413 | Tamano maximo |
| Canal no disponible (sin pasarela, sin TNC) | 503 | Causa y accion recomendada |
| Demasiados intentos de PIN | 429 | "Espere antes de volver a intentarlo" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin contenidos |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea o amplia al archivar; secciones Modulos, Integraciones e Invariantes).

- **AÑADIDO:** `ContextoEmergencias` (solo SQLite), `ICanalDeEnvio` y sus canales iniciales, `ColaMensajes`, `ServicioFormularios`, `ValidadorDefinicionesFormulario`, `ServicioRedEmergencia`, `CifradorEmergencias` (sobre `IProtectorDatosLocales`), `GestorPinDispositivos` y su middleware, exportadores e importador; ADR de emergencias (formularios como datos, contexto solo SQLite, canales intercambiables y acceso por PIN a la red local con lista cerrada de rutas; numero = siguiente libre de `docs/adr` al archivar, porque ADR-012 a ADR-017 estan reclamados por varios PRP).
- **MODIFICADO:** `ServicioBackup` (incluye los datos de emergencia y avisa de la clave; por el punto de extension comun con los PRP 14 y 16, sin quitar metodos); el middleware de acceso del Servicio gana el modo "PIN para la red local" opcional, restringido a una lista cerrada de rutas (hoy el Servicio se usa en local; si el PRP 16 aporta su middleware de credencial local, el PIN es un tipo de credencial suyo y no un segundo middleware).
- **ELIMINADO:** nada.

Comprobacion de invariantes: la Web publica no recibe datos de emergencia (ADR-007); el Dominio no depende de infraestructura; sin SQL concatenado; ningun contenido ni PIN en registros; el acceso desde la red local esta desactivado por defecto. Se revisa con `/project:seguridad` al terminar la Fase 4 (acceso por PIN) y la Fase 5.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/emergencias.md` con el comportamiento actual de los puntos que se tocan (copia de seguridad, configuracion JSON, acceso del Servicio); tests de caracterizacion de `ServicioBackup` y del acceso del Servicio, que pasan antes de cambiar nada.

### Fase 1: Motor de formularios
**Objetivo:** Definir, validar y rellenar formularios.
**Entregable:** `DefinicionFormulario` y `ValidadorDefinicionesFormulario` (con esquema y casos invalidos), visualizacion Razor y vanilla JS, rellenado con validacion y borrador automatico, formularios de fabrica con su fuente y licencia comprobadas, i18n de etiquetas, estados vacio, carga y error (Art. 12).
**Depende de:** Fase 0

### Fase 2: Mensajes y cola
**Objetivo:** Guardar, numerar y reenviar sin perder nada.
**Entregable:** `ContextoEmergencias` con migracion revisada y `SCHEMA.md`, repositorio, `CifradorEmergencias`, numeracion por incidente, `ColaMensajes` (estados, reintentos, circuit breaker, deduplicacion, reenvio solo por canales automaticos), `ICanalDeEnvio` con los canales manuales de fichero, impresion y lectura por voz (confirmacion del operador) y un canal automatico de prueba para los tests, importador de paquetes.
**Depende de:** Fase 1

### Fase 3: Registro de red
**Objetivo:** Llevar la red de emergencia.
**Entregable:** `ServicioRedEmergencia` (sesiones, check-ins, trafico), derivacion de ICS-309, registro opcional de check-ins como contactos, estadisticas de la sesion, exportadores CSV, JSON y HTML imprimible.
**Depende de:** Fase 2

### Fase 4: Modo emergencia y acceso desde la red
**Objetivo:** Que se pueda usar bajo presion y desde un tablet.
**Entregable:** vista y tema del modo emergencia (alto contraste, objetivos grandes, paneles fijos, suspension de tareas secundarias, bloqueo de pantalla con degradacion), modo ejercicio con marcas, acceso por PIN para la red local con huella PBKDF2 con sal, caducidad, bloqueo por intentos y lista cerrada de rutas (con pruebas de que control del radio, PTT, configuracion y buzon de Winlink devuelven 403). `/project:seguridad` al cierre.
**Depende de:** Fase 3

### Fase 5: Datos protegidos y copia de seguridad
**Objetivo:** Proteger y conservar.
**Entregable:** cifrado en reposo y retencion con purga con confirmacion y recuento, inclusion en `ServicioBackup` con aviso de la clave, avisos legales y de uso. `/project:seguridad` al cierre.
**Depende de:** Fase 4

### Fase 6: Canales conectados
**Objetivo:** Enviar por Winlink y APRS cuando existan.
**Entregable:** adaptadores `CanalWinlink` (deja el mensaje en la cola del buzon del PRP 14 mediante `IEncoladorCorreo` y refleja su estado) y `CanalAprs` (resumen corto por el enlace del PRP 6); si el PRP correspondiente no esta, el canal aparece como "no disponible" con su explicacion y esta fase queda anotada en `PENDIENTES.md`.
**Depende de:** Fase 2 y de los PRP 14 y 6 para cada adaptador

### Fase 7: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de emergencias (siguiente numero libre), `docs/specs/emergencias.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md, `PENDIENTES.md` con las pruebas reales (simulacro con tablet y red local, impresion, usuarios de una organizacion, tiempos de rellenado de ICS-213 con 5 personas).
**Depende de:** Fases 5 y 6

---

## Pre-Mortem

1. **Riesgo tecnico:** una definicion de formulario maliciosa o mal formada rompe la pantalla o inyecta contenido; o el acceso por PIN desde la red local permite entrar a quien no debe.
2. **Riesgo funcional:** en una emergencia real el usuario no encuentra el formulario o la cola lo confunde (mensaje "enviado" que no llego), o el formulario de fabrica no coincide con el que exige su organizacion.
3. **Riesgo operativo:** se pierden datos (corte de corriente, clave de cifrado perdida) o se conservan datos personales mas tiempo del debido; o un ejercicio se envia como si fuera real.

**Mitigaciones:**
- Riesgo 1: las definiciones son datos con esquema y lista cerrada de tipos de campo, sin scripts; todo se codifica al mostrarlo; pruebas con definiciones hostiles; acceso desde la red desactivado por defecto, PIN con huella (nunca en claro), caducidad, limite de intentos y bloqueo, y aviso del riesgo de HTTP en red local.
- Riesgo 2: el modo emergencia fija los paneles esenciales y el estado de cada mensaje solo pasa a "entregado" con confirmacion del canal; el estado de cada canal es visible; los formularios se pueden adaptar y cargar los de la organizacion; pruebas con usuarios en el simulacro (anotadas en `PENDIENTES.md`).
- Riesgo 3: guardado inmediato y borrador automatico, base de datos con escrituras confirmadas, copia de seguridad que avisa de la clave; retencion configurable, purga solo con confirmacion y recuento; marca de ejercicio en pantalla y exportaciones, y confirmacion expresa para cualquier envio de ejercicio por un canal real.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Lectura por voz con alfabeto fonetico, recuento de palabras y hora (incorporado).
- Formularios adaptables y cargables sin tocar el programa (incorporado).
- Estadisticas de la sesion de red (estaciones, mensajes, duracion) (incorporado).
- Plantillas de mensaje frecuentes dentro de cada formulario.
- Busqueda y filtros de mensajes y check-ins por estado, estacion y hora.
- Atajos de teclado para registrar un check-in y abrir un formulario.

### Ronda 2 — Lo que se escapa a otros
- Acceso desde un tablet de la red local con PIN (incorporado).
- Check-ins como contactos del logbook, de forma opcional (incorporado).
- Formularios en varios idiomas dentro de una misma definicion (incorporado en el motor).
- Importar formularios de Winlink Express y de otras organizaciones.
- Mapa de la red con la posicion de las estaciones y de los recursos (se coordina con los objetos de APRS).
- Lista de comprobacion de activacion de la estacion de emergencia (baterias, antenas, frecuencias, contactos).
- Mensajes con prioridad y reglas de reenvio por prioridad.

### Ronda 3 — Lo que nadie ha pensado
- Modo ejercicio con datos marcados y confirmacion para envios reales (incorporado).
- Cifrado en reposo, retencion y purga con confirmacion (incorporado).
- Aviso visible de que no sustituye a los procedimientos oficiales y avisos por pais (incorporado).
- Bloqueo de pantalla con degradacion y suspension de tareas secundarias (incorporado).
- Guion de simulacro con eventos programados que se van lanzando solos.
- Informe posterior al evento (que paso, cuando, quien) generado automaticamente.
- Perfil de bajo consumo para operar con bateria y paneles solares.

**Se incorporan al alcance:** lectura por voz, formularios adaptables y en varios idiomas, estadisticas de sesion, acceso por tablet con PIN, check-ins como contactos, modo ejercicio, cifrado, retencion y purga, avisos de uso y legales, bloqueo de pantalla (cada uno con su escenario en el Delta y su fase). **Pasan a PRP futuro (mapa):** plantillas dentro de formularios, busqueda y atajos (mejora de UI del propio modulo, anotada en `DEUDA.md`), importar formularios de Winlink Express y de otras organizaciones (PRP de emergencias fase 2, con el PRP 14), mapa de la red (PRP de packet fase 2 y PRP 20), lista de comprobacion y prioridades (PRP de emergencias fase 2), guion de simulacro e informe posterior (PRP 19 modo demo), perfil de bajo consumo (PRP 16 plataforma).

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios (validador de definiciones, cola, deduplicacion, cifrado, fonetico, retencion, PIN) e integracion (API y repositorio con SQLite); `[Trait("Category", "Integration")]`; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/emergencias.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI del Servicio; `ContextoEmergencias` registrado solo donde corresponde (nunca en la Web); migracion aplicada; `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` ejecutado tras las Fases 4 y 5; 0 contenidos y 0 PIN en registros; definiciones hostiles probadas; acceso desde la red desactivado por defecto.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de emergencias, `PENDIENTES.md` con las pruebas reales.
- **Consistencia de nombrado** entre capas (Art. 23), i18n (Art. 1), temas y accesibilidad (Regla 2), estados vacio, carga y error (Art. 12), degradacion elegante (Art. 19).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- Las funciones del navegador para mantener la pantalla encendida requieren contexto seguro: desde otro dispositivo por HTTP pueden no estar.

### Anti-Patrones Descubiertos
- Marcar un mensaje como enviado sin confirmacion del canal.

### Soluciones Utiles
- Gotcha de construccion: SQLite no crea la carpeta del fichero; `InicializadorEmergencias` la crea (privada) antes de `Migrate()` (el test de integracion lo detecto).
- Para probar el acceso desde la red sin red: un `IStartupFilter` de pruebas fija `Connection.RemoteIpAddress` desde una cabecera; el `Host` de la peticion se cambia a la IP para comprobar que la proteccion local solo se salta tras validar el PIN.
- Los delegados de FluentAssertions (`Func<Task>`) se ejecutan al hacer la asercion: si entre medias cambia el estado, falla por otro motivo; hay que esperar el `ThrowAsync` justo despues de definirlo.
- El analizador de definiciones recorre el JSON a mano (`JsonDocument`) en vez de deserializar: los mensajes de `JsonException` dependen de la cultura y no dan la linea de los errores semanticos.
- Decisiones que se apartan del PRP (en ADR-023): nombre, lugar y notas del check-in van en una columna cifrada; el PIN lo resuelve este modulo (no existe aun el middleware de credencial local del PRP 16); `ValidadorDefinicionesFormulario` esta en Aplicacion y lo usa Infraestructura.
