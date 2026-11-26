# Especificacion: Packet y APRS por radio (KISS, AGW, Direwolf, AX.25, digipeater e iGate opcionales)

> **Spec viva del PRP `prp-packet-kiss-direwolf`.** Describe el comportamiento ACTUAL de Packet y APRS: la parte 1 es la linea base (APRS por Internet, protegida por pruebas de caracterizacion) y la parte 2 lo construido. Se actualiza al archivar un PRP con delta de packet.

**Area:** Packet y APRS (TNC por KISS o AGW, APRS por radio y por Internet, mensajes, baliza, digipeater, iGate)
**Ultima actualizacion:** 2026-11-25 (PRP: prp-packet-kiss-direwolf, fases construibles 0 a 7; todo lo que exige un TNC, un radio o Direwolf reales queda en `PENDIENTES.md`)

---

# PARTE 1 — LINEA BASE (antes de la Fase 1)

## Requisito: APRS por Internet conservado

El sistema DEBE conservar el APRS por Internet que ya existia (`ClienteAprsIs`, `IServicioAprs`) sin cambios de comportamiento observables, salvo los dos arreglos listados.

### Escenario: Login y lectura de paquetes
- **CUANDO** el cliente conecta con un servidor APRS-IS **ENTONCES** lee la bienvenida, envia `user INDICATIVO pass CODIGO vers RadioAficionado 1.0 [filter F]`, lee la respuesta y entrega cada linea de paquete como `PaqueteAprs` (fuente Internet por defecto)

### Escenario: Ruta y numeracion de lo que se envia por Internet
- **CUANDO** se envia una posicion o un mensaje por APRS-IS **ENTONCES** la ruta es `APRS,TCPIP*` y los mensajes llevan un contador local `{001`, `{002`... que se reinicia al conectar (sin confirmacion ni reintentos: eso es de los mensajes por radio)

### Escenario: Estaciones con variante (arreglo previo, 2026-11-24)
- **CUANDO** llega un paquete de `EA4ABC-9` **ENTONCES** se interpreta y la variante queda en `PaqueteAprs.Ssid`; `Indicativo` no se modifica y el logbook sigue exigiendo el patron estricto

### Escenario: Formato de la posicion enviada (arreglo de esta tarea)
- **CUANDO** se envia una posicion **ENTONCES** las coordenadas se escriben con cultura invariante (punto decimal), tambien en un Windows en espanol (antes salian con coma)

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Conexion con un TNC por red o por puerto serie

El sistema DEBE conectarse a un TNC mediante KISS por red o por puerto serie, reconectar solo ante una caida y mostrar el estado de la conexion.

### Escenario: Conexion y estado
- **CUANDO** el usuario conecta con un TNC por red **ENTONCES** el estado pasa a Conectado y las tramas llegan como AX.25 crudo (solo comando de datos y el puerto KISS elegido)

### Escenario: Reconexion con espera creciente
- **CUANDO** se pierde la conexion **ENTONCES** se reintenta con esperas de 1, 2, 4 y 8 s y tope de 15 s, se muestra el estado Reconectando y, tras 8 fallos seguidos, se abre el disyuntor (estado Fallido) y se explica la causa; el usuario puede reintentar a mano

### Escenario: Puerto serie ocupado
- **CUANDO** el puerto serie esta abierto por otro programa **ENTONCES** se avisa de que esta ocupado (causa `PuertoSerieOcupado`) y la aplicacion no se bloquea

### Escenario: Dispositivo inexistente o direccion que no se encuentra
- **CUANDO** el puerto serie no existe **ENTONCES** se explica con su causa; **CUANDO** la direccion del TNC no se resuelve **ENTONCES** no se reintenta (no se arregla sola) y se explica

## Requisito: Conexion con un TNC compatible con AGW

El sistema DEBE conectarse por red a un programa compatible con AGW (cabecera de 36 bytes), recibir las tramas crudas, enviar tramas, listar los puertos del TNC y abrir sesiones de packet conectadas.

### Escenario: Recepcion y puertos
- **CUANDO** el usuario conecta por AGW **ENTONCES** se activa la recepcion de tramas crudas, se entregan las que llegan por el puerto elegido y se pueden listar los puertos del TNC

### Escenario: Envio
- **CUANDO** el usuario envia una trama por AGW **ENTONCES** viaja como trama cruda (`K`) por el puerto AGW elegido

### Escenario: Sin respuesta
- **CUANDO** el TNC no responde en el tiempo limite a una peticion **ENTONCES** se devuelve "sin respuesta" (causa `SinRespuesta`) y se ofrece reintentar

### Escenario: Sesion conectada
- **CUANDO** se registra un indicativo y se abre una sesion **ENTONCES** las ordenes `X`, `C`, `D` y `d` se envian al TNC y sus avisos llegan como eventos de sesion (el TNC lleva la maquina de estados de AX.25)

## Requisito: Conversion de tramas de radio

El sistema DEBE convertir las tramas AX.25 a su texto de APRS (TNC2) y de vuelta, conservando origen, destino, ruta con las marcas de repetido y datos, sin perder ningun byte.

### Escenario: Ruta y marcas de repetido
- **CUANDO** llega una trama con repetidores **ENTONCES** el texto lleva el `*` tras el ultimo repetidor usado y al volver a codificar se marcan como usados todos hasta ese (50 casos de ida y vuelta en las pruebas)

### Escenario: Trama truncada o con campos invalidos
- **CUANDO** una trama esta truncada, con caracteres no validos o con mas de 8 repetidores **ENTONCES** se descarta y se cuenta como invalida

### Escenario: Informacion con bytes altos
- **CUANDO** el campo de informacion lleva bytes mayores de 0x7F (Mic-E) **ENTONCES** se conservan intactos (texto Latin-1)

## Requisito: Lectura de indicativos con variante e identificadores de APRS

El sistema DEBE aceptar como origen y destinatario los indicativos con variante (0 a 15) y los nombres validos de APRS que no son indicativos, sin modificar `Indicativo`.

### Escenario: Variante y nombres libres
- **CUANDO** el destinatario de un mensaje es `EA4XYZ-7`, `BLN1` o `NWS-TOR` **ENTONCES** `IdentificadorAprs` lo acepta (nombre de 1 a 9 caracteres)

### Escenario: Origen no valido
- **CUANDO** el origen de una trama de radio no es un indicativo valido de APRS **ENTONCES** la trama se muestra en el monitor, el paquete se descarta y se cuenta

## Requisito: Lectura ampliada de APRS

El sistema DEBE interpretar posiciones normales, comprimidas y Mic-E, mensajes con sus confirmaciones y rechazos, objetos y elementos, meteorologia, estado y telemetria.

### Escenario: Referencia de 60 tramas
- **CUANDO** se interpretan las 60 tramas de referencia **ENTONCES** todas se leen correctamente, tambien las de estaciones con variante (posicion 10, comprimida 6, Mic-E 6, mensajes 6, confirmaciones y rechazos 5, objetos 5, elementos 3, meteorologia 7, estado 4, telemetria 4, variante 4)

### Escenario: Posicion invalida o formato desconocido
- **CUANDO** la posicion esta fuera de rango o mal formada **ENTONCES** la estacion se muestra sin colocarla en el mapa; **CUANDO** el formato es desconocido **ENTONCES** se muestra el texto crudo sin perderlo

### Escenario: Objetos
- **CUANDO** llega un objeto o un elemento **ENTONCES** se guarda aparte y su posicion NO se atribuye a la estacion que lo emite

## Requisito: Estaciones por radio y por Internet unificadas

El sistema DEBE mostrar las estaciones oidas por radio y por Internet en una sola lista y un solo mapa, indicando la fuente y sin duplicarlas.

### Escenario: Fuentes
- **CUANDO** una estacion llega por radio **ENTONCES** se marca "por radio"; **CUANDO** llega por las dos vias **ENTONCES** aparece una vez con ambas fuentes; **CUANDO** el usuario filtra por "solo radio" **ENTONCES** se ocultan las que solo llegaron por Internet

### Escenario: Mapa sin depender del color
- **CUANDO** se dibuja el mapa **ENTONCES** la fuente se distingue tambien por la forma (radio: relleno y trazo continuo; Internet: hueco y trazo discontinuo; ambas: relleno grande con borde doble) y el mapa usa solo recursos locales

### Escenario: Caducidad y tope
- **CUANDO** una estacion supera la caducidad (120 min por defecto) o se supera el maximo de estaciones (2000) **ENTONCES** se descarta la mas antigua

## Requisito: Mensajes APRS con confirmacion y reintentos

El sistema DEBE numerar los mensajes enviados, esperar su confirmacion, reintentar con esperas crecientes y mostrar su estado.

### Escenario: Confirmacion y reintentos
- **CUANDO** se envia un mensaje **ENTONCES** queda Enviando con su numero, se reintenta a los 30, 60 y 120 s (esperas dobladas hasta un tope de 300 s) y pasa a Confirmado al recibir `ack`; al agotar los 5 intentos queda Sin confirmar (una confirmacion tardia aun lo cierra)

### Escenario: Rechazo y cancelacion
- **CUANDO** llega `rej` **ENTONCES** queda Rechazado; **CUANDO** el usuario cancela **ENTONCES** queda Cancelado y no se reintenta

### Escenario: Mensaje para el usuario
- **CUANDO** llega un mensaje dirigido al usuario **ENTONCES** se guarda, se avisa por SignalR y se envia la confirmacion (tambien si el remitente repite); los boletines se guardan sin confirmar

### Escenario: Transmision denegada
- **CUANDO** la transmision esta desactivada **ENTONCES** el mensaje queda "no transmitido" con el motivo y sin gastar intentos; las denegaciones temporales (reserva, PTT ocupado, limite) aplazan 15 s sin gastar el intento

### Escenario: Persistencia
- **CUANDO** se reinicia el Servicio **ENTONCES** la bandeja (`mensajes-aprs.json`, escritura atomica) y el contador de numeros se conservan

## Requisito: Baliza propia con limites

El sistema DEBE emitir la posicion del usuario de forma periodica con comentario, simbolo y ruta configurables, con un intervalo minimo que nunca incumple y sin emitir si la transmision esta desactivada.

### Escenario: Intervalo minimo
- **CUANDO** el intervalo configurado es menor que el minimo (10 min por defecto) **ENTONCES** se aplica el minimo y se avisa; tampoco "Emitir ahora" emite antes del minimo

### Escenario: Pausa y reanudacion
- **CUANDO** la transmision esta desactivada o reservada por otra funcion **ENTONCES** no se emite; **CUANDO** se reanuda **ENTONCES** sale una sola baliza, no las atrasadas

### Escenario: Sin posicion
- **CUANDO** no hay posicion fija ni de la estacion **ENTONCES** no se emite y se explica

## Requisito: Privacidad de la posicion

El sistema DEBE permitir emitir la posicion con precision reducida (ambiguedad 1 a 4) en vez de la exacta.

### Escenario: Ambiguedad
- **CUANDO** el usuario elige una ambiguedad **ENTONCES** la posicion emitida sustituye por espacios los digitos menos significativos (centesimas, decimas, unidades y decenas de minuto)

## Requisito: Transmision controlada y auditada

El sistema DEBE exigir la activacion expresa de la transmision, el aviso legal de la region, el indicativo propio y el plan de bandas, pedir el PTT al coordinador unico y registrar cada trama transmitida.

### Escenario: Activacion expresa
- **CUANDO** la transmision esta desactivada (por defecto) **ENTONCES** ningun origen transmite (baliza, digipeater, iGate, mensaje, accion manual) y la configuracion no puede activarla: solo el paso "Activar" con aviso confirmado, region coincidente e indicativo

### Escenario: Plan de bandas
- **CUANDO** la frecuencia del radio esta fuera del plan de bandas de packet **ENTONCES** se avisa y no se transmite sin confirmacion expresa

### Escenario: PTT por el coordinador
- **CUANDO** se transmite **ENTONCES** se pide el PTT a `ICoordinadorPtt` (cliente `interno:packet`), se envia la trama, se mantiene lo que dura en el aire y se suelta siempre; si el PTT lo tiene otro cliente o esta bloqueado no se envia nada; con "PTT del TNC" solo se comprueba que nadie mas transmita

### Escenario: Registro
- **CUANDO** se transmite una trama **ENTONCES** queda en el registro con fecha, texto de la trama, origen y motivo

### Escenario: Limite por minuto
- **CUANDO** se supera el limite global de tramas por minuto (20) **ENTONCES** se deniega con 429 hasta que pase el minuto

## Requisito: Reserva de transmision para otras funciones

El sistema DEBE permitir que otra funcion reserve el enlace de transmision, pausando baliza, digipeater, respuestas del iGate y el resto de origenes.

### Escenario: Reserva
- **CUANDO** una funcion reserva la transmision **ENTONCES** los demas origenes quedan en pausa, se muestra el propietario y solo el propietario transmite con su reserva

### Escenario: Liberacion y caducidad
- **CUANDO** la reserva se libera o agota su tiempo maximo **ENTONCES** se reanudan solas, sin emitir de golpe lo atrasado

### Escenario: Peticion simultanea
- **CUANDO** dos funciones piden la reserva a la vez **ENTONCES** solo se concede a una y la otra recibe el nombre del propietario

## Requisito: Digipeater opcional

El sistema DEBE retransmitir tramas ajenas segun las reglas de ruta de APRS solo si el usuario lo activa, evitando bucles y repeticiones.

### Escenario: Retransmision
- **CUANDO** esta activo y llega `WIDE1-1` **ENTONCES** se retransmite una vez con el indicativo propio marcado como usado; con `WIDEn-N` y N mayor que 1 se inserta el propio y se decrementa N

### Escenario: Duplicados y bucles
- **CUANDO** la misma informacion se retransmitio en los ultimos 30 s, o la trama ya incluye el indicativo propio como usado, o es propia **ENTONCES** no se repite

### Escenario: Limites
- **CUANDO** la ruta pide mas saltos que el maximo aceptado, o se supera el limite por minuto, **ENTONCES** se ignora

### Escenario: Desactivado
- **CUANDO** el digipeater esta desactivado (por defecto) **ENTONCES** nunca se retransmite nada

## Requisito: iGate opcional entre radio e Internet

El sistema DEBE pasar a Internet las tramas oidas por radio que sean pasables y, hacia la radio, solo los mensajes dirigidos a estaciones oidas localmente, solo si el usuario lo activa y el servidor acepta las credenciales.

### Escenario: Radio a Internet
- **CUANDO** el iGate esta activo y llega una trama pasable **ENTONCES** se envia a APRS-IS con la ruta hasta el ultimo repetidor usado, `qAR` y el indicativo del iGate

### Escenario: No pasables
- **CUANDO** la ruta o el destino llevan `TCPIP`, `TCPXX`, `NOGATE` o `RFONLY`, o es una trama de terceros o propia, **ENTONCES** no se pasa (20 casos de prueba)

### Escenario: Internet a radio
- **CUANDO** llega de Internet un mensaje para una estacion oida por radio en los ultimos 30 min (y su remitente no se oye por radio) **ENTONCES** se transmite como terceros por el controlador de transmision; **CUANDO** el destinatario no se oyo localmente **ENTONCES** no se transmite

### Escenario: Activacion
- **CUANDO** se activa sin credenciales guardadas, sin indicativo, sin Internet o con credenciales rechazadas **ENTONCES** no queda activo y se explica (400, 403, 503 o 502)

## Requisito: Monitor de tramas y registro

El sistema DEBE mostrar las tramas recibidas y transmitidas en vivo, con filtros, y guardarlas en un registro rotativo exportable.

### Escenario: Monitor
- **CUANDO** el usuario abre el monitor **ENTONCES** ve las tramas en vivo con hora, sentido y texto (origen, destino, ruta y contenido), con filtro por sentido y texto y pausa

### Escenario: Rotacion
- **CUANDO** el registro supera el tamano configurado (5 MB) **ENTONCES** rota y conserva el numero de ficheros elegido (5); se exporta completo desde la pantalla

## Requisito: Credenciales protegidas

El sistema DEBE guardar el codigo de acceso de APRS-IS cifrado en el equipo y no escribirlo ni devolverlo nunca.

### Escenario: Almacenamiento
- **CUANDO** el usuario guarda el codigo **ENTONCES** va al almacen cifrado (`ServicioExterno.AprsIs`, secreto `passcode`) y la API solo informa de si hay un codigo guardado

### Escenario: Registros
- **CUANDO** la app inicia sesion en APRS-IS **ENTONCES** ni el registro de la aplicacion ni ninguna respuesta de la API contienen el codigo

## Requisito: Presets de frecuencia por region

El sistema DEBE ofrecer la frecuencia de APRS de la region del usuario y avisar si el radio esta en otra.

### Escenario: Presets
- **CUANDO** el usuario elige su region **ENTONCES** se propone su frecuencia (144,800 MHz Region 1; 144,390 MHz Region 2; 145,175 MHz Region 3); **CUANDO** el radio no esta en una frecuencia de APRS de la region **ENTONCES** se muestra un aviso informativo

## Requisito: Reproduccion de capturas sin radio

El sistema DEBE reproducir capturas de tramas como si llegaran por radio, para pruebas y demostraciones, sin transmitir nada.

### Escenario: Reproduccion
- **CUANDO** el usuario reproduce una captura **ENTONCES** las estaciones aparecen marcadas "por radio" con sus tiempos relativos originales divididos por la velocidad (formato del registro rotativo o texto de APRS suelto)

### Escenario: Lineas invalidas
- **CUANDO** la captura contiene lineas invalidas **ENTONCES** se omiten y se cuentan

## Requisito: Seguridad de la entrada de tramas

El sistema DEBE limitar el tamano y la frecuencia de las tramas aceptadas, validar sus campos y no ejecutar nada a partir de su contenido.

### Escenario: Tamano y frecuencia
- **CUANDO** llega una trama mayor que el maximo (1024 bytes) o mas de 50 por segundo **ENTONCES** se descartan y se cuentan; el texto de las tramas solo se muestra con `textContent` (nunca como HTML)

### Escenario: Configuracion validada
- **CUANDO** se guarda una configuracion con valores fuera de rango o rutas no validas **ENTONCES** se rechaza con 400 indicando campo y motivo

## Requisito: Gestion opcional de Direwolf

El sistema DEBE permitir lanzar y vigilar Direwolf como proceso externo a partir de una configuracion generada, sin incluirlo, sin descargarlo y con limpieza de procesos huerfanos.

### Escenario: Arranque y vigilancia
- **CUANDO** el usuario indica la ruta y lo inicia **ENTONCES** se lanza sin shell, con `ArgumentList`, con una configuracion generada (sin inyeccion de lineas) y se muestra su estado y su salida

### Escenario: Cierre
- **CUANDO** se cierra la aplicacion **ENTONCES** el proceso termina con ella (objeto de trabajo en Windows, archivo de PID para limpiar huerfanos al arrancar)

### Escenario: Bucle de caidas
- **CUANDO** Direwolf cae en bucle **ENTONCES** se detienen los reinicios tras el limite (3) y se avisa

### Escenario: Ruta invalida
- **CUANDO** la ruta indicada no es un ejecutable valido de Direwolf **ENTONCES** se explica y no se lanza nada

## Requisito: Superficie local protegida

El sistema DEBE servir Packet y APRS solo en el Servicio local, con la API protegida por cabecera de panel y conexion de loopback, y la Web publica sin ningun acceso a un TNC.

### Escenario: API
- **CUANDO** una peticion llega sin la cabecera del panel o fuera de loopback **ENTONCES** se responde 403 `no_autorizado`

### Escenario: Hub de solo lectura
- **CUANDO** el navegador se conecta a `/hubs/packet` **ENTONCES** solo recibe tramas, estaciones, mensajes y estado; no puede invocar nada
