# PRP: Packet y APRS por radio (KISS, AGW, Direwolf, AX.25 basico, digipeater e iGate opcionales)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado reciba y envie APRS y paquetes de radio (packet) por su propio radio, usando un TNC fisico o un programa como Direwolf, y vea en la app las estaciones que oye por radio junto a las de Internet, sin depender de que haya conexion a la red.

## Por Que

| Problema | Solucion |
|----------|----------|
| El APRS de la app solo funciona por Internet: sin red no se ve nada y nada sale por radio | Conexion con un TNC fisico o con Direwolf para recibir y transmitir por radio |
| Las estaciones con identificador de variante (por ejemplo, un indicativo seguido de -9) se descartan al leerlas, y son la mayoria en APRS | Lectura correcta de todos los indicativos con variante |
| Los trackers de radio usan un formato de posicion comprimido (Mic-E) que la app no entiende | Lectura de Mic-E, meteorologia, estado, telemetria y confirmaciones de mensajes |
| Los mensajes APRS enviados no se confirman ni se repiten: no se sabe si llegaron | Mensajes con numero, confirmacion y reintentos, con estado visible |
| Quien tiene un TNC o Direwolf no puede aprovecharlo desde esta app | Conexion por TCP o por puerto serie, con prueba y diagnostico |
| No hay pasarela entre la radio y la red APRS ni retransmision | iGate y digipeater opcionales, desactivados por defecto, con avisos y limites |
| El usuario no tiene modo de ver lo que pasa en el aire ni de probarlo sin radio | Monitor de tramas en vivo y reproduccion de capturas |
| Transmitir por radio exige cuidado legal y de etiqueta | Limites de baliza, aviso por pais y registro de todo lo transmitido |

## Criterios de Exito

- [ ] El 100 % de 60 tramas APRS de referencia (posicion normal y comprimida, Mic-E, mensaje, confirmacion, objeto, elemento, meteorologia, estado, telemetria) se interpreta correctamente, incluidas las de estaciones con identificador de variante.
- [ ] Una trama recibida por radio aparece en la lista y en el mapa en menos de 2 s.
- [ ] La conversion de una trama a su forma de radio y de vuelta devuelve el 100 % de los campos en 50 casos (incluidas rutas con repetidores y marcas de repetido).
- [ ] Un mensaje APRS enviado se reintenta hasta recibir confirmacion o agotar sus intentos, y el estado queda visible en el 100 % de los casos de prueba.
- [ ] Tras perder la conexion con el TNC, la app reconecta sola en menos de 30 s o avisa de por que no puede.
- [ ] 0 transmisiones por radio sin que el usuario haya activado la transmision y confirmado el aviso legal.
- [ ] Una baliza nunca se emite con un intervalo menor que el minimo configurado (por defecto 10 min).
- [ ] 0 apariciones del codigo de acceso de APRS-IS en los registros de la aplicacion.
- [ ] El iGate no pasa a Internet el 100 % de las tramas marcadas como no pasables en 20 casos de prueba.

**Criterios como escenario:**

- [ ] **CUANDO** el TNC entrega una trama de radio **ENTONCES** se interpreta y se muestra marcada como "por radio".
- [ ] **CUANDO** la misma estacion llega por radio y por Internet **ENTONCES** se muestra una sola vez, indicando ambas fuentes.
- [ ] **CUANDO** se pierde la conexion con el TNC **ENTONCES** se intenta reconectar y se avisa si no es posible.
- [ ] **CUANDO** el usuario envia un mensaje y no llega confirmacion **ENTONCES** se reintenta y, al agotar los intentos, queda "sin confirmar".
- [ ] **CUANDO** la transmision esta desactivada **ENTONCES** la app solo escucha y ninguna accion transmite.

## Restricciones

- La transmision por radio, la baliza, el digipeater y el iGate estan desactivados por defecto y solo se activan por decision expresa del usuario, con aviso legal.
- Todo lo transmitido queda registrado localmente (que, cuando y por que ruta).
- Los codigos de acceso a servicios (APRS-IS) y las claves permanecen en el equipo del usuario, cifrados; no se envian a la web publica.
- La web publica no se conecta a ningun TNC (el hardware es local; ADR-007).
- Direwolf, si se usa, es un programa externo de terceros, aislado como proceso y con su licencia (GPL) respetada; la app no lo incluye en su codigo.
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5): el APRS por Internet sigue funcionando como hoy.
- Debe funcionar en Windows; Linux y macOS como plataformas secundarias.

## Dependencias

- El APRS por Internet existente y su lector de paquetes.
- El PRP 3 de control de radio (el PTT y el reparto del radio entre aplicaciones) para quien use Direwolf con el mismo radio de la estacion.
- El almacen de credenciales cifradas del PRP 1 (`IAlmacenCredenciales`, ya existe en `Dominio/Interfaces`; se anade `AprsIs` al enumerado `ServicioExterno`, hoy LoTW, EQsl, ClubLog y QslPapel).
- El sistema de temas del PRP 2 para las pantallas nuevas.
- Un TNC fisico, o Direwolf u otro TNC por software, y un radio con tarjeta de sonido o interfaz (prueba real con hardware: manual del usuario).

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre el panel de Packet y APRS, elige el tipo de conexion (TNC por red, TNC por puerto serie o AGW) e indica direccion o puerto.
2. Pulsa "Probar": ve si hay conexion, si llegan tramas y, si no, que corregir.
3. Con la conexion activa, ve las tramas llegar en el monitor, y las estaciones aparecen en la lista y en el mapa, marcadas como "por radio" o "por Internet".
4. Lee y escribe mensajes APRS; cada mensaje saliente muestra su estado (enviando, confirmado, sin confirmar).
5. Si quiere, activa la transmision: confirma el aviso legal, configura su baliza (posicion, comentario, intervalo, ruta) y, opcionalmente, el digipeater o el iGate.
6. Consulta el registro de lo transmitido y exporta lo recibido a un fichero.

### Casos Limite

- Si el TNC o Direwolf no esta en marcha: se explica como iniciarlo y se reintenta con espera creciente.
- Si el usuario elige un puerto serie que otro programa tiene abierto: se avisa de que esta ocupado.
- Si llega una trama truncada o con campos invalidos: se descarta, se cuenta y se ve en el monitor.
- Si la posicion de una estacion es invalida o esta fuera de rango: se muestra la estacion sin colocarla en el mapa.
- Si el indicativo propio no esta configurado: no se permite transmitir y se explica por que.
- Si la banda o la frecuencia del radio no permite packet segun el plan de bandas de la region: se avisa antes de transmitir.
- Si el usuario activa el iGate sin conexion a Internet: se explica que hace falta y no se activa.

---

## Delta de Especificacion

> La spec viva `docs/specs/packet-aprs.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual del APRS por Internet antes de cambiar nada.

**Spec viva afectada:** `docs/specs/packet-aprs.md`

### AÑADIDO

#### Requisito: Conexion con un TNC por red o por puerto serie
El sistema DEBE conectarse a un TNC mediante el protocolo KISS por red o por puerto serie, reconectar solo ante una caida y mostrar el estado de la conexion.

- **CUANDO** el usuario conecta con un TNC por red **ENTONCES** el estado pasa a "conectado" y empiezan a llegar las tramas.
- **CUANDO** se pierde la conexion **ENTONCES** se reintenta con espera creciente y con tope y se muestra el estado.
- **CUANDO** el puerto serie esta ocupado **ENTONCES** se avisa con la causa y no se bloquea la aplicacion.

#### Requisito: Conexion con un TNC compatible con AGW
El sistema DEBE conectarse a un programa compatible con el protocolo AGW por red, recibir tramas monitorizadas, enviar tramas de informacion y abrir conexiones de packet.

- **CUANDO** el usuario conecta por AGW **ENTONCES** ve los puertos disponibles del TNC y elige uno.
- **CUANDO** el usuario envia una trama de informacion por AGW **ENTONCES** el TNC la transmite por el puerto elegido.
- **CUANDO** el TNC no responde en el tiempo limite **ENTONCES** se muestra "sin respuesta" y se ofrece reintentar.

#### Requisito: Conversion de tramas de radio
El sistema DEBE convertir las tramas de radio a su forma de texto de APRS y de vuelta, conservando origen, destino, ruta con sus marcas de repetido, y datos.

- **CUANDO** llega una trama de radio con ruta de repetidores **ENTONCES** se obtiene el texto APRS con la ruta y las marcas de repetido correctas.
- **CUANDO** el usuario envia un paquete **ENTONCES** se codifica a una trama de radio valida que otro TNC decodifica.
- **CUANDO** una trama esta truncada **ENTONCES** se descarta y se cuenta.

#### Requisito: Lectura de indicativos con variante
El sistema DEBE aceptar como origen y destino los indicativos con identificador de variante (por ejemplo, -9) y los nombres validos de APRS que no son indicativos.

- **CUANDO** llega un paquete de una estacion con variante **ENTONCES** se interpreta y se muestra con su variante.
- **CUANDO** el origen no es un nombre valido de APRS **ENTONCES** el paquete se descarta y se cuenta.
- **CUANDO** el logbook valida un indicativo de contacto **ENTONCES** sigue aplicando el patron estricto de siempre (la variante solo se admite en APRS).

#### Requisito: Lectura ampliada de APRS
El sistema DEBE interpretar las posiciones normales, comprimidas y Mic-E, los mensajes y sus confirmaciones, los objetos y elementos, la meteorologia, el estado y la telemetria.

- **CUANDO** llega una posicion Mic-E **ENTONCES** se obtienen coordenadas, rumbo, velocidad y estado.
- **CUANDO** llega una confirmacion o un rechazo de mensaje **ENTONCES** se asocia al mensaje enviado.
- **CUANDO** llega un informe de meteorologia **ENTONCES** se muestran sus valores con las unidades del usuario.
- **CUANDO** el formato es desconocido **ENTONCES** se muestra como texto crudo sin perderlo.

#### Requisito: Estaciones por radio y por Internet unificadas
El sistema DEBE mostrar las estaciones oidas por radio y por Internet en una sola lista y un solo mapa, indicando la fuente y sin duplicarlas.

- **CUANDO** una estacion llega por radio **ENTONCES** se marca "por radio".
- **CUANDO** la misma estacion llega por las dos vias **ENTONCES** aparece una vez con ambas fuentes.
- **CUANDO** el usuario filtra por "solo radio" **ENTONCES** se ocultan las que solo llegaron por Internet.

#### Requisito: Mensajes APRS con confirmacion y reintentos
El sistema DEBE numerar los mensajes enviados, esperar su confirmacion, reintentar con intervalos crecientes y mostrar su estado.

- **CUANDO** se envia un mensaje **ENTONCES** queda "enviando" y pasa a "confirmado" al recibir la confirmacion.
- **CUANDO** se agotan los reintentos sin confirmacion **ENTONCES** queda "sin confirmar".
- **CUANDO** llega un mensaje dirigido al usuario **ENTONCES** se envia la confirmacion y se avisa.

#### Requisito: Baliza propia con limites
El sistema DEBE emitir la posicion del usuario de forma periodica con comentario, simbolo y ruta configurables, con un intervalo minimo y sin emitir si la transmision esta desactivada.

- **CUANDO** la baliza esta activa **ENTONCES** se emite con el intervalo configurado.
- **CUANDO** el intervalo configurado es menor que el minimo **ENTONCES** se aplica el minimo y se avisa.
- **CUANDO** la transmision esta desactivada **ENTONCES** no se emite ninguna baliza.

#### Requisito: Privacidad de la posicion
El sistema DEBE permitir emitir la posicion con precision reducida (ambiguedad) en vez de la exacta.

- **CUANDO** el usuario elige precision reducida **ENTONCES** la posicion emitida oculta los digitos menos significativos.

#### Requisito: Transmision controlada y auditada
El sistema DEBE exigir la activacion expresa de la transmision, mostrar un aviso legal por region, comprobar el plan de bandas y registrar cada trama transmitida.

- **CUANDO** el usuario activa la transmision **ENTONCES** debe confirmar el aviso legal antes de que se transmita nada.
- **CUANDO** se transmite una trama **ENTONCES** queda en el registro con fecha, ruta y contenido.
- **CUANDO** la frecuencia del radio esta fuera del plan de bandas de la region **ENTONCES** se avisa y no se transmite sin confirmacion.

#### Requisito: Reserva de transmision para otras funciones
El sistema DEBE permitir que otra funcion de la app (por ejemplo, el correo por packet) reserve el enlace de transmision, pausando mientras tanto la baliza, el digipeater y las respuestas del iGate.

- **CUANDO** otra funcion reserva la transmision **ENTONCES** la baliza, el digipeater y las respuestas del iGate quedan en pausa y se muestra quien tiene la reserva.
- **CUANDO** la reserva se libera o agota su tiempo maximo **ENTONCES** se reanudan solas, sin emitir de golpe las balizas atrasadas.
- **CUANDO** dos funciones piden la reserva a la vez **ENTONCES** solo se concede a una y la otra recibe "ocupado" con el nombre del propietario.

#### Requisito: Digipeater opcional
El sistema DEBE retransmitir tramas ajenas segun las reglas de ruta de APRS solo si el usuario lo activa, evitando bucles y repeticiones.

- **CUANDO** el digipeater esta activo y llega una trama con ruta aplicable **ENTONCES** se retransmite una vez con la ruta actualizada.
- **CUANDO** llega una trama ya retransmitida en los ultimos 30 s **ENTONCES** no se repite.
- **CUANDO** la trama ya incluye el indicativo propio como repetidor usado **ENTONCES** no se retransmite.
- **CUANDO** el digipeater esta desactivado **ENTONCES** nunca se retransmite nada.

#### Requisito: iGate opcional entre radio e Internet
El sistema DEBE pasar a Internet las tramas oidas por radio que sean pasables y, hacia la radio, solo los mensajes dirigidos a estaciones oidas localmente, solo si el usuario lo activa y tiene credenciales validas.

- **CUANDO** el iGate esta activo y llega por radio una trama pasable **ENTONCES** se envia a Internet marcada como pasada por esta estacion.
- **CUANDO** la trama esta marcada como no pasable **ENTONCES** no se pasa.
- **CUANDO** llega de Internet un mensaje para una estacion oida por radio en los ultimos 30 min **ENTONCES** se transmite por radio.
- **CUANDO** llega de Internet un mensaje para una estacion no oida localmente **ENTONCES** no se transmite.

#### Requisito: Monitor de tramas y registro
El sistema DEBE mostrar las tramas recibidas y transmitidas en vivo, con filtros, y guardarlas en un registro rotativo exportable.

- **CUANDO** el usuario abre el monitor **ENTONCES** ve las tramas en vivo con hora, origen, destino, ruta y contenido.
- **CUANDO** el registro supera el tamano configurado **ENTONCES** rota y se conserva el numero de ficheros elegido.

#### Requisito: Credenciales protegidas
El sistema DEBE guardar el codigo de acceso de APRS-IS cifrado en el equipo del usuario y no escribirlo en registros.

- **CUANDO** el usuario guarda el codigo **ENTONCES** se almacena cifrado.
- **CUANDO** la app registra el inicio de sesion en APRS-IS **ENTONCES** el registro no contiene el codigo.

#### Requisito: Presets de frecuencia por region
El sistema DEBE ofrecer frecuencias de APRS segun la region del usuario y mostrar un aviso si el radio esta en otra.

- **CUANDO** el usuario elige su region **ENTONCES** se propone la frecuencia de APRS de esa region.
- **CUANDO** la frecuencia del radio no coincide con la de la region **ENTONCES** se muestra un aviso informativo.

#### Requisito: Reproduccion de capturas sin radio
El sistema DEBE reproducir capturas de tramas guardadas como si llegaran por radio, para pruebas y demostraciones.

- **CUANDO** el usuario reproduce una captura **ENTONCES** las estaciones aparecen con sus tiempos relativos originales.
- **CUANDO** la captura contiene lineas invalidas **ENTONCES** se omiten y se cuentan.

#### Requisito: Seguridad de la entrada de tramas
El sistema DEBE limitar el tamano y la frecuencia de las tramas aceptadas, validar sus campos y no ejecutar nada a partir de su contenido.

- **CUANDO** llega una trama mayor que el tamano maximo **ENTONCES** se descarta.
- **CUANDO** llegan mas tramas por segundo que el limite **ENTONCES** se descartan las sobrantes y se cuentan.

#### Requisito: Gestion opcional de Direwolf
El sistema DEBE permitir lanzar y vigilar Direwolf como proceso externo a partir de una configuracion generada, sin incluirlo, sin descargarlo automaticamente y con limpieza de procesos huerfanos.

- **CUANDO** el usuario indica la ruta de Direwolf y lo inicia **ENTONCES** la app lo lanza y muestra su estado y su salida.
- **CUANDO** se cierra la app **ENTONCES** el proceso de Direwolf termina con ella.
- **CUANDO** Direwolf cae en bucle **ENTONCES** se detienen los reinicios tras el limite y se avisa.
- **CUANDO** la ruta indicada no es un ejecutable valido **ENTONCES** se explica y no se lanza nada.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **APRS actual:** solo existe APRS-IS por TCP. `ClienteAprsIs` (`src/RadioAficionado.Infraestructura/Aprs/ClienteAprsIs.cs`) implementa `IServicioAprs` (`PaqueteRecibido`, `EstaConectado`, `ConectarAsync`, `DesconectarAsync`, `EnviarPosicionAsync`, `EnviarMensajeAsync`). Lee lineas de texto con `ParserAprs.ParsearPaquete` y emite el evento.
- **Defecto verificado (leyendo `Indicativo.cs`):** el patron de `Indicativo` es `^[A-Z0-9]{1,3}[0-9][A-Z0-9]{0,3}[A-Z](/[A-Z0-9]+)?$` y no admite guion; `ParserAprs.ParsearPaquete` construye `new Indicativo(origenTexto)` y devuelve `null` si falla. Cualquier paquete de una estacion con variante (EA4ABC-9) se descarta, y los nombres que no son indicativos tambien (verificado en `ParserAprs.cs`, lineas 81 a 87; ya registrado en `DEUDA.md`). El test existente `ParserAprsTests` solo usa indicativos sin variante. `PaqueteAprs` lo usan `IServicioAprs`, `ClienteAprsIs`, `ParserAprs`, `PanelAprsViewModel`, `TipoPaqueteAprs` y `ParserAprsTests` (verificado por busqueda en `src` y `tests`).
- **Mensajes:** `EnviarMensajeAsync` incrementa un contador local y envia sin esperar confirmacion; no hay reintentos ni recepcion de confirmaciones; el contador se reinicia al conectar. `ParsearMensaje` tambien exige un `Indicativo` valido como destinatario.
- **Ruta fija:** `EnviarPosicionAsync` y `EnviarMensajeAsync` usan `APRS,TCPIP*`, valido para APRS-IS pero no para radio (la ruta de radio es WIDEn-N u otra).
- **Lectura:** `ParserAprs` interpreta posicion normal y comprimida, mensaje y objeto; `IdentificarTipoPaquete` clasifica por el primer caracter. No lee Mic-E, meteorologia, estado ni telemetria en detalle, ni confirmaciones. `CalcularPasscode` existe (necesario para el iGate).
- **UI:** `PanelAprsViewModel` y `PanelAprs` en Escritorio y una mencion en `Views/Operacion/Herramientas.cshtml` del Servicio; no hay controlador API de APRS en el Servicio ni mapa de APRS en la web local.
- **Serie:** `System.IO.Ports` ya esta en `Nativo.Rig` (`ClienteCatSerial`, `ConfiguracionPuertoSerie`), reutilizable como patron para un TNC serie.
- **Conocimiento previo no verificado en esta sesion** (se contrasta con la documentacion oficial en la Fase 1): KISS delimita con FEND 0xC0 y escapa con FESC 0xDB (TFEND 0xDC, TFESC 0xDD); el primer byte lleva el puerto en el nibble alto y la orden en el bajo (0 = datos); una trama AX.25 de informacion no numerada lleva direcciones de 7 bytes (indicativo desplazado un bit a la izquierda, byte de variante con la marca de repetido), control 0x03 y PID 0xF0. Direwolf escucha por defecto KISS en el puerto TCP 8001 y AGW en el 8000; el protocolo AGW usa una cabecera de 36 bytes. La frecuencia de APRS es 144,800 MHz en la region 1 y 144,390 MHz en Norteamerica. Direwolf usa licencia GPL. Banderas de linea de comandos y claves de configuracion de Direwolf: **no verificadas**.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Transportes | KISS por TCP, KISS por puerto serie y AGW por TCP, detras de una misma abstraccion de enlace |
| Direwolf | Por defecto, conectar a uno ya en marcha; gestion del proceso como opcion (Fase 6) |
| Modo conectado de packet | Solo a traves de AGW (el TNC lleva la maquina de estados); por KISS solo tramas de informacion no numeradas. El modo conectado por KISS pasa a PRP futuro |
| Parser | Se reutiliza `ParserAprs` y se amplia; el texto de entrada es el formato de texto de APRS, al que se convierte la trama de radio |
| Variante e identificadores | **No se modifica `Indicativo`** (el logbook, la normativa y la validacion de contactos siguen exigiendo el patron estricto sin guion). Se crea el objeto de valor `IdentificadorAprs` (indicativo base o nombre libre de APRS, mas variante 0 a 15 y marca de repetido), que usan `PaqueteAprs` (origen y destino) y los destinatarios de mensajes. Los alfanumericos de variante que admite APRS-IS fuera de 0 a 15 **no estan verificados**; la Fase 2 los contrasta con la especificacion de APRS |
| Compatibilidad de `PaqueteAprs` | El campo nuevo de fuente se anade como parametro opcional con valor por defecto `Internet`; no se borra ni se renombra nada y los tests existentes siguen compilando sin cambios (Art. 5); el tipo de origen y destino pasa a `IdentificadorAprs` con conversion desde `Indicativo`, y los usos listados en los hallazgos se adaptan en la Fase 2 |
| Paquete y proyecto del enlace serie | `ClienteKissSerie` va en un proyecto nuevo `RadioAficionado.Nativo.Packet` (ADR-006: I/O de bajo nivel aislado, solo implementa `IEnlaceTnc` de Dominio) con `System.IO.Ports`, ya usado en `Nativo.Rig`; la Fase 1 re-verifica vulnerabilidades del paquete (Art. 22). `ClienteKissTcp` y `ClienteAgw` van en Infraestructura (solo sockets) |
| Valores por defecto | Reconexion con espera 1, 2, 4, 8 s y tope de 15 s (de modo que la reconexion o el aviso ocurre en menos de 30 s); tamano maximo de trama 1024 bytes y limite de 50 tramas por segundo en la entrada (valores iniciales a validar en la Fase 2, ajustables); retencion del registro de tramas 5 ficheros de 5 MB |
| Interfaz | Un solo `IServicioAprs` para las dos fuentes (`ClienteAprsRf` implementa la misma interfaz) y un concentrador que une y deduplica |
| Datos | Sin base de datos nueva (Art. 20): configuracion y mensajes APRS en JSON local; registro de tramas como texto rotativo |
| Credenciales | Codigo de APRS-IS en el almacen cifrado del PRP 1 (`IAlmacenCredenciales`, valor `AprsIs`); `CalcularPasscode` ya existe en `ParserAprs` (verificado) |
| Reserva de transmision | `ControladorTransmision` ofrece un contrato de reserva (`IReservaTransmision`) con propietario nombrado: mientras otra funcion (por ejemplo, el correo por packet del PRP 14) la tiene, baliza, digipeater y respuestas del iGate quedan en pausa y se reanudan al liberarla; la reserva se libera sola al agotar su tiempo maximo |
| UI | Servicio web local (Razor + vanilla JS + Leaflet local) y ampliacion del panel de Escritorio |
| Transmision | Desactivada por defecto, aviso legal por region, registro auditado, baliza minima 10 min |
| Modem propio | No en este PRP: un modem AFSK de 1200 baudios propio, para recibir APRS sin TNC desde el audio del radio, pasa a PRP futuro |

### Arquitectura Afectada

- **Capa Dominio:** `TramaAx25` y `DireccionAx25` (records), `FuentePaquete` (Radio, Internet), `IEnlaceTnc` (conectar, enviar trama, trama recibida, estado), `EstadoMensajeAprs`, `ConfiguracionTnc`, `IGestorProcesoTnc`. `PaqueteAprs` gana el campo de fuente (cambio de record, ver Delta de arquitectura).
- **Capa Aplicacion:** `ConcentradorAprs` (une fuentes, deduplica, mantiene estaciones con caducidad), `GestorMensajesAprs` (numeracion, confirmacion, reintentos), `ServicioBaliza`, `ServicioDigipeater`, `ServicioIgate` (reglas de paso), `ControladorTransmision` (aviso legal, plan de bandas, auditoria).
- **Capa Infraestructura:** `Packet/CodificadorKiss`, `Packet/ClienteKissTcp`, `Packet/ClienteKissSerie`, `Packet/ClienteAgw`, `Packet/ConversorAx25` (trama a texto APRS y de vuelta), `Aprs/ClienteAprsRf : IServicioAprs`, `Packet/GestorProcesoDirewolf` (`ProcessStartInfo.ArgumentList`, ejecutable elegido por el usuario, objeto de trabajo, circuit breaker), `Packet/GrabadorTramas`, `Packet/ReproductorTramas`; `ParserAprs` ampliado (variante, Mic-E, meteorologia, estado, telemetria, confirmaciones).
- **Servicio:** controlador API y vistas Razor de Packet y APRS (lista, mapa, mensajes, monitor, transmision), hub de tramas, tarea en segundo plano de baliza y reintentos.
- **Escritorio:** `PanelAprsViewModel` ampliado con la fuente, el monitor y los mensajes.
- **Web publica:** sin cambios.
- **Mobile:** sin cambios (Bluetooth KISS pasa a PRP 9).

### Modelo de Datos

Sin cambios en base de datos (Art. 20); `SCHEMA.md` no se toca. La configuracion (`packet.json`) y los mensajes APRS (`mensajes-aprs.json`, escritura atomica) viven en la carpeta local del Servicio, como `perfiles-radio.json` del PRP 3. El registro de tramas es un fichero de texto rotativo en la misma carpeta, con tamano y numero de ficheros configurables. Si el volumen de mensajes creciera, se valoraria una tabla en el contexto SQLite en otro PRP.

### Integraciones

- TNC con KISS por TCP o serie (por ejemplo, Direwolf o un TNC fisico) y con AGW por TCP (Direwolf u otro compatible).
- APRS-IS (ya existente) para el iGate y para el iGate inverso restringido.
- Direwolf como proceso opcional (GPL, aislado; la gestion del PTT con el radio de la estacion se coordina con el PRP 3, que lo comparte por `rigctld`; forma exacta **no verificada**).
- Plan de bandas por region ya existente (ADR-003) para el aviso previo a transmitir.
- Paquetes: `System.IO.Ports` (ya usado en `Nativo.Rig`; aqui en el proyecto nuevo `Nativo.Packet`, ADR-006); sin otros nuevos (Art. 22).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Configuracion invalida (direccion, puerto, intervalo) | 400 | Campo y motivo |
| No autenticado / no autorizado | 401 / 403 | "No autorizado" |
| Estacion o mensaje no encontrado | 404 | "No encontrado" |
| Transmision ya en curso o baliza duplicada | 409 | "Operacion en curso" |
| TNC sin conexion, puerto ocupado, Direwolf caido | 503 | Causa y accion recomendada |
| Transmision no permitida (desactivada, sin aviso aceptado, fuera de banda) | 403 | Motivo y como habilitarla |
| Codigo de APRS-IS rechazado | 502 | "El servidor rechazo las credenciales" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId, sin codigos |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea o amplia al archivar; secciones Modulos e Integraciones).

- **AÑADIDO:** proyecto `RadioAficionado.Nativo.Packet` (enlace serie), `IdentificadorAprs`, `IReservaTransmision`, `IEnlaceTnc`, `CodificadorKiss`, `ClienteKissTcp`, `ClienteKissSerie`, `ClienteAgw`, `ConversorAx25`, `ClienteAprsRf`, `ConcentradorAprs`, `GestorMensajesAprs`, `ServicioBaliza`, `ServicioDigipeater`, `ServicioIgate`, `ControladorTransmision`, `GestorProcesoDirewolf`, `GrabadorTramas`, `ReproductorTramas`; ADR de packet y APRS (enlace unico para APRS por radio y por Internet, transmision opt-in, reserva y auditoria; numero = siguiente libre de `docs/adr` al archivar, porque ADR-012 a ADR-017 estan reclamados por varios PRP).
- **MODIFICADO:** `ParserAprs` (acepta variante y nombres validos de APRS, mas tipos de paquete); `PaqueteAprs` (campo de fuente opcional con valor por defecto, y origen y destino de tipo `IdentificadorAprs`; los usos actuales se adaptan y ningun test se borra); `Indicativo` NO se modifica; `ClienteAprsIs` (la ruta y la confirmacion de mensajes pasan a un gestor comun; el comportamiento por Internet se conserva).
- **ELIMINADO:** nada.

Comprobacion de invariantes: Dominio sin dependencias de infraestructura (las interfaces estan en Dominio); la Web publica no accede a hardware ni a TNC (ADR-007); el proceso externo se aisla como en ADR-006 y el PRP 3; sin SQL concatenado; ninguna transmision sin activacion expresa. Se revisa con `/project:seguridad` al terminar la Fase 6 (proceso externo, digipeater e iGate).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7).
**Entregable:** `docs/specs/packet-aprs.md` con el comportamiento actual del APRS por Internet; tests de caracterizacion de `ClienteAprsIs` (contra un servidor falso en loopback) y ampliacion de los de `ParserAprs` (con un test que reproduce el descarte de estaciones con variante); todos pasan antes de cambiar nada.

### Fase 1: Enlaces KISS y AGW
**Objetivo:** Hablar con un TNC.
**Entregable:** `CodificadorKiss` (con escapes y tramas partidas), `ClienteKissTcp`, `ClienteKissSerie` (en `Nativo.Packet`), `ClienteAgw`, reconexion con circuit breaker (Art. 19), prueba y diagnostico de conexion, TNC falso en tests; protocolo contrastado con la documentacion oficial.
**Depende de:** Fase 0

### Fase 2: AX.25 y parser ampliado
**Objetivo:** Entender lo que llega por radio.
**Entregable:** `IdentificadorAprs`, adaptacion de `PaqueteAprs` y de sus usos, `ConversorAx25`, `ParserAprs` con variante, Mic-E, meteorologia, estado, telemetria y confirmaciones; 60 tramas de referencia y 50 casos de conversion; limites de tamano y frecuencia.
**Depende de:** Fase 1

### Fase 3: Concentrador y panel
**Objetivo:** Ver radio e Internet juntos.
**Entregable:** `ClienteAprsRf`, `ConcentradorAprs`, panel Razor y vista de Escritorio (lista, mapa con Leaflet local, filtros por fuente, monitor de tramas, registro rotativo), presets de frecuencia por region, estados vacio, carga y error (Art. 12), i18n, temas.
**Depende de:** Fase 2

### Fase 4: Mensajes con confirmacion
**Objetivo:** Mensajeria fiable.
**Entregable:** `GestorMensajesAprs` con numeracion, confirmacion, reintentos y estado; bandeja de mensajes; aviso de mensajes dirigidos al usuario.
**Depende de:** Fase 3

### Fase 5: Transmision, baliza y privacidad
**Objetivo:** Transmitir con seguridad.
**Entregable:** `ControladorTransmision` (activacion, aviso legal por region, plan de bandas, registro auditado, reserva de transmision `IReservaTransmision` para otras funciones), `ServicioBaliza` con intervalo minimo, ambiguedad de posicion, codigo de APRS-IS cifrado.
**Depende de:** Fase 4

### Fase 6: Digipeater, iGate y Direwolf gestionado
**Objetivo:** Pasarela y retransmision opcionales.
**Entregable:** `ServicioDigipeater` y `ServicioIgate` con las reglas de paso y los limites; `GestorProcesoDirewolf` con configuracion generada, limpieza de huerfanos y circuit breaker; reproductor de capturas; `/project:seguridad` al cierre.
**Depende de:** Fase 5

### Fase 7: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de packet y APRS (siguiente numero libre), `docs/specs/packet-aprs.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, `PENDIENTES.md` con la prueba real con TNC o Direwolf y radio.
**Depende de:** Fase 6

---

## Pre-Mortem

1. **Riesgo tecnico:** el codificador de tramas o el protocolo AGW no coincide con lo que espera el TNC real (escapes, byte de variante, cabecera) y la app transmite tramas que nadie decodifica o interpreta mal las recibidas.
2. **Riesgo funcional:** una baliza, un digipeater o un iGate mal configurados saturan la frecuencia o crean bucles, o el usuario transmite sin darse cuenta de las obligaciones de su licencia o de su pais.
3. **Riesgo operativo:** Direwolf y la app se disputan la tarjeta de sonido o el radio; o el proceso de Direwolf queda huerfano o en bucle de reinicios; o el APRS por Internet deja de funcionar al cambiar `PaqueteAprs`.

**Mitigaciones:**
- Riesgo 1: protocolo contrastado con la documentacion oficial de KISS, AX.25 y AGW; tramas de referencia reales como fixtures; TNC falso en tests; conversion de ida y vuelta con 50 casos; prueba real anotada en `PENDIENTES.md`.
- Riesgo 2: todo desactivado por defecto; aviso legal por region y activacion expresa; intervalo minimo de baliza, deduplicacion a 30 s y limite de tramas por minuto en digipeater e iGate; reglas de no pasar tramas marcadas; registro de todo lo transmitido; el plan de bandas se consulta antes de transmitir (ADR-003).
- Riesgo 3: la documentacion y el panel avisan de que el dispositivo de audio solo lo abre una aplicacion (con dos tarjetas o con un TNC con su propio audio no hay conflicto) y, con Direwolf, el radio se comparte por el PRP 3; el gestor usa un objeto de trabajo para que el hijo muera con el padre, limpia huerfanos al arrancar y corta el bucle con circuit breaker; los tests de caracterizacion de la Fase 0 protegen el APRS por Internet.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Confirmacion y reintentos de mensajes (incorporado).
- Monitor de tramas en vivo y registro rotativo exportable (incorporado).
- Frecuencias de APRS por region con aviso (incorporado).
- Lectura de Mic-E, meteorologia, estado y telemetria (incorporado).
- Exportar las estaciones oidas a GPX y KML.
- Alarma cuando una estacion elegida (amigo, repetidor, satelite) aparece o deja de aparecer.

### Ronda 2 — Lo que se escapa a otros
- Servidor KISS para compartir nuestro TNC con otros programas (Xastir, YAAC, APRSdroid).
- TNC Bluetooth en el movil (por ejemplo, TNC de bolsillo) en la app movil.
- Estacion meteorologica propia como baliza de meteorologia y telemetria.
- Objetos y elementos propios (refugios, puntos de reunion, incidencias) para emergencias, coordinados con el PRP de emergencias.
- Presets de satelite (digipeater de la ISS y de otros) con su frecuencia, coordinados con el PRP de Doppler.
- Opciones de correccion de errores y de modem avanzado del TNC (por ejemplo, FX.25) pasadas a la configuracion de Direwolf.

### Ronda 3 — Lo que nadie ha pensado
- Reproducir capturas de tramas para probar y demostrar sin radio (incorporado; se coordina con el PRP 19).
- Precision reducida de la posicion para proteger la privacidad (incorporado).
- Registro auditado de todo lo transmitido (incorporado).
- Aviso legal por region antes de activar la transmision (incorporado).
- Modem de 1200 baudios propio para recibir APRS directamente del audio del radio, sin TNC (decodificador mas del pipeline).
- Dos instancias de la app hablando por loopback para probar la red completa sin hardware.
- Mapa de cobertura: donde se me oye, por las tramas que repiten otros iGates con mi indicativo.

**Se incorporan al alcance:** confirmacion y reintentos, monitor y registro, frecuencias por region, lectura ampliada, reproduccion de capturas, precision reducida, registro auditado y aviso legal (cada uno con su escenario en el Delta y su fase). **Pasan a PRP futuro (mapa):** modem AFSK propio (PRP 7 calidad de decodificadores, ampliado con APRS), servidor KISS compartido y GPX/KML (PRP de packet fase 2), TNC Bluetooth (PRP 9 movil), estacion meteorologica y alarmas por estacion (PRP de packet fase 2), objetos de emergencia (PRP 18 emergencias), presets de satelite (PRP 5 Doppler y rotor), opciones de modem de Direwolf (PRP de packet fase 2), dos instancias por loopback (se usa en tests; la herramienta de usuario va al PRP 19), mapa de cobertura (PRP 20 servicios en linea).

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; flujo principal y casos limite cubiertos.
- **Testing:** tests unitarios (KISS, AX.25, parser, mensajes, reglas de digipeater e iGate) e integracion (TNC falso en loopback); `[Trait("Category", "Integration")]`; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/packet-aprs.md` y `ARQUITECTURA.md` sincronizados en el Paso 5; `lint_specs.py` sin errores.
- **Integracion:** servicios registrados en DI del Servicio y de Escritorio; `PaqueteAprs` y sus usos actualizados.
- **Seguridad:** `/project:seguridad` ejecutado tras la Fase 6; 0 codigos en registros; ninguna transmision sin activacion expresa; limites de entrada probados.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de packet y APRS, `PENDIENTES.md` con la prueba real.
- **Consistencia de nombrado** entre capas (Art. 23), i18n (Art. 1), temas (Regla 2), estados vacio, carga y error (Art. 12), degradacion elegante (Art. 19).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `Indicativo` no admite el guion de la variante: `ParserAprs` descarta casi todo el APRS real.
- La ruta `APRS,TCPIP*` es de APRS-IS; por radio hace falta una ruta de repetidores.
- Un TNC por software y la app no pueden abrir a la vez el mismo dispositivo de audio.

### Anti-Patrones Descubiertos
- Un parser que exige el tipo de dominio de indicativo para un campo que en APRS es un nombre libre.
- Mensajes "enviados" sin confirmacion ni reintento.

### Soluciones Utiles
- (pendiente)
