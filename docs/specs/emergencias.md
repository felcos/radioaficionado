# Especificacion: Emergencias (EmComm): formularios, mensajes sin conexion con cola y reenvio, registro de red y exportacion abierta

> **Spec viva del PRP `prp-emergencias`.** Describe el comportamiento ACTUAL del modulo de emergencias: formularios definidos por datos, mensajes con cola y reenvio, canales de salida, registro de red, modo emergencia y ejercicio, acceso desde la red local con PIN, exportacion e importacion, proteccion y retencion de datos, y copia de seguridad. Se actualiza al archivar un PRP con delta de emergencias. La herramienta NO sustituye a los procedimientos oficiales ni a los avisos de proteccion civil.

**Area:** Emergencias (EmComm): formularios, cola de mensajes, canales, registro de red, modos, acceso por PIN, intercambio y retencion
**Ultima actualizacion:** 2026-11-27 (puesta al dia: endurecimiento de acceso y de la cola tras la auditoria 2026-11; antes 2026-11-26, PRP prp-emergencias, fases 0 a 6)

---

# PARTE 1 — LINEA BASE (Fase 0): lo que ya existia y que este modulo toca

## Requisito: Copia de seguridad con fuentes opcionales

El sistema DEBE conservar el comportamiento de `ServicioBackup` (copia de la carpeta de datos) y admitir fuentes adicionales opt-in por `IFuenteBackup` sin cambiar el comportamiento original (punto de extension creado por el modulo de Winlink; pruebas de caracterizacion en `ServicioBackupFuentesTests`).

### Escenario: Sin fuentes
- **CUANDO** no hay fuentes registradas **ENTONCES** la copia contiene solo lo de siempre

### Escenario: Fuente que falla
- **CUANDO** una fuente lanza una excepcion **ENTONCES** la copia principal sigue siendo correcta y el mensaje indica el error de esa fuente

## Requisito: Proteccion local del Servicio

El sistema DEBE rechazar con 403 toda peticion cuyo `Host` no sea localhost, 127.0.0.1 o [::1] (o este en `Seguridad:HostsPermitidos`) y todo `Origin` que no coincida con el host (pruebas de caracterizacion en `ProteccionLocalMiddlewareTests`).

### Escenario: Host ajeno
- **CUANDO** llega una peticion con un `Host` que no es local y no la valido el middleware de emergencias **ENTONCES** responde 403

## Requisito: Configuracion local en JSON

El sistema DEBE guardar sus ajustes locales en ficheros JSON con escritura atomica, sin contrasenas ni claves.

### Escenario: Fichero danado
- **CUANDO** el fichero de ajustes de emergencias esta danado **ENTONCES** se conserva una copia `.danado` y se vuelve a los valores por defecto (todo lo que transmite, desactivado)

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Formularios normalizados de emergencia

El sistema DEBE ofrecer formularios de fabrica con su descripcion y su fuente: mensaje general (ICS-213), solicitud de recursos (ICS-213RR), registro de actividad (ICS-214), registro de comunicaciones (ICS-309), plan de radio (ICS-205), radiograma de trafico, bienestar y salud, evaluacion de danos y registro de check-in.

### Escenario: Lista de formularios
- **CUANDO** el usuario abre la lista **ENTONCES** ve los 9 de fabrica con su titulo y descripcion en el idioma activo (es o en) y su fuente (los ICS se asumen de dominio publico, sin verificar; el radiograma sigue la estructura de la ARRL; el resto es estructura propia)

### Escenario: Numero de mensaje
- **CUANDO** el usuario crea un mensaje **ENTONCES** recibe un numero correlativo unico por incidente y sentido (el incidente es el de la sesion de red abierta o `General`), asignado en una transaccion; dos guardados simultaneos nunca repiten numero

### Escenario: Formularios de fabrica inmutables
- **CUANDO** el usuario intenta borrar o sustituir uno de fabrica **ENTONCES** no se permite; se puede adaptar como copia propia (`ICS-213-P`) y el original no cambia

## Requisito: Formularios definidos por datos

El sistema DEBE permitir cargar y adaptar formularios con definiciones JSON (campos, tipos de una lista cerrada, obligatoriedad, listas, longitudes y rangos, textos por idioma) que se validan al cargar y no pueden ejecutar nada.

### Escenario: Definicion valida
- **CUANDO** el usuario carga una definicion valida **ENTONCES** el formulario aparece y se puede usar

### Escenario: Definicion invalida
- **CUANDO** la definicion tiene una propiedad desconocida, un tipo inventado, ids duplicados, un rango incoherente, demasiados campos (200) o demasiado tamano (256 KB) **ENTONCES** se rechaza con 400, la linea, el campo, un codigo y el motivo, y no se altera ningun formulario existente

### Escenario: Codigo de un formulario de fabrica
- **CUANDO** la definicion cargada usa el codigo de uno de fabrica **ENTONCES** se guarda como copia propia con otro codigo y el original no cambia

### Escenario: Texto hostil
- **CUANDO** una etiqueta contiene HTML o script **ENTONCES** se acepta como dato y la pantalla la pinta siempre con `textContent`

## Requisito: Rellenado con comprobaciones y borrador automatico

El sistema DEBE comprobar los campos obligatorios y los formatos (numero y rango, fecha, hora, fecha y hora, opcion, casilla, indicativo, telefono, longitud) y guardar el borrador de forma automatica.

### Escenario: Autoguardado
- **CUANDO** el usuario escribe **ENTONCES** el borrador se guarda solo cada 5 s (configurable de 1 a 60) y al ocultar la pagina

### Escenario: Campo obligatorio
- **CUANDO** falta un campo obligatorio **ENTONCES** el mensaje no puede marcarse listo para enviar (400 con los campos que faltan) pero se guarda como borrador

### Escenario: Cierre brusco
- **CUANDO** la aplicacion se cierra de golpe **ENTONCES** al reabrir se recupera todo (base de datos en modo WAL con sincronizacion completa)

## Requisito: Cola de mensajes con reenvio

El sistema DEBE guardar los mensajes listos en una cola con estado (borrador, pendiente, enviando, entregado, fallido, cancelado, recibido) y enviarlos SOLO por canales automaticos activados y disponibles, con reintentos de espera creciente (5 s por 2 elevado al intento, tope 300 s), tope de fallos y pausa del canal.

### Escenario: Sin canal
- **CUANDO** no hay ningun canal automatico disponible **ENTONCES** el mensaje queda pendiente y no se pierde

### Escenario: Canal disponible
- **CUANDO** aparece un canal automatico disponible **ENTONCES** la siguiente pasada de la cola (cada 5 s) lo envia y pasa a "enviando"; solo pasa a "entregado" cuando el canal lo confirma

### Escenario: Fallo del canal
- **CUANDO** un canal falla **ENTONCES** el mensaje sigue pendiente, se registra el fallo (sin contenido) y se reintenta tras la espera creciente

### Escenario: Pausa del canal
- **CUANDO** un canal falla 5 veces seguidas **ENTONCES** se pausa, se avisa por el hub y no se usa hasta que el usuario lo reanude

### Escenario: Tope de reintentos
- **CUANDO** un mensaje acumula 10 fallos **ENTONCES** pasa a "fallido" y el usuario puede reintentarlo (los fallos anteriores dejan de contar)

### Escenario: Cancelar
- **CUANDO** el usuario cancela un mensaje pendiente **ENTONCES** queda "cancelado" y no se envia

### Escenario: Un envio por identificador
- **CUANDO** un mensaje esta enviando o entregado por un canal **ENTONCES** la cola no lo vuelve a enviar por ese canal

### Escenario: Arranque tras un cierre brusco
- **CUANDO** al arrancar hay mensajes "enviando" sin referencia de canal **ENTONCES** vuelven a pendiente

## Requisito: Canales de salida

El sistema DEBE ofrecer como canales manuales el fichero o memoria USB (paquete JSON), la impresion (hoja HTML) y la lectura por voz, y como automaticos Winlink y APRS por radio (desactivados por defecto), mostrando el estado y la causa de cada uno.

### Escenario: Canal manual
- **CUANDO** el usuario prepara la salida de un canal manual **ENTONCES** se genera el fichero, la hoja o el texto, el mensaje sigue pendiente y solo pasa a "entregado" cuando el operador lo confirma (queda marcado como confirmado por el operador)

### Escenario: Lectura por voz
- **CUANDO** el usuario elige la lectura por voz **ENTONCES** se muestra un texto para dictar con el alfabeto fonetico, el recuento de palabras y la hora UTC (y la marca de ejercicio si la hay)

### Escenario: Winlink
- **CUANDO** el canal de Winlink esta activo y hay destinatarios **ENTONCES** el mensaje se deja en la cola del buzon de Winlink con un sobre que lleva su identificador unico; su estado se refleja (en cola es en curso, enviado es entregado, error es fallido); la sesion de Winlink la inicia el usuario

### Escenario: APRS
- **CUANDO** el canal de APRS esta activo con destinatario, el TNC conectado y la transmision de packet activada con el aviso legal aceptado **ENTONCES** se envia un resumen de 67 caracteres como maximo por el controlador de transmision y el coordinador de PTT, y la entrega se confirma con el acuse del destinatario; los formularios de bienestar no llevan contenido por el aire

### Escenario: Canal no disponible
- **CUANDO** un canal no esta disponible **ENTONCES** aparece con su causa y la accion recomendada y no bloquea a los demas

## Requisito: Recepcion sin duplicados

El sistema DEBE identificar cada mensaje por un identificador unico y no guardar dos veces el mismo.

### Escenario: Identificador repetido
- **CUANDO** llega un mensaje con un identificador ya guardado, por el mismo canal o por otro **ENTONCES** no se duplica

### Escenario: Paquete repetido
- **CUANDO** se importa dos veces el mismo paquete **ENTONCES** la segunda vez no crea mensajes ni registros nuevos

### Escenario: Recepcion por Winlink
- **CUANDO** el canal de Winlink esta activo **ENTONCES** la app revisa la entrada del buzon, reconoce los correos con el sobre de emergencias y los guarda como recibidos y no leidos

## Requisito: Registro de red

El sistema DEBE permitir abrir y cerrar sesiones de red (nombre, frecuencia o canal, modo, estacion de control, incidente) con check-ins y anotaciones de trafico.

### Escenario: Abrir
- **CUANDO** el usuario abre una sesion **ENTONCES** queda registrada con su hora de inicio; solo puede haber una abierta (real) y otra de ejercicio

### Escenario: Check-in
- **CUANDO** el usuario registra un check-in **ENTONCES** se guardan indicativo, nombre, lugar, estado, si trae trafico, notas y la hora

### Escenario: Mismo indicativo
- **CUANDO** el mismo indicativo se registra dos veces en la sesion **ENTONCES** se actualiza su registro y se conserva el historial de horas

### Escenario: Cerrar
- **CUANDO** el usuario cierra la sesion **ENTONCES** queda la hora de fin y un resumen con estaciones, mensajes salientes y entrantes, entregados, anotaciones y duracion

### Escenario: Registro de comunicaciones
- **CUANDO** el usuario pide el ICS-309 de una sesion **ENTONCES** se genera con los mensajes, check-ins y anotaciones en orden de hora

### Escenario: Logbook opcional
- **CUANDO** la opcion de logbook (desactivada por defecto) esta activa y se registra un check-in de una sesion real **ENTONCES** se propone el contacto con su frecuencia, modo y hora para confirmar o descartar; si esta desactivada, no se propone nada

## Requisito: Modo emergencia

El sistema DEBE ofrecer un modo emergencia con pantalla simplificada, tema de alto contraste (oscuro o claro), objetivos tactiles grandes, aviso de uso aceptado antes del primer uso, pantalla encendida si el navegador lo permite y tareas secundarias suspendidas.

### Escenario: Activar
- **CUANDO** el usuario activa el modo **ENTONCES** (tras aceptar el aviso) se aplica el tema de alto contraste, se oculta la navegacion y se suspenden el cliente de DX cluster, el relay con la web y la automatizacion de confirmaciones en linea; PSK Reporter, la IA y la propagacion no tienen bucle de fondo que parar

### Escenario: Lo que nunca se suspende
- **CUANDO** el modo esta activo **ENTONCES** la cola, el autoguardado y los canales siguen funcionando

### Escenario: Desactivar
- **CUANDO** el usuario desactiva el modo **ENTONCES** se restauran el tema previo y las tareas suspendidas

### Escenario: Sin Wake Lock
- **CUANDO** el navegador no permite mantener la pantalla encendida (sin contexto seguro) **ENTONCES** se avisa y el modo funciona igual

## Requisito: Modo ejercicio

El sistema DEBE marcar como ejercicio todo lo que se crea mientras esta activo y no enviarlo por un canal real sin confirmacion expresa.

### Escenario: Marca
- **CUANDO** el modo ejercicio esta activo **ENTONCES** mensajes y sesiones llevan la marca de ejercicio en pantalla, texto, exportaciones e impresion

### Escenario: Canal real
- **CUANDO** un mensaje de ejercicio podria salir por un canal real **ENTONCES** la cola no lo envia hasta que el operador confirma de forma expresa ese mensaje y ese canal

### Escenario: Purga
- **CUANDO** el usuario purga el ejercicio **ENTONCES** se borran solo los datos de ejercicio

## Requisito: Acceso desde otros dispositivos de la red local

El sistema DEBE permitir, de forma opcional y desactivada por defecto, que otros dispositivos de la red local usen la aplicacion con un PIN por dispositivo y con caducidad, restringido a una lista cerrada de rutas de emergencias.

### Escenario: Desactivado
- **CUANDO** el acceso desde la red esta desactivado **ENTONCES** las rutas de emergencias responden 403 «Acceso desde la red desactivado» desde otro dispositivo y solo se acepta el propio equipo

### Escenario: PIN valido
- **CUANDO** un dispositivo introduce el PIN valido **ENTONCES** recibe una sesion (cookie HttpOnly y SameSite estricta) y accede a la pagina, API, hub y estaticos de solo lectura de emergencias hasta que caduque o se revoque

### Escenario: Rutas ajenas
- **CUANDO** un dispositivo autorizado por PIN, o sin PIN, pide una ruta que no es de emergencias (control del radio, PTT, configuracion, buzon de Winlink, resto de pantallas) **ENTONCES** responde 403 y se registra

### Escenario: Administracion
- **CUANDO** un dispositivo autorizado por PIN pide ajustes, dispositivos, modos, purga, claves, importar o cargar formularios **ENTONCES** responde 403 `solo_local`

### Escenario: Creacion del PIN
- **CUANDO** se crea un dispositivo **ENTONCES** la app genera un PIN de 6 a 12 digitos, se muestra una sola vez y solo se guarda su huella PBKDF2-SHA256 (600000 iteraciones) con sal propia; el PIN no se puede recuperar de la base de datos

### Escenario: Intentos
- **CUANDO** hay 5 intentos de PIN fallidos seguidos desde un origen **ENTONCES** se bloquea ese origen 5 minutos y responde 429 con `Retry-After`

### Escenario: Sin PIN
- **CUANDO** el acceso esta activado y no hay sesion **ENTONCES** la API responde 401 «PIN no valido o caducado» y la pagina muestra el formulario del PIN (sin el token local de aprobacion de perfiles)

## Requisito: Exportacion e importacion en formatos abiertos

El sistema DEBE exportar una sesion a JSON (reimportable), CSV (mensajes y registro de la red) y HTML imprimible, e importar el JSON que exporta.

### Escenario: Exportar
- **CUANDO** el usuario exporta **ENTONCES** obtiene el fichero (con la marca de ejercicio si la hay) tras ver la advertencia de datos personales y de que no va cifrado

### Escenario: Importar
- **CUANDO** el usuario importa un paquete valido **ENTONCES** los datos aparecen sin duplicar; los mensajes que estaban pendientes en origen entran como borrador (importar nunca dispara un envio)

### Escenario: Paquete invalido, danado o grande
- **CUANDO** el paquete no es de este sistema, esta danado (la huella SHA-256 no coincide), tiene campos invalidos o supera 5 MB **ENTONCES** se explica el motivo (400 o 413) y no se altera ningun dato

### Escenario: Formulas de hoja de calculo
- **CUANDO** una celda del CSV empieza por `=`, `+`, `-` o `@` **ENTONCES** se antepone un apostrofo

## Requisito: Proteccion y retencion de datos

El sistema DEBE cifrar en reposo mensajes, anotaciones y datos personales de los check-ins (activado por defecto) con el componente comun de cifrado local, configurar la retencion y purgar con confirmacion y recuento.

### Escenario: Cifrado
- **CUANDO** el cifrado esta activo **ENTONCES** el contenido no es legible en el fichero de base de datos (metadatos minimos en claro: numero, formulario, estado, fechas, indicativo, nombre de la red)

### Escenario: Clave ausente
- **CUANDO** no se puede descifrar un mensaje **ENTONCES** se marca como ilegible, no se envia y su contenido original nunca se sobrescribe

### Escenario: Aviso de retencion
- **CUANDO** un incidente lleva cerrado mas de 90 dias (configurable) **ENTONCES** se avisa y se ofrece exportar y purgar; nada se borra solo

### Escenario: Purga
- **CUANDO** el usuario purga **ENTONCES** se muestra el recuento y hay que confirmarlo (409 si cambio), y nunca se borran mensajes pendientes o enviando ni sesiones abiertas

## Requisito: Aviso de uso y avisos legales

El sistema DEBE mostrar de forma visible que no sustituye a los procedimientos oficiales y avisar de la normativa sobre datos personales y trafico de terceros antes del primer uso del modo emergencia.

### Escenario: Primer uso
- **CUANDO** el usuario activa por primera vez el modo emergencia **ENTONCES** debe aceptar el aviso (sin aceptarlo, 409 `aviso_no_aceptado`)

### Escenario: Siempre visible
- **CUANDO** el usuario abre la pantalla **ENTONCES** ve el aviso de que no sustituye a los procedimientos oficiales ni a los avisos de proteccion civil

### Escenario: Sin cifrar por el aire
- **CUANDO** el usuario lee la ayuda o el aviso **ENTONCES** se le dice que lo transmitido por radio no se cifra

## Requisito: Inclusion en la copia de seguridad

El sistema DEBE incluir los datos de emergencia en la copia de seguridad (salvo que el usuario lo desactive) y avisar de que la clave de cifrado se guarda aparte.

### Escenario: Copia
- **CUANDO** el usuario hace una copia de seguridad **ENTONCES** se incluye `emergencias/emergencias.db` (copia consistente con `VACUUM INTO`)

### Escenario: Clave aparte
- **CUANDO** la copia incluye datos cifrados **ENTONCES** se avisa de que sin la clave no podran leerse (la clave se exporta con frase de paso desde Ajustes)

## Requisito: Datos solo en el Servicio local

El sistema DEBE guardar los datos de emergencia solo en un contexto SQLite del Servicio local, sin llegar nunca a la web publica ni a PostgreSQL.

### Escenario: Web publica
- **CUANDO** se consulta la web publica **ENTONCES** no existen rutas, hub, servicios ni contexto de emergencias (probado)

## Requisito: Acceso remoto endurecido

El sistema DEBE rechazar toda peticion remota cuando el acceso por red esta desactivado y DEBE limitar los intentos de PIN, y NO DEBE permitir a un dispositivo con PIN confirmar envios reales ni procesar la cola.

### Escenario: Acceso por red desactivado
- **CUANDO** el acceso por red esta desactivado y llega una peticion que no es de loopback, tambien a rutas ajenas a emergencias
- **ENTONCES** se responde 403
- **Test:** tests/RadioAficionado.Servicio.Tests/Emergencias/AccesoEmergenciasMiddlewareTests.cs

### Escenario: Rutas solo locales
- **CUANDO** un dispositivo con PIN llama a `confirmar-envio-real`, `cola/procesar` o `canales/{canal}/reanudar`
- **ENTONCES** se responde 403 `solo_local`
- **Test:** tests/RadioAficionado.Servicio.Tests/Emergencias/AccesoEmergenciasMiddlewareTests.cs

### Escenario: PIN
- **CUANDO** el PIN tiene mas de 12 o menos de 6 caracteres, o se superan 20 intentos por minuto en total
- **ENTONCES** se rechaza sin derivar el PIN; el token queda ligado a la IP (`LigarTokenAIp`, por defecto si), los registros de intentos y tokens se purgan con tope, y las respuestas por HTTP llevan el aviso `X-Aviso-Sin-Cifrar` (con `ExigirHttpsParaPin`, por defecto no, se exige HTTPS)
- **Test:** tests/RadioAficionado.Servicio.Tests/Emergencias/AccesoEmergenciasMiddlewareTests.cs

## Requisito: Cola de salida robusta ante fallos del canal

El sistema DEBE guardar la aceptacion de un canal antes de dar un mensaje por entregado, no reenviar un mensaje aceptado sin resolver y pasar a Fallido lo que el canal no resuelve.

### Escenario: Aceptacion primero
- **CUANDO** un canal real acepta un mensaje
- **ENTONCES** se guarda primero la entrega `Aceptada` (con reintentos y sin la cancelacion del llamante) y, si no se puede, se recuerda en memoria y se completa despues; un mensaje con entrega `Aceptada` sin resolver nunca se reenvia
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Emergencias/ColaMensajesCarrerasTests.cs

### Escenario: Referencia perdida
- **CUANDO** un mensaje en `Enviando` pierde la referencia del canal o el canal real devuelve `Desconocido`
- **ENTONCES** pasa a `Fallido` (`referencia_perdida`) para que decida el operador, en vez de volver a `Pendiente`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Emergencias/ColaMensajesCarrerasTests.cs

### Escenario: Tiempo maximo en Enviando
- **CUANDO** un mensaje lleva mas de `TiempoMaximoEnviandoSegundos` (1800 s por defecto, de 60 a 86 400) en `Enviando`
- **ENTONCES** pasa a `Fallido` (`enviando_caducado`) con aviso y sin reenviarse
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Emergencias/ColaMensajesCarrerasTests.cs

### Escenario: Confirmacion manual y reintento
- **CUANDO** el operador confirma a mano o reintenta mientras corre una pasada de la cola
- **ENTONCES** la accion espera a que acabe la pasada en curso y no pierde la actualizacion; reanudar un canal no vuelve a pausarlo por fallos de una pasada anterior
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Emergencias/ColaMensajesCarrerasTests.cs

## Requisito: Mensajes de emergencia desde el movil

El sistema DEBE ofrecer a la app movil un buzon MINIMO en la Web (ADR-043), de transito hacia la estacion de casa del propietario: la Web NO DEBE controlar la radio, interpretar el mensaje ni ser la fuente de verdad de las emergencias (ADR-007, ADR-023); la fuente de verdad es la cola de emergencias de la estacion.

### Escenario: Envio desde la app
- **CUANDO** el movil envia `api/movil/emergencias/mensajes` con una sesion de dispositivo valida
- **ENTONCES** la Web sanea y acota el contenido, lo guarda en estado `recibido` (clave `(usuario, id)` generada por el telefono) y contesta 200 con el estado, sin devolver nunca el contenido
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilIntegracionTests.cs

### Escenario: Idempotencia y aislamiento
- **CUANDO** el movil reenvia el mismo `Id`, o dos personas usan el mismo `Id`
- **ENTONCES** el reintento no duplica ni sobrescribe (200 con `duplicado`), y el mensaje de una persona no es visible, consultable ni entregable a otra (404 uniforme)
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilTests.cs

### Escenario: Limites
- **CUANDO** el contenido saneado supera 16 KB, hay mas de 40 campos, una clave de campo o el formulario no cumple su patron, la persona supera 60 envios por minuto o tiene 200 mensajes pendientes
- **ENTONCES** recibe 413, 400, 400, 429 con `Retry-After` o 429 `buzon_lleno` respectivamente, y no se guarda nada
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilTests.cs

### Escenario: Entrega a la estacion de casa
- **CUANDO** el mensaje se guarda y la estacion de casa de ESA persona esta conectada al tunel, o la estacion se conecta mas tarde con mensajes pendientes
- **ENTONCES** la Web lo envia solo por la conexion de su propietario (`RecibirEmergenciaMovil`); la estacion lo mete en su cola de emergencias (canal `movil-web`, deduplicado por `Id`) y acusa `entregado` o `descartado` con un motivo estable; solo el acuse cambia el estado, un estado final no se reabre y una estacion no puede acusar mensajes de otra persona
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilTests.cs y tests/RadioAficionado.Servicio.Tests/Emergencias/RecepcionEmergenciasMovilTests.cs

### Escenario: Retencion
- **CUANDO** un mensaje lleva mas de 14 dias sin entregar, o mas de 30 entregado o descartado
- **ENTONCES** el primero pasa a `descartado` (`caducado`) y el segundo se elimina
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilTests.cs

### Escenario: Sin la tabla en produccion
- **CUANDO** la migracion del buzon no esta aplicada (SQLSTATE 42P01)
- **ENTONCES** `POST` y `GET` contestan 503 `emergencias_no_disponibles` con `Retry-After`, nunca 500, y el movil conserva el mensaje en su cola; cualquier otro error no se enmascara
- **Test:** tests/RadioAficionado.Web.Tests/Movil/BuzonEmergenciasMovilIntegracionTests.cs
