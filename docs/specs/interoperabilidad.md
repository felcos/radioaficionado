# Especificacion: Interoperabilidad del log (roster, mapa en vivo, UDP de WSJT-X, Wavelog, N1MM+, ADIF)

> Fuente de verdad del comportamiento ACTUAL del area. Se sincroniza con el codigo al archivar el PRP `prp-interoperabilidad-log` (bucle, Paso 5). Lo que no esta verificado contra el programa real se marca como **Supuesto** y esta en `PENDIENTES.md`.

**Area:** Interoperabilidad del log
**Ultima actualizacion:** 2026-11-24 (PRP: prp-interoperabilidad-log, Fases 0 a 7 construidas)

---

## Requisito: Lista de llamadas con necesidades

El sistema DEBE mostrar en vivo las estaciones decodificadas (decodificacion propia o UDP de WSJT-X, JTDX y MSHV) con su indicativo, entidad, cuadricula, distancia, rumbo, senal, antiguedad y etiquetas de necesidad. La logica vive en `RosterEnVivo` (Aplicacion) y la usan el Servicio web (`/Operacion/Roster`, hub `/hubs/roster`) y Escritorio (`PanelRosterViewModel`).

### Escenario: Una estacion decodificada aparece
- **CUANDO** se decodifica un mensaje de una estacion con indicativo identificable
- **ENTONCES** aparece en la lista con sus datos y sus etiquetas (la prueba con sockets reales mide menos de 2 s)

### Escenario: Caducidad
- **CUANDO** una estacion no vuelve a decodificarse durante el tiempo de caducidad (por defecto 15 min, de 1 a 120 min)
- **ENTONCES** desaparece de la lista

### Escenario: Estado vacio
- **CUANDO** no hay decodificaciones
- **ENTONCES** la pantalla muestra un estado vacio que explica como empezar, ademas de los estados de carga y de error con reintento

### Escenario: Sin localizador propio
- **CUANDO** no hay localizador propio en la configuracion de la estacion
- **ENTONCES** no hay distancia ni rumbo y un aviso explica como definirlo

## Requisito: Etiquetas de necesidad

El sistema DEBE calcular para cada indicativo si aporta entidad nueva, entidad nueva en banda o en modo, zona CQ nueva, cuadricula nueva (en general o en banda), continente nuevo, o si ya esta trabajado o confirmado, usando el indice del logbook. Cada etiqueta lleva icono y texto ademas del color (el estado nunca depende solo del color).

### Escenario: Entidad nueva
- **CUANDO** la entidad del indicativo no esta en el logbook
- **ENTONCES** se etiqueta "entidad nueva"

### Escenario: Entidad nueva en banda
- **CUANDO** la entidad esta trabajada pero no en la banda de la decodificacion
- **ENTONCES** se etiqueta "entidad nueva en banda"

### Escenario: Cuadricula nueva
- **CUANDO** la cuadricula de 4 caracteres no esta trabajada
- **ENTONCES** se etiqueta "cuadricula nueva"

### Escenario: Ya trabajado
- **CUANDO** el indicativo (con prefijos y sufijos de portable normalizados) ya esta trabajado en la banda y el modo actuales
- **ENTONCES** se etiqueta "ya trabajado"

### Escenario: Entidad desconocida
- **CUANDO** el indicativo no tiene entidad determinable
- **ENTONCES** no se etiqueta como nuevo y se indica "entidad desconocida"

### Escenario: Zona no segura
- **CUANDO** la entidad abarca varias zonas CQ y no hay dato exacto (catalogo interno: K, VE, UA, UA9, BY, VK, PY, LU, XE, CE, JA, VU)
- **ENTONCES** no se afirma "zona nueva" y se indica "zona no segura"

### Escenario: Confirmacion real
- **CUANDO** el estado de confirmacion no esta disponible (el repositorio de confirmaciones no devuelve registros)
- **ENTONCES** la etiqueta de confirmado no se muestra y un aviso indica que solo se conoce lo trabajado

### Escenario: Sincronizado no es confirmado
- **CUANDO** un contacto esta sincronizado con la web pero no tiene confirmacion registrada
- **ENTONCES** se etiqueta "trabajado" y nunca "confirmado" (solo cuentan los registros en estado Confirmado)

### Escenario: Rendimiento
- **CUANDO** el logbook tiene 50 000 contactos
- **ENTONCES** el calculo de necesidades de una estacion tarda menos de 50 ms al p95 (consultas por clave sobre `IndiceLogbook`, que se actualiza al guardar, importar o borrar)

## Requisito: Entidades y zonas actualizables

El sistema DEBE permitir cargar un fichero de prefijos en formato cty.dat elegido por el usuario y usarlo para etiquetar con mayor exactitud. El catalogo interno sigue siendo el respaldo.

### Escenario: Fichero valido
- **CUANDO** el usuario carga un fichero de prefijos valido (al menos 50 entidades)
- **ENTONCES** las etiquetas usan los nuevos datos, se reconstruye el indice y se muestra la version (la fecha `VERaaaammdd` del fichero o la del propio fichero)

### Escenario: Fichero danado
- **CUANDO** el fichero esta danado o es demasiado pequeno
- **ENTONCES** se conserva la tabla anterior y se explica el motivo con la linea (respuesta 422)

## Requisito: Filtros, presets y modificadores de CQ

El sistema DEBE permitir filtrar el roster por solo CQ, solo necesarias, solo DX, banda y modificador de CQ (DX, POTA, SOTA, TEST, region) y guardar los filtros como presets con nombre.

### Escenario: Solo necesarias
- **CUANDO** el usuario activa "solo necesarias"
- **ENTONCES** solo se muestran estaciones con alguna etiqueta de necesidad

### Escenario: CQ con modificador
- **CUANDO** una estacion llama "CQ POTA"
- **ENTONCES** se marca como activador de POTA y es filtrable

### Escenario: Preset persistente
- **CUANDO** el usuario guarda un preset
- **ENTONCES** se guarda en la configuracion local y se recupera tras reiniciar

## Requisito: Alertas por necesidad

El sistema DEBE avisar, de forma configurable por categoria, con aviso visual (region con `aria-live`) y sonido (pitido generado en el navegador, sin ficheros), cuando aparece una estacion nueva que aporta una necesidad elegida, con un limite de avisos por minuto.

### Escenario: Aviso por entidad nueva
- **CUANDO** aparece una estacion con una categoria elegida y los avisos estan activados
- **ENTONCES** se muestra el aviso con el indicativo y suena si el sonido esta activo

### Escenario: Sin repeticion
- **CUANDO** ya se avisó del mismo indicativo y banda en los ultimos 10 minutos (ajustable)
- **ENTONCES** no se repite

### Escenario: Silenciado
- **CUANDO** el usuario silencia los avisos
- **ENTONCES** no suena nada y las etiquetas siguen visibles

## Requisito: Responder desde el roster

El sistema DEBE permitir iniciar la respuesta a una estacion desde el roster: con la decodificacion propia prepara la respuesta (`SeleccionarEstacionAsync`, la transmision sigue sujeta a las comprobaciones vigentes) y, si la decodificacion vino por UDP, envia el mensaje Reply a la aplicacion de origen desde el socket del receptor.

### Escenario: Decodificacion propia
- **CUANDO** el usuario pulsa Responder en una estacion decodificada por la app
- **ENTONCES** se prepara la respuesta a ese indicativo

### Escenario: Decodificacion por UDP
- **CUANDO** el usuario pulsa Responder en una estacion llegada por UDP
- **ENTONCES** se envia un Reply con los datos originales de la decodificacion al cliente que la origino

## Requisito: Mapa en vivo

El sistema DEBE mostrar en un mapa (Leaflet local) las estaciones por su cuadricula, coloreadas por necesidad (con tamano y trazo distintos, no solo color) o por banda, con su edad, trayectos desde la estacion propia y linea gris, siguiendo el tema elegido. El fondo es un GeoJSON local de contornos de paises (Natural Earth 1:110m, dominio publico, `wwwroot/lib/mapa-base/paises-110m.geojson`).

### Escenario: Estacion en el mapa
- **CUANDO** se decodifica una estacion con cuadricula
- **ENTONCES** aparece en el mapa por el canal en vivo

### Escenario: Edad
- **CUANDO** una estacion supera la mitad de la edad maxima (por defecto 30 min, de 1 a 240)
- **ENTONCES** se atenua y despues desaparece

### Escenario: Tema
- **CUANDO** el usuario cambia de tema
- **ENTONCES** el mapa cambia su paleta sin recargar

### Escenario: Sin Internet
- **CUANDO** no hay conexion a Internet
- **ENTONCES** el mapa funciona con el fondo local; las teselas en linea solo existen como opcion explicita desactivada por defecto

## Requisito: Emisor UDP conforme al protocolo de WSJT-X

El sistema DEBE emitir latido, estado, decodificaciones, contacto registrado, contacto en ADIF y cierre segun el protocolo (`NetworkMessage.hpp`, esquemas 2 y 3), hacia los destinos configurados, desde un puerto efimero. Por defecto emite solo a 127.0.0.1:2237. `EmisorUdpWsjtx` sustituye en DI al antiguo `ServidorUdpWsjtx`, que se conserva sin registrar.

### Escenario: Contacto guardado
- **CUANDO** se guarda un contacto (origen distinto de "udp")
- **ENTONCES** se emiten el contacto registrado y el contacto en ADIF a todos los destinos (prueba con sockets reales: menos de 1 s) y se anota la entrega `AdifUdp`

### Escenario: Cierre
- **CUANDO** la aplicacion se cierra
- **ENTONCES** emite el mensaje Close

### Escenario: Negociacion de esquema
- **CUANDO** un destino responde con un esquema menor que el propio
- **ENTONCES** se emite con ese esquema a ese destino

### Escenario: Varios destinos
- **CUANDO** el usuario define varios destinos (o activa el multicast)
- **ENTONCES** cada mensaje se emite a todos

### Escenario: Puerto de otra aplicacion
- **CUANDO** otra aplicacion ocupa el 2237
- **ENTONCES** el emisor no se ve afectado (usa su propio puerto) y un destino sin nadie escuchando se explica en el diagnostico

### Escenario: Modo demo
- **CUANDO** el modo demo esta activo y no hay permiso expreso
- **ENTONCES** no se emiten contactos ni decodificaciones simulados y el identificador lleva el sufijo "-DEMO" (el indicador `RegistroModoDemo` lo activara el PRP de modo demo)

### Escenario: Fallo de red
- **CUANDO** el socket falla
- **ENTONCES** el servicio no se detiene: reintenta con espera creciente (1 a 30 s) y lo explica en el diagnostico

## Requisito: Recepcion del UDP de WSJT-X, JTDX y MSHV

El sistema DEBE escuchar los mensajes de decodificacion, estado y contacto registrado de esas aplicaciones y llevarlos al roster, al mapa y, los contactos, al logbook sin duplicados. El receptor esta DESACTIVADO por defecto.

### Escenario: Decodificacion recibida
- **CUANDO** llega una decodificacion (no fuera del aire)
- **ENTONCES** aparece en el roster y el mapa con la banda y el modo del ultimo estado de ese cliente

### Escenario: Contacto nuevo
- **CUANDO** llega un contacto registrado (o su ADIF) que no existe
- **ENTONCES** se guarda en el logbook

### Escenario: Contacto repetido
- **CUANDO** llega un contacto equivalente a uno existente (indicativo, banda, modo y hora con tolerancia de 5 min por defecto)
- **ENTONCES** no se duplica

### Escenario: Recepcion desactivada
- **CUANDO** el receptor esta desactivado
- **ENTONCES** no se abre ningun puerto ni se procesa ningun mensaje de entrada

### Escenario: Puerto ocupado
- **CUANDO** el puerto de escucha esta ocupado por otra aplicacion
- **ENTONCES** el servicio no se detiene, explica el conflicto, propone alternativas (otro puerto o multicast) y reintenta cada 30 s

## Requisito: Atencion a las ordenes de las aplicaciones conectadas

El sistema DEBE atender las ordenes Clear, Replay, HaltTx, HighlightCallsign, FreeText y Reply con efecto real, con las que transmiten sujetas a la comprobacion del origen.

### Escenario: Detener la transmision
- **CUANDO** una aplicacion pide HaltTx
- **ENTONCES** se detiene la transmision

### Escenario: Resaltar un indicativo
- **CUANDO** una aplicacion pide resaltar un indicativo con colores validos (o "CLEARALL!" para quitarlos)
- **ENTONCES** se destaca (o se quitan los resaltes) en el roster

### Escenario: Repetir
- **CUANDO** una aplicacion pide Replay
- **ENTONCES** se reemiten (con New falso) las ultimas 200 decodificaciones y el estado

### Escenario: Limpiar
- **CUANDO** una aplicacion pide Clear
- **ENTONCES** se vacian el roster y la ventana de decodificaciones y se registra la orden

### Escenario: Origen no autorizado
- **CUANDO** una orden que transmite (Reply, FreeText con envio) llega desde un origen no autorizado (fuera del propio equipo sin permiso expreso)
- **ENTONCES** no se atiende, se cuenta y se registra el rechazo

## Requisito: Seguridad del UDP de entrada

El sistema DEBE escuchar por defecto solo en el equipo local, limitar el tamano y la frecuencia de los datagramas, validar cada campo y no ejecutar nada a partir de su contenido.

### Escenario: Por defecto
- **CUANDO** el usuario no ha cambiado nada
- **ENTONCES** el emisor solo usa loopback y el receptor esta desactivado

### Escenario: Abrir a la red
- **CUANDO** el usuario abre el UDP a la red local
- **ENTONCES** se muestra un aviso en los ajustes y en el diagnostico y las ordenes de transmitir desde la red siguen desactivadas salvo permiso expreso

### Escenario: Exceso de trafico
- **CUANDO** llegan mas datagramas por segundo que el limite (100) o uno supera los 2048 bytes
- **ENTONCES** se descartan y se cuentan

### Escenario: Datagramas hostiles
- **CUANDO** llegan datagramas malformados (aleatorios, truncados, con bits cambiados, longitudes imposibles, texto UTF-8 invalido, numeros no finitos, fechas fuera de rango)
- **ENTONCES** se descartan y se cuentan sin afectar al resto del trafico (200 casos probados por el lector y por un socket real)

## Requisito: Monitor y diagnostico de UDP

El sistema DEBE mostrar los mensajes UDP entrantes y salientes en vivo (500 lineas como maximo) con su tipo, origen y destino, y ofrecer una prueba de conexion con la causa y la accion recomendada.

### Escenario: Monitor
- **CUANDO** el usuario abre el monitor
- **ENTONCES** ve los mensajes en vivo, puede pausarlos, copiarlos y vaciarlos

### Escenario: Prueba de conexion
- **CUANDO** el usuario pulsa Probar
- **ENTONCES** cada destino y el receptor devuelven estado, causa y accion (por ejemplo "Ninguna aplicacion escucha en 127.0.0.1:2237")

## Requisito: Grabar y reproducir trafico UDP

El sistema DEBE permitir grabar el trafico UDP a un fichero (`.rudp`, una linea JSON por datagrama) y reproducirlo despues sin radio.

### Escenario: Reproduccion
- **CUANDO** el usuario reproduce una grabacion
- **ENTONCES** el roster y el mapa reciben los mensajes entrantes con sus tiempos relativos (ajustables con un factor de velocidad) aunque el receptor este desactivado

### Escenario: Los contactos de una grabacion no se guardan
- **CUANDO** una grabacion contiene contactos registrados
- **ENTONCES** no se escriben en el logbook real

### Escenario: Grabacion danada
- **CUANDO** el fichero esta danado
- **ENTONCES** se explica el motivo con la linea y no se altera ningun dato (se valida entero antes de reproducir)

## Requisito: Subida a Wavelog y Cloudlog

El sistema DEBE subir los contactos a Wavelog o Cloudlog por su API (`POST {instancia}/index.php/api/qso`, verificada contra el codigo fuente de Wavelog), solo los pendientes, con estado por contacto y sin duplicados.

### Escenario: Subida incremental
- **CUANDO** el usuario sube contactos
- **ENTONCES** solo se envian los pendientes (en lotes de 100) y cada uno queda "enviado", "rechazado" o "duplicado"

### Escenario: Idempotencia
- **CUANDO** se reenvia el mismo lote
- **ENTONCES** no se envia nada ya enviado y la instancia no crea duplicados

### Escenario: Instancia sin respuesta
- **CUANDO** la instancia no responde
- **ENTONCES** los contactos siguen pendientes y se reintenta con espera creciente (30 s duplicando hasta 15 min, maximo 8 intentos por tanda, disyuntor tras 5 fallos seguidos)

### Escenario: Reenvio por rango
- **CUANDO** el usuario elige un rango de fechas
- **ENTONCES** se reenvian los del rango que no estan enviados ni duplicados (o todos si fuerza)

### Escenario: Clave no valida
- **CUANDO** la clave de la API no es valida (401) o no tiene permiso de escritura (403)
- **ENTONCES** se explica y no se envia nada mas

### Escenario: Modo automatico
- **CUANDO** el modo automatico esta activo y se guarda un contacto
- **ENTONCES** se sube en menos de 60 s; con el modo desactivado no se sube nada sin accion del usuario

## Requisito: Credenciales de Wavelog protegidas

El sistema DEBE guardar la direccion y la clave de la instancia cifradas en el equipo del usuario (`IAlmacenCredenciales`, servicio externo `Wavelog`) y no escribirlas en registros ni en direcciones registradas.

### Escenario: Clave cifrada
- **CUANDO** el usuario guarda la clave
- **ENTONCES** se almacena cifrada, nunca se devuelve por la API ni aparece en la pagina

### Escenario: Registro sin clave
- **CUANDO** la app hace una peticion a la instancia
- **ENTONCES** la clave solo viaja en el cuerpo, el cliente HTTP no tiene registradores de peticiones y ningun registro la contiene (comprobado por pruebas)

## Requisito: Emision y recepcion de mensajes de N1MM Logger+

El sistema DEBE emitir el mensaje de contacto (`contactinfo`) de N1MM+ al guardar un contacto y aceptar los mensajes de contacto, reemplazo, borrado, consulta (`lookupinfo`) y radio, con interpretacion segura del XML (formato verificado contra la documentacion oficial de N1MM+). Desactivado por defecto; puerto recomendado 12060.

### Escenario: Emision
- **CUANDO** se guarda un contacto y la emision esta activa (origen distinto de "n1mm")
- **ENTONCES** se emite el mensaje de contacto y se anota la entrega `N1mm`

### Escenario: Contacto recibido
- **CUANDO** llega un mensaje de contacto
- **ENTONCES** se guarda en el logbook sin duplicar (frecuencia en unidades de 10 Hz, hora UTC)

### Escenario: Reemplazo y borrado
- **CUANDO** llega un mensaje de reemplazo o de borrado
- **ENTONCES** el contacto original se marca con una nota (nunca se elimina) y, si cambio el indicativo o la hora, se importa el nuevo; los cambios de otros campos no se aplican al log (carencia anotada)

### Escenario: XML hostil
- **CUANDO** el XML contiene DTD o entidades externas, esta incompleto o supera el tamano maximo
- **ENTONCES** se descarta y se cuenta

## Requisito: ADIF actualizado y completo

El sistema DEBE generar ADIF en la ultima version del estandar verificada (3.1.6, 2025-09-15, adif.org), leer cualquier version anterior y conservar los campos que no conoce.

### Escenario: Cabecera
- **CUANDO** el usuario exporta
- **ENTONCES** la cabecera indica `ADIF_VER` 3.1.6 y el programa

### Escenario: Campos desconocidos
- **CUANDO** se importa un ADIF con campos desconocidos (SUBMODE, STATE, APP_xxx...)
- **ENTONCES** se guardan en `CamposAdifQsos` y se reexportan sin cambios (30 ficheros de prueba de distintos programas, ida y vuelta sin perdidas)

### Escenario: Version anterior
- **CUANDO** se importa un ADIF 3.0.x o 3.1.x
- **ENTONCES** se interpreta correctamente

## Requisito: Importar y exportar para otros logs y carpeta vigilada

El sistema DEBE importar y exportar ADIF con ajustes por programa (generico, WSJT-X, Log4OM y N1MM+), vigilar una carpeta para importar ficheros nuevos y mostrar un resumen de cada importacion. Los ajustes de cada perfil son hipotesis razonables no probadas con el programa real (**Supuesto**).

### Escenario: Carpeta vigilada
- **CUANDO** aparece un fichero nuevo (y su tamano ya no cambia entre dos revisiones de 15 s)
- **ENTONCES** se importa una sola vez (huella SHA-256 recordada) y se muestra el resumen de nuevos, duplicados y rechazados

### Escenario: Exportar un rango
- **CUANDO** el usuario exporta un rango de fechas
- **ENTONCES** el fichero contiene solo ese rango

### Escenario: Importar dos veces
- **CUANDO** el mismo fichero se importa dos veces
- **ENTONCES** la segunda vez no crea contactos nuevos

## Requisito: Entrega de contactos a destinos externos con estado

El sistema DEBE guardar por contacto y destino externo (Wavelog, N1mm, AdifUdp) el estado de entrega (pendiente, enviado, rechazado, duplicado), la fecha, el motivo y el numero de intentos, con un registro unico por contacto y destino (tabla `EntregasQso`).

### Escenario: Entrega correcta
- **CUANDO** un contacto se entrega a un destino
- **ENTONCES** queda "enviado" con su fecha

### Escenario: Entrega rechazada
- **CUANDO** el destino lo rechaza
- **ENTONCES** queda "rechazado" con el motivo visible (el motivo es obligatorio por restriccion CHECK)

---

## Notas de implementacion

- **Dueno del contrato:** `ServidorUdpWsjtx` y su sucesor (`EmisorUdpWsjtx`, `ReceptorUdpWsjtx`) pertenecen a este area; el PRP de modo demo usa su gancho (`RegistroModoDemo`). `GrabadorUdp` (trafico UDP) no es `GrabadorSesion`.
- **Aviso de contacto guardado:** `IPublicadorQsoGuardado` (con el origen del contacto para evitar ecos). Lo notifican `LogbookApiController` (registrar e importar ADIF) y `ServicioImportacionContactos`. El Escritorio y la Web publica NO lo notifican todavia (ver `DEUDA.md`).
- **Claves de entidad:** el indice usa el prefijo principal como clave (`ExtensionesEntidad.Clave`), no el numero, porque el catalogo interno repite numeros (Suecia y Suiza comparten el 284).
- **Configuracion:** seccion `Interoperabilidad` de `configuracion.json` (sin secretos). La direccion y la clave de Wavelog van al almacen cifrado (cuenta `instancia`, secretos `url` y `apikey`).
- **Contrato de errores de la API (`/api/interop`, `/api/roster`):** 400 parametros invalidos, 403 sin cabecera `X-Panel-Interop: 1`, 404 no encontrado, 409 subida en curso, 422 fichero ADIF, de prefijos o de grabacion invalido, 502 clave de Wavelog rechazada, 503 instancia sin respuesta, 500 error interno generico.
