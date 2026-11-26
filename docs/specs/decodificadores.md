# Especificacion: Decodificadores digitales y su calidad (banco de pruebas, motor externo, historial, multiflujo)

> **Spec viva del PRP `prp-calidad-decodificadores`.** La PARTE 1 recoge la linea base (Fase 0, lo que existia antes de este PRP, verificado el 2026-11-25) y la PARTE 2 lo construido. Los criterios de exito del PRP son OBJETIVOS: las cifras medidas estan en el informe de linea base y en `CHANGELOG.md`; lo que no se alcanza esta en `DEUDA.md`.

**Area:** decodificadores de modos digitales y medida de su calidad
**Ultima actualizacion:** 2026-11-25 (PRP: prp-calidad-decodificadores, fases construibles; lo que exige hardware o ejecuciones largas queda en `PENDIENTES.md`)

---

# PARTE 1 — LINEA BASE (antes de este PRP)

## Requisito: Contrato de los decodificadores

El sistema DEBE exponer cada decodificador propio por `IDecodificadorDigital` (modo, tasa requerida, `IniciarAsync`, `DetenerAsync`, `ProcesarAudioAsync(MuestraAudio)` y el evento `MensajeDecodificadoRecibido`) y registrarlos como singletons en `AgregarModosDigitales()` mediante `IRegistroDecodificadores`.

### Escenario: Registro de los 18 decodificadores
- **CUANDO** se llama a `AgregarModosDigitales()`
- **ENTONCES** quedan registrados FT8, FT4, RTTY, PSK31, JS8, JT65, JT9, Olivia, SSTV, CW, WSPR, FT2, Q65, PSK250, MFSK128, THOR, DominoEX y FSQ

### Escenario: Decodificadores que solo detectan simbolos (carencia conocida)
- **CUANDO** se usa el decodificador propio de JT65, JT9, Q65, WSPR o FT2
- **ENTONCES** entrega un unico mensaje con el texto `"<MODO> simbolos: [...]"` (la lista de tonos detectados por Goertzel), no el mensaje decodificado: no hay Reed-Solomon, Fano ni LDPC en el repositorio
- **Decision del PRP:** no se reescriben sin evidencia; el banco los marca "solo simbolos" y la brecha va a `DEUDA.md`

### Escenario: FT8 y FT4 dependen de una biblioteca nativa ausente (carencia conocida)
- **CUANDO** no esta la biblioteca nativa `ft8_lib` (no esta en el repositorio ni en el entorno de pruebas)
- **ENTONCES** `DecodificadorFt8` y `DecodificadorFt4` registran un aviso y devuelven una lista vacia: hasta este PRP ninguna prueba comprobaba una decodificacion FT8 real

## Requisito: Material real del usuario (hallazgo de la linea base)

El sistema DEBE tratar como no validas para el banco las grabaciones de WSJT-X truncadas y avisar de ello (hallazgo de la linea base).

### Escenario: Grabaciones de WSJT-X truncadas
- **CUANDO** se examinan los WAV de la carpeta `save` de WSJT-X
- **ENTONCES** una parte de los ficheros (231 de 2089 el 2026-11-25) tiene audio solo en el primer segundo y el resto a cero; `jt9` devuelve legitimamente 0 decodificaciones sobre ellos, y esa era la causa del "0 decodificaciones" que vio el PRP original

---

# PARTE 2 — LO CONSTRUIDO

## Requisito: Banco de pruebas reproducible

El sistema DEBE ofrecer un banco de pruebas (`BancoDePruebas`, herramienta `RadioAficionado.Benchmark` y pantalla del Servicio) que mida cada decodificador sobre material conocido y produzca un informe determinista.

### Escenario: Informe determinista
- **CUANDO** se ejecuta dos veces el banco sobre el mismo material y configuracion
- **ENTONCES** `HuellaFuncional` es identica (recuentos, emparejado, recuperacion, extras, curvas, errores de estimacion, omitidos y avisos); fecha, equipo y costes (CPU, memoria y retardo, que dependen de la maquina) van aparte y no cuentan

### Escenario: Contenido del informe
- **CUANDO** el banco termina
- **ENTONCES** el informe da, por modo, fuente (propio o externo), material y tipo de referencia (historial, viva o sintetica): periodos, mensajes de la referencia, decodificados, coincidentes, perdidos, extras (plausibles y sospechosos), recuperacion, porcentaje de extras y errores medios de SNR, tiempo y frecuencia; y los perdidos y extras de cada periodo con el texto de cada mensaje

### Escenario: Decodificador no disponible
- **CUANDO** falta un decodificador, su biblioteca, el motor externo o el generador
- **ENTONCES** el informe lo marca `no_disponible` (o `solo_simbolos`, o `sin_referencia`) con el motivo y la recuperacion queda vacia: nunca se cuenta como cero

### Escenario: Emparejado
- **CUANDO** se comparan los mensajes obtenidos con los de la referencia
- **ENTONCES** coinciden si son del mismo periodo, de texto igual tras normalizar (mayusculas, espacios colapsados, `<...>` como comodin y `<CALL>` igual a `CALL`) y a menos de 10 Hz de frecuencia de audio; con varios candidatos se toma el mas cercano; el resultado no depende del orden de entrada

### Escenario: Extras
- **CUANDO** un mensaje obtenido no esta en la referencia
- **ENTONCES** cuenta como extra y se clasifica `plausible` si tiene sintaxis de mensaje estandar (indicativos, localizador, reporte o palabras fijas) o `sospechoso` si no; con la referencia de WSJT-X en vivo (profundidad menor que la del banco) muchos extras plausibles son decodificaciones reales que el historial no recogio

## Requisito: Material de prueba real y sintetico

El sistema DEBE poder usar como material las grabaciones del usuario junto con su historial y un conjunto sintetico con verdad conocida.

### Escenario: Material real
- **CUANDO** se apunta a la carpeta de grabaciones
- **ENTONCES** el banco empareja cada WAV `YYMMDD_HHMMSS.wav` con las lineas Rx del historial del mismo periodo, elige hasta 300 periodos de forma estratificada (pocos, medios y muchos mensajes) y deja un manifiesto con nombre, tamano y SHA-256 (el audio no se copia)

### Escenario: Grabacion no valida
- **CUANDO** una grabacion falta, esta truncada, no es de 12000 Hz o dura menos de 15 s
- **ENTONCES** se omite con motivo (`sin_wav`, `wav_truncado`, `tasa_no_esperada`, `duracion_no_esperada`, `formato_no_valido`) sin invalidar el informe

### Escenario: Material sintetico
- **CUANDO** se genera material sintetico de FT8
- **ENTONCES** cada periodo lleva sus senales con mensaje, frecuencia (200 a 3000 Hz), desfase de tiempo (-0,45 a +1,0 s) y SNR en 2500 Hz conocidos; hay hasta 30 senales superpuestas; el ruido es blanco gaussiano con semilla fija calibrado a la convencion de WSJT-X; los WAV son identicos byte a byte con la misma semilla y los tonos los da `ft8code` (programa aparte opcional)

### Escenario: Sin codificador de tonos
- **CUANDO** no hay WSJT-X o el modo no es FT8
- **ENTONCES** el generador esta `no_disponible` con su motivo y el banco lo refleja

## Requisito: Medidas de calidad y sensibilidad

El sistema DEBE calcular recuperacion, extras, curva de sensibilidad y errores de estimacion de SNR, tiempo y frecuencia, y registrar el coste de proceso aparte.

### Escenario: Curva de sensibilidad
- **CUANDO** se mide el material sintetico
- **ENTONCES** se obtiene la probabilidad de decodificar por nivel de SNR y los umbrales del 50 % y del 90 % por interpolacion lineal (nulos si no se alcanzan)

## Requisito: Umbrales que no retroceden

El sistema DEBE comprobar que los umbrales de calidad ya alcanzados no empeoran y que los casos dorados siguen decodificandose.

### Escenario: Verificacion
- **CUANDO** un informe deja la recuperacion de un modo por debajo de su umbral guardado, supera el maximo de extras o un caso dorado deja de decodificarse
- **ENTONCES** `VerificadorUmbrales` falla indicando el modo, los periodos y la diferencia; un modo no medido se avisa como `no_medido`

### Escenario: Subir umbrales
- **CUANDO** el usuario ordena `subir-umbrales` con un informe
- **ENTONCES** cada umbral sube a lo conseguido y nunca baja uno existente

## Requisito: Motor externo opcional de WSJT-X

El sistema DEBE poder usar `jt9`, `wsprd` y `ft8code` de la instalacion de WSJT-X del usuario solo como programas aparte (GPL-3.0): nunca enlazados, copiados al repositorio ni redistribuidos.

### Escenario: Deteccion y aviso de licencia
- **CUANDO** el usuario abre la pantalla de calidad
- **ENTONCES** se detecta la instalacion (carpeta configurada y habituales), se muestra su version, el aviso de licencia y, si cambio desde la ultima vez, el aviso de repetir la medicion

### Escenario: Ruta validada
- **CUANDO** se configura una carpeta o un ejecutable
- **ENTONCES** se rechazan las rutas de red, las relativas, los nombres de fichero distintos del exacto y las carpetas que no existen

### Escenario: Fallo del motor
- **CUANDO** el motor falla, se cuelga o devuelve una salida sin `<DecodeFinished>`
- **ENTONCES** se termina el arbol de procesos, el resultado es un fallo con motivo (nunca una excepcion), se cuenta y se avisa

### Escenario: Sin restos
- **CUANDO** termina una ejecucion, se cancela o se cierra la aplicacion
- **ENTONCES** la carpeta temporal propia de la llamada esta borrada y no queda ningun proceso externo

### Escenario: Limite de procesos
- **CUANDO** hay muchas decodificaciones a la vez
- **ENTONCES** nunca corren mas procesos externos que el limite configurado

## Requisito: Eleccion de motor por modo

El sistema DEBE permitir elegir por modo entre decodificador propio, motor externo o ambos, y sugerir (nunca imponer) el cambio.

### Escenario: Propio, externo o ambos
- **CUANDO** el usuario elige el motor de un modo
- **ENTONCES** el ajuste se guarda por modo y el panel de WAV sueltos lo aplica; con "ambos" los mensajes se fusionan sin duplicados (mismo periodo, texto y frecuencia a menos de 10 Hz) indicando que fuentes los decodificaron

### Escenario: Sugerencia
- **CUANDO** un informe muestra que el motor externo recupera al menos 5 puntos porcentuales mas que el propio (umbral configurable), o que el propio no esta disponible
- **ENTONCES** la pantalla lo sugiere sin cambiarlo sola

### Escenario: Perfiles de rendimiento
- **CUANDO** el usuario elige perfil Ahorro, Normal o Maxima
- **ENTONCES** la profundidad del motor externo es 1, 2 o 3

## Requisito: Importacion del historial de WSJT-X

El sistema DEBE importar el historial de WSJT-X descartando con motivo lo no valido y sin duplicar importaciones repetidas.

### Escenario: Importacion idempotente
- **CUANDO** se importa `ALL.TXT` o `ALL_WSPR.TXT` (subido o los de este equipo)
- **ENTONCES** se muestran las lineas validas, descartadas (por motivo) y duplicadas, y importar dos veces el mismo fichero no duplica registros

### Escenario: Formatos
- **CUANDO** hay lineas cortadas, marcas internas, fechas, modos o SNR no validos
- **ENTONCES** se descartan con motivo y el resto se importa; se aceptan fechas de seis y de ocho digitos y se quita la marca de decodificacion con informacion previa

### Escenario: Otro indicativo propio
- **CUANDO** hay lineas de transmision de varios indicativos
- **ENTONCES** se importan marcadas con el indicativo de origen

### Escenario: Rendimiento
- **CUANDO** se interpretan 100 000 lineas
- **ENTONCES** tarda menos de 30 s (medido: ver `CHANGELOG.md`)

### Escenario: Comparacion de un dia
- **CUANDO** el usuario compara un dia importado
- **ENTONCES** el banco mide solo los periodos de ese dia contra sus grabaciones y guarda el informe

## Requisito: Multiflujo

El sistema DEBE decodificar varios flujos de audio a la vez con cola y estado independientes, y reducir la profundidad de los menos prioritarios antes de saltar periodos.

### Escenario: Canales independientes
- **CUANDO** hay varios flujos activos
- **ENTONCES** cada `CanalDecodificacion` tiene su cola acotada, su decodificador y su estado; un fallo del decodificador se cuenta y el canal sigue vivo

### Escenario: Carga
- **CUANDO** la carga no permite decodificar todos los flujos a tiempo
- **ENTONCES** `PoliticaCarga` baja primero la profundidad de los menos prioritarios, y solo si no basta avisa del riesgo de saltar periodos; la cola descarta el bloque mas antiguo y lo cuenta

### Escenario: Subbanda
- **CUANDO** un canal tiene limites de frecuencia de audio
- **ENTONCES** solo entrega los mensajes de esa subbanda (no divide el audio: ver `DEUDA.md`)

## Requisito: Salud de la decodificacion y reloj

El sistema DEBE avisar cuando la tasa de decodificacion cae de forma sostenida o el reloj del equipo esta desfasado.

### Escenario: Salud en vivo
- **CUANDO** la tasa de decodificacion cae por debajo de la mitad de la media del usuario en esa banda y hora durante tres periodos seguidos (con al menos 10 periodos de historia)
- **ENTONCES** se guarda un aviso con las causas habituales; los periodos bajos no entran en la media

### Escenario: Reloj
- **CUANDO** el reloj del equipo difiere mas de 1 s del servidor de hora
- **ENTONCES** la pantalla avisa de que el DT estara desplazado (el comprobador es opcional y se omite sin servidor)

## Requisito: WAV suelto

El sistema DEBE poder decodificar un WAV suelto con el motor elegido sin necesidad de radio.

### Escenario: Arrastrar un WAV
- **CUANDO** el usuario arrastra un WAV PCM de 16 bits mono de hasta 12 MB
- **ENTONCES** se decodifica con el motor elegido sin necesidad de radio y se muestran los mensajes sin duplicados con sus fuentes; si el motor no esta disponible se avisa con el motivo (503 si era el unico elegido)

## Requisito: Informe visible y exportable

El sistema DEBE mostrar el informe con ayuda y estados vacio, carga y error, y permitir exportarlo.

### Escenario: Pantalla
- **CUANDO** el usuario abre "Calidad de decodificadores"
- **ENTONCES** ve ayuda, estados de carga, vacio y error, tablas con cabeceras navegables por teclado, un resumen hablado, la grafica de sensibilidad con descripcion textual y colores de los tokens de tema (con trazos distintos por serie), en espanol e ingles

### Escenario: Exportacion
- **CUANDO** exporta
- **ENTONCES** obtiene CSV (separador punto y coma, sin inyeccion de formulas), Markdown, HTML local autocontenido (sin CDN, con tema claro y oscuro segun el sistema) o JSON

### Escenario: Comparar informes y casos dorados
- **CUANDO** compara dos informes o marca un periodo como caso dorado
- **ENTONCES** ve el veredicto por modo (mejora, empeora, igual) y los periodos que se perdieron o recuperaron; el caso dorado queda guardado y se comprueba con la verificacion

## Requisito: Seguridad y licencias

El sistema DEBE proteger la API local, validar todo parametro y NO DEBE incluir ni redistribuir binarios de WSJT-X.

### Escenario: API local
- **CUANDO** se llama a `/api/calidad/*`
- **ENTONCES** se exige la cabecera del panel y conexion de loopback (403 si no); los parametros se validan (400), el historial no valido da 422, la medicion en curso 409 y el motor no disponible 503; los identificadores de informe y de periodo nunca forman rutas

### Escenario: Sin binarios GPL
- **CUANDO** se ejecutan las pruebas
- **ENTONCES** fallan si hay un binario de WSJT-X en el repositorio o un proyecto o script de empaquetado que lo nombre

---

# NO CUBIERTO (ver `DEUDA.md` y `PENDIENTES.md`)

- Decodificacion propia de FT8 y FT4 sin la biblioteca nativa, y de JT65, JT9, Q65, WSPR y FT2 con mensajes completos.
- Material sintetico de modos distintos de FT8 (y su curva de sensibilidad con el decodificador propio).
- Cambio de motor por modo aplicado a un flujo de audio en vivo (hoy no hay ese flujo en el Servicio) y division real del audio por subbandas.
- Multipasada con resta de senales (`RestadorSenales`): sin decodificador propio medible no hay nada que mejorar con datos.
- Panel de calidad del Escritorio; prueba de 4 flujos durante 30 minutos; historiales de JTDX y MSHV.
