# PRP: Interoperabilidad del log (call roster, mapa en vivo, Wavelog, N1MM+, Log4OM y apps de WSJT-X)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado vea en tiempo real quien llama CQ y que le aporta cada estacion (entidad nueva, cuadricula nueva, banda nueva, zona nueva, premio), vea sus decodificaciones y cuadriculas en un mapa vivo, y comparta sus contactos con los demas programas que ya usa (Wavelog o Cloudlog, N1MM Logger+, Log4OM, GridTracker, JTAlert y similares) sin copiar ficheros a mano.

## Por Que

| Problema | Solucion |
|----------|----------|
| Al operar en modos digitales el usuario no sabe, sin mirar el logbook, si la estacion que llama CQ es nueva para el | Lista de llamadas (roster) con etiquetas de necesidad calculadas contra su logbook y sus premios |
| Los colores de las decodificaciones solo distinguen CQ de no CQ: nunca marcan entidad nueva ni estacion ya trabajada | Las necesidades de cada indicativo se calculan y se muestran con color, icono y texto |
| No hay mapa de lo que se esta decodificando ahora mismo | Mapa vivo con las estaciones por cuadricula, color por necesidad o banda, edad y trayectos |
| Los programas que escuchan el UDP de WSJT-X (GridTracker, JTAlert y otros) no pueden fiarse de nuestro servidor: el contacto guardado no se anuncia y el servidor puede chocar con ellos en el mismo equipo | Servidor UDP conforme al protocolo, con destinos configurables y sin pelear por el puerto |
| Quien usa WSJT-X, JTDX o MSHV junto a esta app no ve sus decodificaciones ni sus contactos aqui | La app tambien escucha ese UDP y trae decodificaciones y contactos |
| Los contactos hay que exportarlos y subirlos a mano a Wavelog o Cloudlog | Subida directa por la API, con estado por contacto y sin duplicados |
| No hay intercambio en vivo con N1MM Logger+ | Emision y recepcion de sus mensajes de contacto |
| Otros logs (Log4OM, WSJT-X, N1MM) escriben ADIF que hay que importar a mano | Importacion y exportacion fiables, carpeta vigilada y ADIF actualizado a la ultima version |

## Criterios de Exito

- [ ] El calculo de necesidades de una decodificacion tarda menos de 50 ms al p95 con un logbook de 50 000 contactos.
- [ ] En 40 casos de prueba (entidad nueva, nueva en banda, zona nueva, cuadricula nueva, continente nuevo, ya trabajada, ya confirmada, indicativos con sufijo y prefijos especiales) el roster etiqueta el 100 % correctamente.
- [ ] Una decodificacion aparece en el roster y en el mapa en menos de 2 s desde que se decodifica.
- [ ] El mapa mantiene 500 estaciones visibles con un redibujado menor de 200 ms.
- [ ] El 100 % de los mensajes emitidos por el servidor UDP supera un validador de conformidad con el protocolo de WSJT-X (30 casos: cada tipo de mensaje, ida y vuelta por el lector y el escritor).
- [ ] Al guardar un contacto, el aviso de contacto registrado sale por el UDP en menos de 1 s.
- [ ] Subir 100 contactos a Wavelog tarda menos de 60 s y reenviar el mismo lote crea 0 duplicados.
- [ ] 0 apariciones de claves de API en los registros de la aplicacion.
- [ ] La importacion y exportacion de ADIF conserva el 100 % de los campos soportados en 30 ficheros de prueba de distintos programas (ida y vuelta sin perdidas).
- [ ] El UDP de entrada rechaza el 100 % de 200 datagramas malformados o hostiles sin caerse ni bloquear el servicio.

**Criterios como escenario:**

- [ ] **CUANDO** una estacion llama CQ y su entidad no esta en el logbook **ENTONCES** el roster la marca como "entidad nueva" con color, icono y texto.
- [ ] **CUANDO** el usuario trabaja a una estacion y guarda el contacto **ENTONCES** el roster actualiza sus etiquetas en menos de 1 s.
- [ ] **CUANDO** otra aplicacion escucha el UDP de WSJT-X en el mismo equipo **ENTONCES** la app no impide que esa aplicacion arranque ni deja de emitir.
- [ ] **CUANDO** el usuario guarda un contacto **ENTONCES** se emite el aviso de contacto registrado a todos los destinos UDP activos.
- [ ] **CUANDO** el usuario sube contactos a Wavelog y la instancia no responde **ENTONCES** los contactos siguen pendientes y se reintentan sin perder ninguno.
- [ ] **CUANDO** llega un datagrama hostil al UDP de entrada **ENTONCES** se descarta y se cuenta, sin afectar al resto del trafico.

## Restricciones

- Las claves de Wavelog o Cloudlog permanecen en el equipo del usuario, cifradas; no se envian a la web publica ni a ningun servidor propio.
- No se envia ningun contacto a un servicio externo sin que el usuario lo haya configurado y activado.
- El trafico UDP escucha por defecto solo en el propio equipo; abrirlo a la red local es una decision explicita del usuario con aviso.
- Todo funciona sin conexion a Internet salvo la subida a Wavelog o Cloudlog; el mapa usa solo recursos locales (sin teselas externas obligatorias, ver Parte B).
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5): el servidor UDP actual se amplia, no se sustituye en silencio.
- Cumple las reglas de temas, accesibilidad e idioma del proyecto en cada pantalla nueva (Reglas 1 y 2 de `CLAUDE.md`, Art. 1 y Art. 12).

## Dependencias

- El logbook existente (contactos, DXCC, premios, import y export de ADIF).
- La decodificacion digital existente y su canal en vivo de decodificaciones.
- El sistema de temas del PRP 2 para las pantallas nuevas (hasta entonces, se usan los estilos actuales).
- El PRP 1 de confirmaciones (estado real de confirmacion por contacto: `RegistroConfirmacion` e `IRepositorioConfirmaciones`, ya presentes en el codigo del repositorio; su implementacion completa no esta verificada) para la etiqueta "ya confirmado"; mientras el repositorio de confirmaciones no devuelva datos, el roster solo distingue "trabajado" y lo indica.
- El almacen de credenciales cifradas del PRP 1 de confirmaciones (`IAlmacenCredenciales`, ya existe en `Dominio/Interfaces`) para la clave de Wavelog: se reutiliza esa interfaz y solo se anade un valor al enumerado `ServicioExterno` (hoy LoTW, EQsl, ClubLog y QslPapel); no se crea una segunda interfaz.
- Una instancia de Wavelog o Cloudlog del usuario para la subida (prueba real: manual del usuario).

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario opera en un modo digital (con la decodificacion de la app o con WSJT-X, JTDX o MSHV conectado por UDP).
2. Cada decodificacion llega al roster con el indicativo, la entidad, la cuadricula, la distancia, la senal y las etiquetas de necesidad.
3. El usuario filtra (solo CQ, solo necesarias, solo DX, solo CQ POTA o SOTA, banda) y pulsa una estacion para responderle.
4. En el mapa ve las mismas estaciones por cuadricula, con la linea gris de dia y noche y su edad.
5. Al guardar el contacto, el roster se actualiza, se avisa por UDP a las apps conectadas y, si esta activado, se sube a Wavelog o Cloudlog y se emite el mensaje de N1MM+.
6. El usuario importa el ADIF de otro programa (a mano o desde una carpeta vigilada) o exporta el suyo, y ve un resumen de lo importado, duplicado y rechazado.
7. En un panel de diagnostico ve en vivo los mensajes UDP que entran y salen, con la causa de cualquier fallo de conexion.

### Casos Limite

- Si el usuario aun no ha definido su localizador propio: el roster funciona sin distancia ni rumbo y avisa de como definirlo.
- Si la entidad de un indicativo no se puede determinar: se muestra "entidad desconocida" y no se marca como nueva.
- Si el prefijo tiene zonas distintas dentro de una misma entidad (por ejemplo, grandes paises): se usa la tabla de excepciones; si no hay dato, se indica "zona no segura" y no se afirma una zona nueva.
- Si otra aplicacion ocupa el puerto UDP habitual: la app no se detiene, explica el conflicto y propone alternativas.
- Si dos aplicaciones registran el mismo contacto (WSJT-X y esta app): se detecta el duplicado por indicativo, banda, modo y hora con tolerancia (por defecto 5 min, ajustable) y se guarda uno solo.
- Si Wavelog rechaza un contacto como duplicado: queda marcado "duplicado" sin error ni reintento.
- Si el XML de N1MM+ llega incompleto o con entidades externas: se descarta y se cuenta.
- Si el ADIF importado trae campos que la app no conoce: se conservan en los contactos y se reexportan sin perderse.

---

## Delta de Especificacion

> La spec viva `docs/specs/interoperabilidad.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual antes de cambiar nada.

**Spec viva afectada:** `docs/specs/interoperabilidad.md`

### AÑADIDO

#### Requisito: Lista de llamadas con necesidades
El sistema DEBE mostrar en vivo las estaciones decodificadas con su indicativo, entidad, cuadricula, distancia, rumbo, senal, antiguedad y etiquetas de necesidad.

- **CUANDO** se decodifica un mensaje de una estacion **ENTONCES** aparece en la lista con sus datos en menos de 2 s.
- **CUANDO** una estacion no vuelve a decodificarse durante el tiempo de caducidad configurado (por defecto 15 min, ajustable de 1 a 120 min) **ENTONCES** desaparece de la lista.
- **CUANDO** no hay decodificaciones **ENTONCES** la lista muestra un estado vacio con una explicacion de como empezar.

#### Requisito: Etiquetas de necesidad
El sistema DEBE calcular para cada indicativo si aporta entidad nueva, entidad nueva en banda, entidad nueva en modo, zona de CQ nueva, cuadricula nueva, cuadricula nueva en banda, continente nuevo, o si ya esta trabajado o confirmado, usando el logbook y los premios.

- **CUANDO** la entidad del indicativo no esta en el logbook **ENTONCES** se etiqueta "entidad nueva".
- **CUANDO** la entidad esta trabajada pero no en la banda actual **ENTONCES** se etiqueta "entidad nueva en banda".
- **CUANDO** la cuadricula de 4 caracteres no esta trabajada **ENTONCES** se etiqueta "cuadricula nueva".
- **CUANDO** el indicativo ya esta trabajado en la banda y el modo actuales **ENTONCES** se etiqueta "ya trabajado".
- **CUANDO** el indicativo no tiene entidad determinable **ENTONCES** no se etiqueta como nuevo y se indica "entidad desconocida".
- **CUANDO** el estado de confirmacion no esta disponible **ENTONCES** la etiqueta de confirmado no se muestra y se indica que solo se conoce lo trabajado.
- **CUANDO** un contacto esta sincronizado con la web pero no tiene confirmacion registrada **ENTONCES** se etiqueta "trabajado" y nunca "confirmado".

#### Requisito: Entidades y zonas actualizables
El sistema DEBE permitir actualizar la tabla de prefijos, entidades y zonas desde un fichero de prefijos estandar elegido por el usuario y usarla para etiquetar con mayor exactitud.

- **CUANDO** el usuario carga un fichero de prefijos valido **ENTONCES** las etiquetas de zona y entidad usan los nuevos datos y se muestra su fecha de version.
- **CUANDO** el fichero cargado esta danado **ENTONCES** se conserva la tabla anterior y se explica el motivo.

#### Requisito: Filtros, presets y modificadores de CQ
El sistema DEBE permitir filtrar el roster por solo CQ, solo necesarias, solo DX, banda, modificador de CQ (DX, POTA, SOTA, TEST, region) y guardar los filtros como presets con nombre.

- **CUANDO** el usuario activa "solo necesarias" **ENTONCES** solo se muestran estaciones con alguna etiqueta de necesidad.
- **CUANDO** una estacion llama "CQ POTA" **ENTONCES** se marca como activador de POTA y es filtrable.
- **CUANDO** el usuario guarda un preset **ENTONCES** puede recuperarlo despues de reiniciar la aplicacion.

#### Requisito: Alertas por necesidad
El sistema DEBE avisar, de forma configurable por categoria, con sonido y aviso visual cuando aparece una estacion que aporta una necesidad elegida, con un limite de avisos por minuto.

- **CUANDO** aparece una entidad nueva y el aviso esta activado **ENTONCES** suena el aviso y se muestra una notificacion con el indicativo.
- **CUANDO** el aviso ya salio para el mismo indicativo y banda en los ultimos 10 minutos **ENTONCES** no se repite.
- **CUANDO** las alertas estan silenciadas **ENTONCES** no suena nada y la etiqueta sigue visible.

#### Requisito: Responder desde el roster
El sistema DEBE permitir iniciar la respuesta a una estacion desde el roster, tanto con la decodificacion propia como, cuando se usa otra aplicacion conectada, enviandole la peticion de respuesta por UDP.

- **CUANDO** el usuario pulsa una estacion y opera con la decodificacion propia **ENTONCES** se prepara la respuesta a ese indicativo.
- **CUANDO** el usuario pulsa una estacion y opera con una aplicacion conectada por UDP **ENTONCES** se le envia la peticion de respuesta con los datos de la decodificacion.

#### Requisito: Mapa en vivo
El sistema DEBE mostrar en un mapa las estaciones decodificadas por su cuadricula, coloreadas por necesidad o por banda, con su edad, los trayectos desde la estacion propia y la linea gris, y seguir el tema elegido.

- **CUANDO** se decodifica una estacion con cuadricula **ENTONCES** aparece en el mapa en menos de 2 s.
- **CUANDO** una estacion supera la edad maxima configurada (por defecto 30 min, ajustable de 1 a 240 min; se atenua a partir de la mitad) **ENTONCES** se atenua y despues desaparece.
- **CUANDO** el usuario cambia de tema **ENTONCES** el mapa cambia su paleta sin recargar.
- **CUANDO** no hay conexion a Internet **ENTONCES** el mapa sigue funcionando con la capa de fondo local.

#### Requisito: Servidor UDP conforme al protocolo de WSJT-X
El sistema DEBE emitir latido, estado, decodificaciones, contacto registrado, contacto en ADIF y cierre segun el protocolo de WSJT-X, hacia los destinos configurados, sin ocupar el puerto en el que escuchan otras aplicaciones.

- **CUANDO** se guarda un contacto **ENTONCES** se emiten el aviso de contacto registrado y el contacto en ADIF.
- **CUANDO** la aplicacion se cierra **ENTONCES** emite el mensaje de cierre.
- **CUANDO** una aplicacion cliente anuncia una version de esquema menor **ENTONCES** el servidor emite con esa version.
- **CUANDO** el usuario define varios destinos **ENTONCES** cada mensaje se emite a todos.
- **CUANDO** una aplicacion ocupa el puerto de escucha **ENTONCES** el emisor sigue funcionando y el panel de diagnostico lo explica.
- **CUANDO** el modo demo del PRP 19 esta activo **ENTONCES** el emisor UDP no emite contactos ni decodificaciones simulados hacia otras aplicaciones salvo permiso expreso del usuario, y lo emitido lleva la marca de demo.

#### Requisito: Recepcion del UDP de WSJT-X, JTDX y MSHV
El sistema DEBE escuchar los mensajes de decodificacion, estado y contacto registrado de esas aplicaciones y llevarlos al roster, al mapa y, para los contactos, al logbook sin duplicados.

- **CUANDO** llega una decodificacion de WSJT-X **ENTONCES** aparece en el roster y el mapa.
- **CUANDO** llega un contacto registrado y no existe ya **ENTONCES** se guarda en el logbook.
- **CUANDO** llega un contacto registrado que ya existe (misma estacion, banda, modo y hora con tolerancia) **ENTONCES** no se duplica.
- **CUANDO** la recepcion esta desactivada **ENTONCES** no se escucha ni se procesa ningun mensaje de entrada.

#### Requisito: Atencion a las ordenes de las aplicaciones conectadas
El sistema DEBE atender las ordenes de limpiar, repetir envio, detener la transmision, resaltar indicativo y texto libre con efecto real, con la transmision sujeta a las comprobaciones de seguridad vigentes.

- **CUANDO** una aplicacion pide detener la transmision **ENTONCES** la transmision se detiene.
- **CUANDO** una aplicacion pide resaltar un indicativo **ENTONCES** ese indicativo se destaca en el roster.
- **CUANDO** una aplicacion pide repetir las decodificaciones **ENTONCES** se reemiten las de la ventana actual.
- **CUANDO** una aplicacion pide limpiar las ventanas de decodificaciones **ENTONCES** se vacian el roster y la ventana de decodificaciones y se registra la orden.
- **CUANDO** una orden de transmitir llega desde un destino no autorizado **ENTONCES** no se transmite y se registra el rechazo.

#### Requisito: Seguridad del UDP de entrada
El sistema DEBE escuchar por defecto solo en el equipo local, limitar el tamano y la frecuencia de los datagramas, validar cada campo y no ejecutar nada a partir de su contenido.

- **CUANDO** el usuario no ha cambiado nada **ENTONCES** el UDP solo acepta trafico del propio equipo.
- **CUANDO** el usuario abre el UDP a la red local **ENTONCES** se muestra un aviso y las ordenes de transmitir quedan desactivadas para esos origenes salvo permiso expreso.
- **CUANDO** llegan mas datagramas por segundo que el limite **ENTONCES** se descartan los sobrantes y se cuenta.
- **CUANDO** un campo de texto supera su longitud maxima **ENTONCES** el datagrama se descarta.

#### Requisito: Monitor y diagnostico de UDP
El sistema DEBE mostrar los mensajes UDP entrantes y salientes en vivo con su tipo, origen y destino, y ofrecer una prueba de conexion con la causa y la accion recomendada.

- **CUANDO** el usuario abre el monitor **ENTONCES** ve los mensajes en vivo y puede copiarlos.
- **CUANDO** falla la conexion **ENTONCES** el diagnostico indica la causa (puerto ocupado, destino inalcanzable, sin respuesta) y que hacer.

#### Requisito: Grabar y reproducir trafico UDP
El sistema DEBE permitir grabar el trafico UDP a un fichero y reproducirlo despues para pruebas y demostraciones sin radio.

- **CUANDO** el usuario reproduce una grabacion **ENTONCES** el roster y el mapa reciben los mensajes con sus tiempos relativos originales.
- **CUANDO** el fichero de grabacion esta danado **ENTONCES** se explica el motivo y no se altera ningun dato.

#### Requisito: Subida a Wavelog y Cloudlog
El sistema DEBE subir los contactos a Wavelog o Cloudlog por su API, solo los que no esten ya subidos, con estado por contacto y sin duplicados.

- **CUANDO** el usuario sube contactos **ENTONCES** solo se envian los pendientes y cada uno queda "enviado", "rechazado" o "duplicado".
- **CUANDO** la instancia no responde **ENTONCES** los contactos siguen pendientes y se reintentan con espera creciente (por defecto 30 s, duplicando hasta un tope de 15 min, con un maximo de 8 intentos por tanda, ajustable).
- **CUANDO** el usuario elige un rango de fechas y pide reenviar **ENTONCES** se reenvian los contactos de ese rango que no esten ya en estado "enviado" o "duplicado" (o todos si pide forzar) y cada uno actualiza su estado.
- **CUANDO** la clave de la API no es valida **ENTONCES** se explica y no se envia nada.
- **CUANDO** el modo automatico esta activo y se guarda un contacto **ENTONCES** se sube en menos de 60 s.
- **CUANDO** el modo automatico esta desactivado **ENTONCES** no se sube nada sin accion del usuario.

#### Requisito: Credenciales de Wavelog protegidas
El sistema DEBE guardar la direccion y la clave de la instancia cifradas en el equipo del usuario y no escribirlas en registros ni en direcciones registradas.

- **CUANDO** el usuario guarda la clave **ENTONCES** se almacena cifrada y no aparece en ningun fichero legible.
- **CUANDO** la app registra una peticion a la instancia **ENTONCES** el registro no contiene la clave.

#### Requisito: Emision y recepcion de mensajes de N1MM Logger+
El sistema DEBE emitir el mensaje de contacto de N1MM+ al guardar un contacto y aceptar los mensajes de contacto, reemplazo y borrado y de informacion de radio que emite N1MM+, con interpretacion segura del XML.

- **CUANDO** se guarda un contacto y la emision esta activa **ENTONCES** se emite el mensaje de contacto en menos de 1 s.
- **CUANDO** llega un mensaje de contacto de N1MM+ **ENTONCES** se guarda en el logbook sin duplicar.
- **CUANDO** llega un mensaje de reemplazo o de borrado **ENTONCES** se actualiza o se marca el contacto correspondiente.
- **CUANDO** el XML contiene entidades externas o supera el tamano maximo **ENTONCES** se descarta.

#### Requisito: ADIF actualizado y completo
El sistema DEBE generar ADIF en la ultima version del estandar soportada, leer cualquier version anterior y conservar los campos que no conoce.

- **CUANDO** el usuario exporta **ENTONCES** la cabecera indica la version vigente del estandar y el programa.
- **CUANDO** se importa un ADIF con campos desconocidos **ENTONCES** se conservan y se reexportan sin cambios.
- **CUANDO** se importa un ADIF con una version anterior **ENTONCES** se interpreta correctamente.

#### Requisito: Importar y exportar para otros logs y carpeta vigilada
El sistema DEBE importar y exportar ADIF con ajustes por programa (Log4OM, WSJT-X, N1MM+ y generico), vigilar una carpeta para importar ficheros nuevos y mostrar un resumen de cada importacion.

- **CUANDO** aparece un fichero nuevo en la carpeta vigilada **ENTONCES** se importa una sola vez y se muestra el resumen de nuevos, duplicados y rechazados.
- **CUANDO** el usuario exporta un rango de fechas **ENTONCES** el fichero contiene solo ese rango.
- **CUANDO** el mismo fichero se importa dos veces **ENTONCES** la segunda vez no crea contactos nuevos.

#### Requisito: Entrega de contactos a destinos externos con estado
El sistema DEBE guardar por contacto y destino externo el estado de entrega (pendiente, enviado, rechazado, duplicado), la fecha y el motivo.

- **CUANDO** un contacto se entrega a un destino **ENTONCES** queda "enviado" con su fecha.
- **CUANDO** el destino lo rechaza **ENTONCES** queda "rechazado" con el motivo visible.

#### Requisito: Rendimiento del calculo de necesidades
El sistema DEBE mantener un indice del logbook que se actualiza al guardar, importar o borrar un contacto y que permita calcular necesidades sin recorrer todo el logbook.

- **CUANDO** el logbook tiene 50 000 contactos **ENTONCES** el calculo de necesidades de una estacion tarda menos de 50 ms al p95.
- **CUANDO** se importan 1000 contactos **ENTONCES** el indice se actualiza sin recargar el logbook entero.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **Servidor UDP actual** (`src/RadioAficionado.Servicio/Servicios/ServidorUdpWsjtx.cs`, registrado como servicio en segundo plano en `Program.cs`): abre `new UdpClient(Puerto)` en el 2237 y emite a `IPAddress.Broadcast:2237`. Escucha y emite en el mismo puerto, de modo que (a) puede chocar con GridTracker, JTAlert u otras que escuchan en el 2237 del mismo equipo, y (b) si el enlace falla, la excepcion cierra el servicio sin reintentar (`Task.WhenAny` y `catch` general). El rol correcto de "WSJT-X" es emisor desde un puerto efimero hacia el destino configurado (por defecto 127.0.0.1:2237), recibiendo las respuestas en ese mismo socket. Los detalles del comportamiento de WSJT-X y de los clientes (GridTracker, JTAlert) son conocimiento previo **no verificado en esta sesion** y se contrastan en la Fase 1 con `NetworkMessage.hpp` de WSJT-X y con capturas.
- **Mensajes que existen pero nadie emite:** `EscritorMensajeWsjtx.SerializarQsoLogged` y `SerializarAdif` solo se usan en sus tests; el servidor no avisa de los contactos guardados. Tampoco se emite el cierre (`Close`).
- **Ordenes recibidas sin efecto:** `Clear` y `HighlightCallsign` solo se registran en el log; `HaltTx` llama a `DetenerTxAsync`; `Reply`, `Replay`, `FreeText`, `Location` y `Configure` caen en "no procesado".
- **Decode y Status:** `MensajeDecode.Mode` recibe `mensaje.Modo.ToString()` (por ejemplo "FT8") cuando WSJT-X usa un caracter de modo (a verificar contra `NetworkMessage.hpp`); `TimeMs` se calcula con `MarcaDeTiempo.TimeOfDay`, que depende del desfase de la fecha (debe ser UTC); `Status` envia `DeCall`, `DeGrid`, `DxCall` vacios, `Decoding` falso y `RxDF`/`TxDF` fijos en 1500; el latido envia version "1.0.0" y revision vacia.
- **Tests:** existen `EscritorMensajeWsjtxTests` y `LectorMensajeWsjtxTests`; no hay ningun test de `ServidorUdpWsjtx`.
- **Coloreado:** `ColoreadorIndicativos` tiene constantes para entidad nueva, sin confirmar y nuevo en banda que **no se usan**: devuelve `ColorCq` o `ColorPorDefecto`, con un comentario de que la consulta al logbook "se implementara cuando el repositorio sea async-friendly".
- **DXCC:** `CatalogoDxcc` (estatico, 685 lineas) da por prefijo la entidad, continente, zona CQ y zona ITU (una por entidad, sin tabla de excepciones; en paises grandes la zona real varia). `EstadisticasDxcc` y `EstadisticasAwards` (WAZ, WAS, VUCC, WAC) ya calculan sobre `IReadOnlyList<Qso>`.
- **Defecto verificado (para PRP 1 y su spec):** `DxccApiController` (linea 68) cuenta como "confirmado" a los contactos con `Sincronizado == true`, lo que es un indicador de sincronizacion con la web y no una confirmacion. El roster no debe heredar esa semantica: la etiqueta "ya confirmado" solo usa `RegistroConfirmacion` en estado Confirmado (la Fase 3 incluye un test que lo garantiza).
- **Nombres de confirmacion:** el PRP 1 ya resolvio la colision con una entidad nueva `RegistroConfirmacion`; siguen existiendo el record `ConfirmacionQso` de `Dominio/Dxcc` (premios) y otro `ConfirmacionQso` en `Dominio/Interfaces` (resultado de descarga). Este PRP no los usa: consume `RegistroConfirmacion` y `ConfirmacionesParaPremios`.
- **ADIF:** `GeneradorAdif` escribe `ADIF_VER` 3.1.4 fijo (`VersionAdif`); `ParserAdif`, `ConvertidorAdifQso` y la importacion `LogbookApiController.importar-adif` existen. Los cambios exactos de ADIF 3.1.5 respecto a 3.1.4 **no estan verificados** aqui; la Fase 7 los contrasta con la especificacion oficial.
- **Mapa:** `wwwroot/js/mapaQsos.js` (Servicio) usa Leaflet local, circulos maximos y capa de cuadriculas; el QTH propio esta fijo en Madrid ("configurable"). Existe tambien `mapa-contactos.js` en la Web. `lib/leaflet` esta en local.
- **Canal en vivo:** el hub `/hubs/decodificaciones` y `MensajeDecodificadoDto` (con `Localizador`, `IndicativoEmisor`) ya llevan las decodificaciones al navegador.
- **Qso:** guarda `LocalizadorContacto` pero no entidad ni zonas; se derivan por indicativo.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Rol UDP | Dos roles independientes y configurables: **emisor** (la app como "WSJT-X" hacia destinos) y **receptor** (la app como "GridTracker" de otras apps). El emisor usa puerto efimero y destinos unicast; multicast opcional |
| Destino por defecto | 127.0.0.1:2237; la difusion a la red es opcional y esta desactivada |
| Entrada por defecto | Receptor desactivado hasta que el usuario lo active; si se activa, escucha en loopback |
| Donde vive la logica de necesidades | Dominio y Aplicacion (puro y testeable), con un indice en memoria sobre el logbook |
| UI | Servicio web local (Razor + vanilla JS + hub existente) como principal; panel en Escritorio despues |
| Wavelog | Cliente HTTP propio; la clave en el almacen cifrado `IAlmacenCredenciales` (PRP 1, ya existente; nuevo valor `Wavelog` en `ServicioExterno`); estado por contacto en tabla nueva `EntregasQso` |
| Valores por defecto | Caducidad de roster 15 min; edad maxima del mapa 30 min; tolerancia de duplicado 5 min; reintentos de Wavelog 30 s a 15 min con maximo 8; limite de entrada UDP 100 datagramas por segundo y 2048 bytes por datagrama (valores iniciales a validar en la Fase 2; todos ajustables) |
| Estado de entrega | Tabla propia `EntregasQso`, no se reutiliza la del PRP 1 (una entrega a un log de terceros no es una confirmacion de la otra estacion) |
| Entidades y zonas | Se mantiene el catalogo; se anade carga opcional de un fichero de prefijos estandar con excepciones |
| Mapa | Leaflet local con capa de fondo local sencilla (contornos de paises incluidos en local; fuente y licencia del fichero de contornos **no verificadas**: la Fase 4 elige una de dominio publico o de licencia compatible y la anota en `NOTICES`, Art. 22); teselas en linea solo como opcion explicita del usuario (Art. 4) |
| N1MM+ | Emision y recepcion de los mensajes de contacto y de radio; los formatos exactos se fijan con ejemplos oficiales en la Fase 6 (no verificados aqui) |
| ADIF | Subir a 3.1.5 tras verificar el estandar; leer 3.1.x y versiones anteriores; conservar campos desconocidos |

### Arquitectura Afectada

- **Capa Dominio:** (se reutiliza `IAlmacenCredenciales` del PRP 1, ampliando `ServicioExterno` con `Wavelog`) `CategoriaNecesidad` y `NecesidadIndicativo` (records), `IIndiceLogbook`, `IEvaluadorNecesidades`, `EntregaQso` y `EstadoEntrega`, `ModificadorCq` (DX, POTA, SOTA, TEST).
- **Capa Aplicacion:** `EvaluadorNecesidades` (usa `CatalogoDxcc`, `EstadisticasAwards`), `IndiceLogbook` (se actualiza por eventos de contactos), `DetectorDuplicados` (indicativo, banda, modo, hora con tolerancia), casos de uso de entrega a destinos y de importacion con resumen.
- **Capa Infraestructura:** `ClienteWavelog` (HTTP, con `IHttpClientFactory` sin registrar la clave), `ParserN1mmXml` y `EmisorN1mm` (XML con `DtdProcessing.Prohibit` y `XmlResolver` nulo), `CargadorPrefijos` (fichero de prefijos estandar), `RepositorioEntregas`, `VigilanteCarpetaAdif`; `GeneradorAdif` y `ParserAdif` ampliados (version, campos desconocidos).
- **Infraestructura.Sqlite:** migracion EF para `EntregasQso` con SQL revisado (Art. 15).
- **Servicio:** `ServidorUdpWsjtx` reestructurado en `EmisorUdpWsjtx` y `ReceptorUdpWsjtx` (extienden, no borran: el actual se conserva hasta que los tests de la Fase 0 pasen sobre el nuevo); `Protocolo/` ampliado (Reply, Replay, Close, esquema 3, LoggedADIF, mensajes recibidos); `GrabadorUdp` y `ReproductorUdp`; hub de roster; controlador API y vistas Razor del roster, del mapa en vivo y del monitor; `ColoreadorIndicativos` se alimenta del evaluador.
- **Escritorio:** `PanelRosterViewModel` y vista Avalonia (Fase 3, tras la vista web).
- **Web publica:** sin cambios (el roster usa el equipo local; ADR-007).

### Modelo de Datos

Verificado contra `SCHEMA.md` (2026-06-12): no hay colision con `Qsos`, `Activaciones`, `usuarios`, `hilos_foro`, `respuestas_foro`, `claves_api`. `EntregasQso` entra en el contexto compartido `ContextoRadioAficionado`; no se fija `ToTable(...)` (ADR-008: SQLite deriva el nombre del `DbSet`, Postgres lo mapeara a snake_case si algun dia se migra). La Web no ejecuta `Migrate()`: Postgres no se ve afectado. Las fechas siguen como texto ISO "O" (deuda 🟡 de fechas).

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| EntregasQso | Id | guid, PK | Identificador |
| EntregasQso | QsoId | guid, FK a Qsos | Contacto |
| EntregasQso | Destino | texto, CHECK (Wavelog, N1mm, AdifUdp) | Destino externo |
| EntregasQso | Estado | texto, CHECK (Pendiente, Enviado, Rechazado, Duplicado) | Estado de entrega |
| EntregasQso | FechaEnvio | texto ISO "O", nulo | Fecha del envio |
| EntregasQso | Motivo | texto, nulo | Motivo del rechazo |
| EntregasQso | Intentos | entero | Numero de intentos |
| EntregasQso | (QsoId, Destino) | indice unico | Un registro por contacto y destino (idempotencia) |

La configuracion (destinos UDP, filtros, presets, avisos, carpeta vigilada) va a JSON local del Servicio con `ServicioConfiguracionJson`, sin base de datos (Art. 20). La direccion y la clave de Wavelog van al almacen cifrado.

### Integraciones

- Protocolo UDP de WSJT-X (esquema 2 y 3), para emitir y recibir. Referencia: `NetworkMessage.hpp` de WSJT-X (no verificado en esta sesion).
- API de Wavelog y Cloudlog por HTTPS: subida de contactos en ADIF por POST con JSON y validacion de la clave por una llamada de autenticacion (rutas y campos **no verificados**; se confirman contra la documentacion de la instancia del usuario en la Fase 5).
- Mensajes XML de N1MM Logger+ por UDP (contacto, reemplazo, borrado, radio); puertos y campos **no verificados**, se fijan con ejemplos oficiales en la Fase 6.
- ADIF por UDP y por carpeta vigilada; ajustes para Log4OM (puertos de entrada de ADIF y de WSJT-X **no verificados**; se documentan tras probar con Log4OM real o con la documentacion oficial).
- Fichero de prefijos estandar (cty.dat u otro de formato equivalente), elegido por el usuario; sin descarga automatica obligatoria.
- Paquetes: ninguno nuevo previsto (UDP, XML, HTTP y JSON son nativos de .NET); Leaflet ya es local.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros o configuracion invalidos (filtro, destino, puerto) | 400 | Campo y motivo |
| No autenticado / no autorizado | 401 / 403 | "No autorizado" |
| Destino, preset o contacto no encontrado | 404 | "No encontrado" |
| Subida ya en curso a ese destino | 409 | "Subida en curso" |
| Puerto UDP ocupado, instancia de Wavelog caida o sin respuesta | 503 | Causa y accion recomendada |
| Clave de Wavelog rechazada | 502 | "La instancia rechazo la clave" |
| Fichero ADIF o de prefijos invalido | 422 | Linea o campo y motivo |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin claves |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: la crea el primer PRP que se archive; seccion Modulos e Integraciones).

- **AÑADIDO:** `EvaluadorNecesidades`, `IndiceLogbook`, `DetectorDuplicados`, `ClienteWavelog`, `ParserN1mmXml`, `EmisorN1mm`, `CargadorPrefijos`, `VigilanteCarpetaAdif`, `EmisorUdpWsjtx`, `ReceptorUdpWsjtx`, `GrabadorUdp`, `ReproductorUdp`; entidad y tabla `EntregasQso`; ADR de interoperabilidad (roles emisor y receptor del UDP, seguridad de entrada y estado de entrega; numero = siguiente libre de `docs/adr` al archivar, porque ADR-012 a ADR-017 estan reclamados por varios PRP).
- **MODIFICADO:** `ServidorUdpWsjtx` (de un socket unico con difusion a dos roles con destinos); `ColoreadorIndicativos` (de colores fijos a alimentado por necesidades); `GeneradorAdif` (de 3.1.4 fijo a version vigente); `Protocolo/` (mas tipos de mensaje).
- **ELIMINADO:** nada. Si el emisor nuevo sustituye por completo al servidor actual, el borrado se propone en `PENDIENTES.md`, no se ejecuta (Regla 4).

Comprobacion de invariantes: la Web publica no recibe claves ni trafico UDP (ADR-007); el Dominio no depende de infraestructura; el UDP escucha solo en loopback por defecto; las claves de terceros nunca van a la Web. El receptor y el emisor son el unico punto de entrada de red nuevo y por eso pasan por `/project:seguridad` al cerrar las Fases 2 y 6.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/interoperabilidad.md` con el comportamiento actual; tests de caracterizacion de `ServidorUdpWsjtx` (hoy sin ninguno), `ColoreadorIndicativos`, `GeneradorAdif`, `ParserAdif` y `LogbookApiController.importar-adif`, que pasan antes de cambiar nada.

### Fase 1: Conformidad del UDP emisor
**Objetivo:** Que las aplicaciones de terceros puedan fiarse de lo que emitimos.
**Entregable:** `EmisorUdpWsjtx` con destinos configurables, puerto efimero, multicast opcional, cierre al apagar, aviso de contacto registrado y de contacto en ADIF, `Decode` y `Status` con campos correctos (modo, hora UTC, indicativo y cuadricula propios), negociacion de esquema, atencion real a `Clear`, `Replay`, `HaltTx`, `HighlightCallsign` y `FreeText` con comprobacion de origen autorizado para las ordenes que transmiten, cierre o marca del emisor en modo demo (PRP 19); validador de conformidad con 30 casos; monitor y diagnostico de UDP. Contraste con `NetworkMessage.hpp` y capturas.
**Depende de:** Fase 0

### Fase 2: UDP receptor
**Objetivo:** Traer a la app lo que hacen WSJT-X, JTDX y MSHV.
**Entregable:** `ReceptorUdpWsjtx` (desactivado por defecto, loopback, limites de tamano y frecuencia, validacion), decodificaciones al canal en vivo, contactos al logbook con `DetectorDuplicados`, grabador y reproductor de trafico, pruebas con datagramas hostiles. `/project:seguridad` al cierre.
**Depende de:** Fase 1

### Fase 3: Motor de necesidades y roster
**Objetivo:** Saber que aporta cada estacion y mostrarlo.
**Entregable:** `IndiceLogbook`, `EvaluadorNecesidades` con los 40 casos de prueba, `CargadorPrefijos`, modificadores de CQ, `ColoreadorIndicativos` alimentado, hub y vista Razor del roster con filtros, presets, alertas y responder (por la decodificacion propia o por UDP), `PanelRosterViewModel` y vista Avalonia, test que prueba que `Sincronizado` nunca produce la etiqueta "confirmado", estados vacio, carga y error (Art. 12), i18n, temas. El monitor y diagnostico de UDP de la Fase 1 tambien lleva su vista con estados vacio, carga y error.
**Depende de:** Fases 0 y 2

### Fase 4: Mapa en vivo
**Objetivo:** Ver las decodificaciones y cuadriculas.
**Entregable:** vista Razor y modulo JS del mapa (Leaflet local, capa de fondo local con fuente y licencia verificadas, colores por necesidad o banda, edad, trayectos, linea gris, QTH desde el localizador propio), con tema. Rendimiento con 500 estaciones.
**Depende de:** Fase 3

### Fase 5: Wavelog y Cloudlog
**Objetivo:** Subir contactos sin pasos manuales.
**Entregable:** `ClienteWavelog`, almacen cifrado de la clave, `EntregasQso` con migracion revisada y `SCHEMA.md`, subida incremental e idempotente con reintentos y circuit breaker (Art. 19), reenvio por rango de fechas, modo automatico opcional, panel de configuracion y estado, prueba con instancia falsa.
**Depende de:** Fase 0

### Fase 6: N1MM+
**Objetivo:** Intercambio en vivo con N1MM Logger+.
**Entregable:** `EmisorN1mm` y `ParserN1mmXml` con interpretacion segura, fixtures oficiales, deduplicacion, panel de ajustes. `/project:seguridad` al cierre.
**Depende de:** Fases 2 y 5

### Fase 7: ADIF y otros logs
**Objetivo:** Importar y exportar con cualquier programa.
**Entregable:** ADIF a la version vigente (tras verificar), campos desconocidos conservados, ajustes por programa (Log4OM, WSJT-X, N1MM+), carpeta vigilada, resumen de importacion, 30 ficheros de prueba.
**Depende de:** Fase 0

### Fase 8: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de interoperabilidad (siguiente numero libre), `docs/specs/interoperabilidad.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md, `PENDIENTES.md` con las pruebas reales por hacer (GridTracker, JTAlert, Wavelog, N1MM+, Log4OM).
**Depende de:** Fases 4, 6 y 7

---

## Pre-Mortem

1. **Riesgo tecnico:** nuestro emisor "conforme" no lo es para un cliente real (campos, orden, esquema, caracter de modo) y GridTracker o JTAlert lo ignoran sin avisar; o el receptor acepta un datagrama hostil y se cae.
2. **Riesgo funcional:** el roster marca como "entidad nueva" una que no lo es (prefijos especiales, zonas por excepcion) o deja sin marcar una que si lo es, y el usuario pierde un contacto valioso o confia mal en la herramienta.
3. **Riesgo operativo:** la subida a Wavelog duplica contactos o filtra la clave a los registros; el receptor y WSJT-X real registran el mismo contacto dos veces; o el puerto UDP queda abierto a la red sin que el usuario lo sepa.

**Mitigaciones:**
- Riesgo 1: contraste con `NetworkMessage.hpp` y capturas reales de WSJT-X como fixtures; validador de 30 casos; prueba manual con GridTracker y JTAlert anotada en `PENDIENTES.md`; entrada con limite de tamano y frecuencia, validacion por campo, tests de fuzzing con 200 datagramas y sin ejecutar nada del contenido; el servicio nunca muere por un datagrama.
- Riesgo 2: tabla de excepciones de prefijos cargable; etiqueta "zona no segura" y "entidad desconocida" en lugar de adivinar; 40 casos de prueba como criterio de cierre; el avisador solo suena con certeza y deja claro el origen del dato.
- Riesgo 3: indice unico `(QsoId, Destino)` y deteccion de "duplicado" en la respuesta; registro HTTP sin la clave con un test que falla si aparece; `DetectorDuplicados` en toda entrada (UDP, ADIF, N1MM+) con tolerancia de hora; escucha en loopback por defecto y aviso al abrir a la red, mostrado tambien en el monitor.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Filtros guardados como presets del roster (incorporado).
- Alertas sonoras y visuales por categoria de necesidad con limite por minuto (incorporado).
- Responder a una estacion con un clic, con la decodificacion propia o por UDP (incorporado).
- Monitor y diagnostico de UDP en vivo, copiable (incorporado).
- Tabla de prefijos actualizable desde un fichero estandar (incorporado).
- Reenvio por rango de fechas a Wavelog y estado visible por contacto (incorporado con el estado de entrega).
- Columnas del roster configurables y ordenables.

### Ronda 2 — Lo que se escapa a otros
- Compatibilidad simultanea con WSJT-X, JTDX y MSHV como fuentes (incorporado en el receptor).
- Modificadores de CQ (DX, POTA, SOTA, TEST, region) como filtro (incorporado).
- Carpeta vigilada de ADIF para loggers que solo escriben fichero (incorporado).
- Roster accesible con lectores de pantalla y anuncio opcional de estaciones necesarias.
- Listas de deseos personales por entidad, banda y modo (objetivos tipo reto).
- Marca de usuarios activos de LoTW y eQSL (listas publicas descargadas en local).
- Integracion con fldigi y otros por sus propios protocolos (no solo el UDP de WSJT-X).

### Ronda 3 — Lo que nadie ha pensado
- Grabar y reproducir el trafico UDP para pruebas y demostraciones sin radio (incorporado; se coordina con el PRP 19 de modo demo).
- Linea gris de dia y noche en el mapa (incorporado).
- Diagnostico del conflicto de puerto con propuesta de solucion (incorporado en el monitor).
- Negociacion de la version de esquema con cada cliente (incorporado en la Fase 1).
- Registro local auditable de todo lo enviado a terceros (que, cuando, a quien).
- Probabilidad de contacto combinando propagacion e IA (usa el analizador de propagacion existente) para priorizar estaciones.
- Roster con multiplicadores de concurso nuevos (usa el motor de concursos existente).

**Se incorporan al alcance:** presets, alertas, responder con un clic, monitor y diagnostico, prefijos actualizables, reenvio y estado por contacto, receptor para WSJT-X, JTDX y MSHV, modificadores de CQ, carpeta vigilada, grabar y reproducir, linea gris, negociacion de esquema (todos con su escenario en el Delta y su fase). **Pasan a PRP futuro (mapa):** usuarios de LoTW y eQSL, QRZ/HamQTH y listas de deseos personales (PRP 20 servicios en linea), roster accesible con anuncio por voz (PRP 16 accesibilidad), integracion con fldigi (PRP de interoperabilidad fase 2), columnas configurables (mejora de UI del propio roster, anotada en `DEUDA.md`), probabilidad con IA (PRP 7 calidad de decodificadores y propagacion), multiplicadores de concurso (PRP de concursos), registro auditable de lo enviado a terceros (PRP 16).

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios (necesidades, duplicados, protocolo, XML, ADIF) e integracion (UDP en loopback, Wavelog falso); `[Trait("Category", "Integration")]`; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/interoperabilidad.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI del Servicio; migracion aplicada; `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad` ejecutado tras las Fases 2 y 6; 0 claves en registros; UDP de entrada probado con datagramas hostiles.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de interoperabilidad, `PENDIENTES.md` con las pruebas reales.
- **Consistencia de nombrado** entre capas (Art. 23), i18n (Art. 1), temas (Regla 2), estados vacio, carga y error (Art. 12), degradacion elegante (Art. 19).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- El servidor UDP actual escucha y emite en el mismo puerto y difunde a la red: choca con las aplicaciones que escuchan ese puerto en el mismo equipo.
- `SerializarQsoLogged` y `SerializarAdif` existen pero no se llaman.
- `DxccApiController` usa `Sincronizado` como si fuera confirmado.

### Anti-Patrones Descubiertos
- Constantes de color y estados definidos y nunca usados (`ColoreadorIndicativos`).
- Un servicio en segundo plano que muere por una excepcion de red sin reintentar.

### Soluciones Utiles
- (pendiente)
