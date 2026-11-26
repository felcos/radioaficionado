# PRP: Calidad de decodificadores (medir primero, mejorar despues, multi-flujo y motor externo opcional)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado sepa con numeros cuanto decodifica la aplicacion frente a WSJT-X (la referencia del sector) en sus propias grabaciones y en senales de prueba con ruido conocido, que lo que quede por debajo se mejore con datos y no a ojo, que pueda decodificar varios flujos a la vez al estilo de JTDX y MSHV, que pueda elegir por modo entre el decodificador propio y el motor de WSJT-X si lo tiene instalado, y que pueda traer su historial de decodificaciones de WSJT-X para comparar y estudiar.

## Por Que

| Problema | Solucion |
|----------|----------|
| No hay ninguna medida de calidad: no se sabe cuanto decodifican los decodificadores propios frente a WSJT-X | Banco de pruebas repetible con informe por modo (decodificados, perdidos, extras, sensibilidad) |
| Las pruebas automaticas de FT8 no decodifican nada real: la biblioteca nativa no esta presente en el entorno de pruebas | Pruebas de calidad que avisan claramente cuando falta la biblioteca y no cuentan "no disponible" como "cero" |
| El usuario ya tiene miles de grabaciones y un historial de WSJT-X sin aprovechar | Importar su historial y usar sus grabaciones como material de prueba |
| WSJT-X y JTDX decodifican senales muy debiles gracias a varias pasadas y a restar lo ya decodificado | Decodificacion multipasada y multiflujo, medida contra la referencia |
| Hay modos de WSJT-X que la aplicacion no decodifica (FST4, JT4, MSK144, entre otros) | Opcion de usar el motor de WSJT-X ya instalado, como programa aparte, con aviso de licencia |
| No se sabe cuanta CPU, memoria y retardo cuesta cada decodificador | Metricas de coste incluidas en el informe |
| Cada mejora puede empeorar otra cosa sin que nadie lo note | Umbrales de calidad que se comprueban en cada cambio de decodificador |

## Criterios de Exito

> Las cifras de esta lista son **OBJETIVOS declarados**, no medidas ya obtenidas: ninguna se ha medido todavia (la linea base es la Fase 1). El 95 % de recuperacion, el 1 %, los 1,5 dB, las 4 vias y los 100 000 en 30 s son metas; si no se alcanzan, el hueco va a `DEUDA.md` con su causa, no se rebaja en silencio.

- [ ] Dos ejecuciones del banco de pruebas sobre el mismo material producen informes identicos en todo lo funcional (recuentos, emparejado, recuperacion, extras, sensibilidad y errores de estimacion); las medidas de coste (tiempo de CPU, memoria y retardo) dependen de la maquina, se guardan en una seccion aparte del informe y se excluyen de la comparacion de identidad.
- [ ] El informe da, por modo y por conjunto de material, el recuento de mensajes de la referencia, los decodificados por la aplicacion, los perdidos y los extras, y la tasa de recuperacion (decodificados correctos entre los de la referencia).
- [ ] Para FT8, la tasa de recuperacion frente a WSJT-X (profundidad de decodificacion normal) es de al menos el 95 % en el material real (la unica referencia historica real es de FT8) y los extras son como maximo el 1 % de lo decodificado; si la linea base inicial queda por debajo, el PRP no se da por cerrado hasta alcanzarlo o hasta registrar el hueco en la lista de deuda con su causa.
- [ ] Para FT4, la misma meta de recuperacion y de extras frente a la referencia viva (`jt9` reejecutado) sobre las grabaciones reales de FT4 que existan y sobre el material sintetico, porque no hay historial de recepcion de FT4.
- [ ] Para WSPR, la tasa de recuperacion frente a la referencia viva (`wsprd` reejecutado sobre los `.c2` y el material sintetico) es de al menos el 95 %; no hay historial de recepcion de WSPR.
- [ ] La curva de sensibilidad (probabilidad de decodificar frente a relacion senal a ruido de 2500 Hz, de -26 a -10 dB) da el umbral del 50 % de FT8 a menos de 1,5 dB del umbral de la referencia en el mismo material sintetico.
- [ ] El informe incluye, por modo, el tiempo de CPU por periodo, la memoria maxima y el retardo desde el fin del periodo hasta la lista de mensajes.
- [ ] Con 4 flujos de audio simultaneos de FT8, ninguno pierde ni un periodo de decodificacion en 30 minutos en el equipo de referencia (se documenta el equipo).
- [ ] Con el motor externo activado, el 100 % de las ejecuciones con fallo, cuelgue o salida no valida acaban con el proceso terminado y la aplicacion sigue funcionando (0 procesos huerfanos tras cerrar).
- [ ] La importacion del historial de WSJT-X procesa 100 000 lineas en menos de 30 s en el equipo de referencia (se documenta) y descarta con motivo las lineas no validas, sin perder las validas.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario lanza el banco de pruebas sobre una carpeta de grabaciones con su historial **ENTONCES** obtiene un informe por modo con perdidos, extras y recuperacion, y la lista de periodos donde la aplicacion no decodifica algo que la referencia si.
- [ ] **CUANDO** falta un decodificador o su biblioteca **ENTONCES** el informe lo marca "no disponible" con el motivo, nunca como cero decodificaciones.
- [ ] **CUANDO** el usuario elige el motor de WSJT-X para un modo **ENTONCES** ese modo se decodifica con el motor externo y los mensajes aparecen como los demas.
- [ ] **CUANDO** el usuario elige "ambos" para un modo **ENTONCES** se muestran los mensajes de las dos fuentes sin duplicados.
- [ ] **CUANDO** el usuario importa su historial de WSJT-X **ENTONCES** ve un resumen de lineas validas, descartadas y duplicadas y puede comparar un dia concreto con lo que decodifica la aplicacion.

## Restricciones

- El motor de WSJT-X se usa solo como programa aparte, nunca incorporado al codigo de la aplicacion, y no se redistribuye por defecto: se usa el que el usuario ya tiene instalado (licencia GPL-3.0).
- Las grabaciones del usuario no salen de su equipo ni se suben a ningun servicio; el banco de pruebas funciona sin conexion (la comprobacion del reloj contra un servidor de hora, que si necesita red, es opcional, se omite sin conexion y solo envia la consulta de hora, nunca datos del usuario).
- El audio real contiene indicativos de terceros y propios: ninguna grabacion real se incorpora al repositorio ni al instalador sin confirmacion expresa del usuario (se anota en `PENDIENTES.md`); por defecto la integracion continua usa solo material sintetico generado.
- La referencia es la salida de WSJT-X, no la verdad absoluta: los resultados se presentan como comparacion, y la verdad conocida solo existe en el material sintetico.
- La calidad no puede bajar: ninguna mejora se acepta si empeora un modo que ya cumplia sus umbrales.
- Debe funcionar en Windows como plataforma principal; Linux y macOS son secundarias (el motor externo se detecta si esta instalado).
- No se elimina funcionalidad existente sin aprobacion explicita (Art. 5).

## Dependencias

- Los decodificadores digitales existentes y su registro.
- Una instalacion de WSJT-X en el equipo para la referencia (en este equipo, la version 2.7.0 en la carpeta de instalacion del usuario).
- El PRP de SDR avanzado para alimentar varios flujos desde un receptor SDR (opcional: el multiflujo funciona con varias fuentes de audio sin SDR).
- El PRP de modo demo y grabacion, que reutiliza el material de prueba (coordinar el formato de grabacion) y tiene sus propias "sesiones doradas": un unico mecanismo de comparacion, `ComparadorDecodificaciones` de este PRP, sirve a los dos (el demo no lo reimplementa); el manifiesto de casos dorados de este PRP acepta tambien periodos extraidos de una sesion `.rasesion`.
- Comprobador de hora compartido `IComprobadorRelojSistema` (se crea en el primero de los PRP de satelites y de calidad que se implemente; aqui con umbral de 1 s).
- PRP de interoperabilidad de log: reestructura el actual `ServidorUdpWsjtx` en `EmisorUdpWsjtx` y `ReceptorUdpWsjtx`; este PRP emite por el emisor que exista en ese momento.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre "Calidad de decodificadores" y elige el material: sus grabaciones de WSJT-X, el conjunto sintetico o ambos.
2. Elige la referencia: su historial importado o WSJT-X reejecutado sobre las mismas grabaciones (si esta instalado).
3. Pulsa "Medir": ve el avance y, al terminar, un informe por modo con perdidos, extras, recuperacion, sensibilidad y coste.
4. Abre un modo y ve, periodo a periodo, que mensajes se perdieron y cuales sobran, y puede reproducir el audio de ese periodo.
5. En "Motor de decodificacion" elige, por modo, decodificador propio, motor de WSJT-X o ambos; la aplicacion sugiere el motor externo cuando el informe muestra que recupera al menos 5 puntos porcentuales mas y esta disponible.
6. Activa el multiflujo si usa varios receptores o varios modos a la vez y ve la carga de proceso por flujo.
7. Guarda el informe, lo compara con otro anterior para ver si un cambio mejoro o empeoro, y lo exporta.

### Casos Limite

- Si no hay WSJT-X instalado: el banco de pruebas funciona solo con el historial importado y el material sintetico; la opcion de motor externo aparece desactivada con una explicacion de como instalarlo.
- Si la version de WSJT-X instalada es distinta de la probada: se avisa de que los resultados pueden variar y se muestra la version en el informe.
- Si el historial de WSJT-X tiene lineas cortadas o de formatos antiguos: se descartan con motivo y se cuentan; el resto se importa.
- Si una grabacion no es del formato esperado (tasa, duracion): se omite del banco con motivo y no invalida el informe.
- Si el motor externo tarda mas de lo permitido o devuelve algo irreconocible: se termina el proceso, se cuenta como fallo, se usa el decodificador propio para ese periodo y se avisa si se repite.
- Si la carga de proceso no permite decodificar todos los flujos a tiempo: se reduce la profundidad de decodificacion de los flujos menos prioritarios antes de saltar periodos, y se avisa.
- Si el usuario cierra la aplicacion durante una medicion o durante una decodificacion externa: no queda ningun proceso ni archivo temporal.
- Si el historial importado incluye mensajes de otro indicativo propio (cambio de estacion): se importan igual, marcados con el indicativo de origen.

---

## Delta de Especificacion

> Spec viva `docs/specs/decodificadores.md` no existe todavia: todo es AÑADIDO. La Fase 0 documenta el comportamiento actual antes de cambiar nada.

**Spec viva afectada:** `docs/specs/decodificadores.md`

### AÑADIDO

#### Requisito: Banco de pruebas reproducible
El sistema DEBE ofrecer un banco de pruebas que mida cada decodificador sobre material conocido y produzca un informe determinista.

- **CUANDO** se ejecuta dos veces el banco sobre el mismo material y configuracion **ENTONCES** los dos informes son identicos en todo lo funcional (las medidas de coste, que dependen de la maquina, se guardan aparte y no cuentan).
- **CUANDO** el banco termina **ENTONCES** el informe contiene, por modo, recuento de la referencia, decodificados, perdidos, extras, recuperacion y coste.
- **CUANDO** el usuario compara dos informes **ENTONCES** ve la diferencia por modo y por periodo.

#### Requisito: Material de prueba real y sintetico
El sistema DEBE poder usar como material las grabaciones del usuario junto con su historial y un conjunto sintetico con ruido conocido.

- **CUANDO** el usuario apunta a su carpeta de grabaciones **ENTONCES** el banco empareja cada grabacion con las lineas de su historial del mismo periodo.
- **CUANDO** se genera material sintetico **ENTONCES** cada senal lleva su mensaje, frecuencia, desfase de tiempo y relacion senal a ruido conocidos como verdad de referencia.
- **CUANDO** una grabacion no cumple el formato esperado **ENTONCES** se omite con motivo sin invalidar el informe.

#### Requisito: Medidas de calidad y sensibilidad
El sistema DEBE calcular recuperacion, extras, curva de sensibilidad, error de estimacion de relacion senal a ruido, de tiempo y de frecuencia, y coste de proceso.

- **CUANDO** se mide el material sintetico **ENTONCES** se obtiene la probabilidad de decodificar para cada nivel de ruido y los umbrales del 50 % y del 90 %.
- **CUANDO** un mensaje decodificado no figura en la referencia **ENTONCES** se cuenta como extra y se clasifica por su validez.
- **CUANDO** un decodificador o su biblioteca no esta disponible **ENTONCES** el informe lo marca "no disponible" con el motivo y no lo cuenta como cero.

#### Requisito: Umbrales de calidad que no retroceden
El sistema DEBE comprobar en cada cambio de un decodificador que los umbrales de calidad ya alcanzados no empeoran.

- **CUANDO** un cambio reduce la recuperacion de un modo por debajo de su umbral guardado **ENTONCES** la comprobacion falla e indica el modo, los periodos y la diferencia.
- **CUANDO** un cambio mejora un modo **ENTONCES** el umbral guardado se puede subir con una orden explicita del usuario.

#### Requisito: Multiflujo y multipasada
El sistema DEBE decodificar varios flujos de audio a la vez, sin perder periodos, y poder hacer varias pasadas restando las senales ya decodificadas.

- **CUANDO** hay varios flujos activos **ENTONCES** cada uno se decodifica de forma independiente con su propia cola y estado.
- **CUANDO** la carga no permite decodificar todos los flujos a tiempo **ENTONCES** se reduce primero la profundidad de los menos prioritarios y se avisa antes de saltar periodos.
- **CUANDO** una segunda pasada elimina las senales ya decodificadas **ENTONCES** pueden aparecer mensajes mas debiles que en la primera pasada.

#### Requisito: Motor externo opcional de WSJT-X
El sistema DEBE poder usar el motor de decodificacion de WSJT-X instalado por el usuario como programa aparte, y NO DEBE enlazarlo ni redistribuirlo por defecto.

- **CUANDO** el usuario activa el motor externo **ENTONCES** se detecta la instalacion, se muestra su version y el aviso de licencia y se usa solo para los modos elegidos.
- **CUANDO** el motor externo falla, se cuelga o devuelve una salida no valida **ENTONCES** se termina su proceso, se usa el decodificador propio para ese periodo y se registra el fallo.
- **CUANDO** se cierra la aplicacion **ENTONCES** no queda ningun proceso externo ni archivo temporal.
- **CUANDO** el modo no tiene decodificador propio (por ejemplo, FST4, JT4 o MSK144) y el motor externo esta disponible **ENTONCES** el modo se ofrece para decodificar con el motor externo.

#### Requisito: Modos de decodificacion por modo
El sistema DEBE permitir elegir por modo entre decodificador propio, motor externo o ambos, y mostrar sin duplicados los mensajes de las dos fuentes.

- **CUANDO** el usuario elige "ambos" **ENTONCES** un mismo mensaje del mismo periodo y frecuencia aproximada aparece una sola vez, indicando que fuentes lo decodificaron.
- **CUANDO** el informe muestra que un motor recupera al menos 5 puntos porcentuales mas que el otro en un modo (umbral configurable) **ENTONCES** la aplicacion sugiere cambiarlo, sin cambiarlo sola.

#### Requisito: Importacion del historial de WSJT-X
El sistema DEBE importar el historial de decodificaciones de WSJT-X (recepcion, transmision y WSPR), descartando con motivo lo no valido y sin duplicar importaciones repetidas.

- **CUANDO** el usuario importa un archivo de historial **ENTONCES** ve el numero de lineas validas, descartadas y duplicadas.
- **CUANDO** se importa dos veces el mismo archivo **ENTONCES** no se duplican los registros.
- **CUANDO** el usuario consulta un dia importado **ENTONCES** puede compararlo con lo que decodifica la aplicacion sobre la grabacion de ese periodo.

#### Requisito: Informe visible y exportable
El sistema DEBE mostrar el informe en pantalla con ayuda y estados vacio, carga y error, y permitir exportarlo.

- **CUANDO** el usuario abre la pantalla sin informes **ENTONCES** ve un estado vacio que explica como medir por primera vez.
- **CUANDO** el usuario exporta el informe **ENTONCES** obtiene una tabla legible por una hoja de calculo y un resumen legible por personas.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion (verificados el 2026-11-23)

- **Decodificadores propios:** 18 registrados segun `CONTEXT.md`; carpetas en `Nativo.ModosDigitales`: Cw, DominoEx, Fsq, Ft2, Ft4, Ft8, Js8, Jt65, Jt9, Mfsk128, Olivia, Psk250, Psk31, Q65, Rtty, Sstv, Thor, Wspr. **Solo `Ft8Nativo.cs` contiene P/Invoke** (biblioteca nativa `ft8_lib`, funciones `ft8_decode` y `ft8_encode`); `DecodificadorFt4` declara reutilizar esa misma biblioteca. El resto (JT65, JT9, Q65, WSPR...) es C# gestionado: su profundidad frente a WSJT-X **no esta verificada**.
- **La biblioteca nativa `ft8_lib` no esta en el repositorio** (busqueda de `ft8_lib*` sin resultados) y el propio test dice "en entorno de CI/tests, la libreria nativa no estara presente" (`DecodificadorFt8Tests`, linea 309): **hoy ninguna prueba automatica comprueba una decodificacion FT8 real**. Donde se despliega esa biblioteca, **no verificado**.
- **Interfaz:** `IDecodificadorDigital.ProcesarAudioAsync(MuestraAudio)` recibe `short` con tasa (12 000 Hz por defecto) y devuelve `MensajeDecodificado` (marca de tiempo, frecuencia de audio, SNR, DT, modo, texto, indicativos, localizador). El banco puede alimentar los decodificadores con bloques de un WAV sin tocar la interfaz. `ServidorUdpWsjtx` ya emite los mensajes decodificados a programas como JTAlert y GridTracker: el motor externo se integra por la misma via.
- **Enumeracion de modos:** `ModoOperacion` ya contiene FT4, FT2, JT4, MSK144, QRA64, FST4, FST4W e ISCAT, pero **no existen decodificadores propios para JT4, MSK144, QRA64, FST4 ni FST4W**.
- **Instalacion de WSJT-X en este equipo:** `C:\WSJT\wsjtx\bin`, **version 2.7.0** (la ejecucion de `wsjtx_app_version.exe` responde "WSJT-X 2.7.0"); licencia GNU GPL version 3 (`COPYING` en `share\doc\wsjtx`). Ejecutables relevantes: `jt9.exe`, `wsprd.exe`, `ft8code.exe`, `jt65code.exe`, `jt9code.exe`, `msk144code.exe`, `q65code.exe`, `jt4code.exe`, `q65sim.exe`, `fst4sim.exe`, `echosim.exe`.
- **`jt9.exe` por linea de comandos (verificado con `--help`):** lee ficheros WAV (`jt9 [opciones] fichero.wav`), con selector de modo (`-3` Q65, `-4` JT4, `-5` FT4, `-6` JT65, `-7`/`--fst4` FST4, `-W` FST4W, `-8` FT8, `-9` JT9, `-q` QRA64, `-k` MSK144), periodo (`-p`), profundidad (`-d` 1 a 3), rango de frecuencias (`-L`, `-H`, `-S`), tolerancia (`-F`), rutas de datos y temporales (`-a`, `-t`) y modo de memoria compartida (`-s`, interfaz interna de WSJT-X: **no se usa**). **Hallazgo de la prueba de lectura:** sobre un WAV guardado con nombre `YYMMDD_HHMMSS.wav`, la orden `jt9 -8 -d 3 -p 15 -a . -t . fichero.wav` termino bien pero devolvio **0 decodificaciones** en el periodo `251012_185130`, que en el historial de WSJT-X tiene al menos 6 mensajes FT8; con un nombre de fichero distinto fallo con un error de subcadena (el nombre debe seguir el patron de fecha y hora). **No se ha verificado por que devuelve 0** (posibles causas: parametros adicionales necesarios, nombre o duracion del fichero, o diferencias con el modo de tiempo real). **La Fase 1 debe resolverlo antes de usar `jt9` como referencia**; si no se consigue, la referencia es el historial real de WSJT-X (`ALL.TXT`).
- **`wsprd.exe`** (verificado con la ayuda): admite `.wav` o `.c2` y opciones de profundidad (`-d`, `-o`), banda ancha (`-w`) y frecuencia de dial (`-f`); salida de texto (formato exacto **no verificado**). `jt9` escribe ficheros en las rutas `-a` y `-t` (`decoded.txt`, `timer.out`, tablas de planificacion FFT): cada ejecucion necesita una carpeta propia.
- **Material real disponible del usuario (solo lectura):** `%LOCALAPPDATA%\WSJT-X\save` con **2098 WAV (742 MB)** en la primera comprobacion y **2089** en la repeticion del 2026-11-23 (la cifra cambia porque WSJT-X sigue escribiendo y el usuario borra: el manifiesto del banco fija el material), formato PCM de 16 bits mono a 12 000 Hz y 15 s (verificado en la cabecera de uno) mas ficheros `.c2` de WSPR; nombre `YYMMDD_HHMMSS.wav`, que coincide con la marca de tiempo de cada linea del historial. Historial `ALL.TXT` mensual (`2025-09` a `2025-12`, ademas del actual) con **1330 lineas `Rx` y todas son de FT8** (verificado el 2026-11-23 contando el campo de modo; la cifra anterior de unas 1284 lineas `Rx` de "FT8, FT4 y MSK144" era incorrecta): las unicas lineas de FT4 y de MSK144 son de transmision (`Tx`), y `ALL_WSPR.TXT` tiene 3 lineas, todas `Tx`. **No existe referencia historica de recepcion para FT4, MSK144 ni WSPR** y los 8 ficheros `.c2` de WSPR no tienen decodificaciones de referencia: para esos modos la unica referencia posible es reejecutar `jt9`/`wsprd` o el material sintetico. Tampoco hay lineas de JT65, JT9 ni Q65. Formato de linea de recepcion: `YYMMDD_HHMMSS frecuenciaMHz Rx MODO snr dt frecuenciaAudio mensaje`. El material esta concentrado en pocas bandas y fechas (sobre todo 14,074 MHz): **no representa todas las condiciones**.
- **No existe ninguna importacion de `ALL.TXT`** en el codigo (busqueda sin resultados).
- Existe `GeneradorAudioFt8` (propio) para crear audio FT8 de prueba; `ft8code.exe` imprime el empaquetado y los simbolos del mensaje. WSJT-X trae simuladores para varios modos (`q65sim`, `fst4sim`, `echosim`) pero **no un simulador de FT8 en esta copia**: el material sintetico de FT8 se genera con el generador propio mas ruido calibrado.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Referencia | Doble: historial real de WSJT-X (referencia historica) y `jt9`/`wsprd` reejecutados sobre las mismas grabaciones (referencia viva), cuando la prueba de la Fase 1 la haga fiable |
| Material | Real (carpeta del usuario, no versionado: solo manifiesto con rutas y SHA-256; una muestra de no mas de 20 WAV en el repositorio es opcional y exige confirmacion del usuario, `PENDIENTES.md`) y sintetico (generado, con verdad conocida; es el unico que usa la integracion continua por defecto) |
| Ruta del motor externo | Configurable pero validada: nombre de fichero exacto (`jt9.exe`, `wsprd.exe`), ruta local absoluta (nunca de red ni relativa), sin shell y con comprobacion de que existe y es un ejecutable; se muestra la version detectada |
| Herramienta | Biblioteca de comparacion en Aplicacion y herramienta de consola nueva `RadioAficionado.Benchmark` (raiz de composicion: referencia a Dominio, Aplicacion, Infraestructura y Nativo.ModosDigitales); el panel visual en el Servicio y el Escritorio usa la misma biblioteca. Las pruebas viven en `Aplicacion.Tests` e `Infraestructura.Tests` (categoria `Benchmark` para el banco completo), sin proyecto de pruebas nuevo |
| Integracion externa | Proceso aparte por WAV por periodo (`ArgumentList`, sin shell, carpeta temporal propia por llamada, tiempo maximo, arbol de procesos terminado). No se usa la memoria compartida de WSJT-X |
| Distribucion del motor externo | No se redistribuye. Se detecta la instalacion del usuario (carpetas habituales y ruta configurable) |
| Persistencia | Sin base de datos: informes y historial importado en la carpeta de datos del Servicio (JSON por informe y JSON por lineas comprimido por mes para el historial) |
| Multipasada | Se evalua primero si `ft8_lib` ya resta senales (no verificado); si no, se implementa la resta propia en la capa gestionada con medicion antes y despues |
| Umbrales | Se fijan tras la linea base de la Fase 1 y se guardan en un fichero versionado; el criterio de 95 % es el objetivo, no un valor ya medido |

### Protocolo del benchmark

1. **Material real.** Se seleccionan periodos del 2025 del usuario: una muestra estratificada de hasta 300 periodos de FT8 con referencia historica (por numero de mensajes de la referencia: pocos, medios y muchos; si hay menos periodos con decodificaciones, se usan todos y se informa) y todas las grabaciones disponibles de FT4, MSK144 y WSPR, que no tienen referencia historica y solo se miden contra la referencia viva (`jt9`/`wsprd` reejecutados) si la prueba de la Fase 1 la hace fiable. Cada WAV se copia a una carpeta temporal con su nombre original. El manifiesto guarda ruta, tamano, SHA-256 y marca de tiempo.
2. **Material sintetico.** Para FT8 y FT4: 100 mensajes validos aleatorios por paso de relacion senal a ruido de 2500 Hz (de -26 a -10 dB en pasos de 1 dB), con frecuencia de audio aleatoria entre 200 y 3000 Hz, desfase de tiempo aleatorio de +/- 1 s y ruido blanco gaussiano con semilla fija (determinismo). Variante de densidad: 1, 5, 15 y 30 senales superpuestas por periodo. Para los demas modos con simulador en la copia de WSJT-X (`q65sim`, `fst4sim`), se usa su salida (formato **a verificar**).
3. **Ejecucion.** Cada decodificador propio recibe el WAV en bloques de la tasa y tamano habituales y con la misma ventana de periodo que en vivo. La referencia viva ejecuta `jt9` o `wsprd` con carpeta temporal propia. Se registran version del programa, parametros y huella del material.
4. **Emparejado.** Un mensaje propio coincide con uno de la referencia si es el mismo periodo, el texto normalizado es igual (mayusculas, espacios colapsados, indicativos con hash parcial `<...>` tratados como comodin) y la frecuencia de audio difiere menos de 10 Hz. Si hay varios candidatos, el mas cercano en frecuencia.
5. **Metricas.** Recuperacion = coincidencias entre mensajes de la referencia. Extras = mensajes propios sin coincidencia, clasificados en "plausibles" (sintaxis valida de mensaje y de indicativos) y "sospechosos". En sintetico: probabilidad de decodificar por nivel, umbrales del 50 % y del 90 %, error medio y desviacion de la SNR estimada, del DT y de la frecuencia. Coste: tiempo de CPU y memoria maxima por periodo, y retardo desde el fin del periodo.
6. **Informe.** JSON versionado con version del esquema, mas CSV y resumen en Markdown y HTML local (sin CDN). Los periodos con perdidos o extras se listan con el texto de cada mensaje.
7. **Puerta.** Pruebas rapidas en la integracion continua (3 a 5 WAV pequenos y el sintetico corto, con salto dinamico y motivo si falta la biblioteca nativa) y banco completo bajo orden (`Category=Benchmark`). Los umbrales de recuperacion no pueden bajar.

### Arquitectura Afectada

- **Capa Dominio:** `ReferenciaDecodificacion`, `ResultadoBenchmark`, `MotorDecodificacion` (Propio, ExternoWsjtx, Ambos), `IMotorDecodificacionExterno`, `IImportadorHistorialWsjtx`, `IGeneradorMaterialSintetico`. Sin dependencias nuevas.
- **Capa Aplicacion:** `ComparadorDecodificaciones` (emparejado y metricas), `CalculadorSensibilidad`, `FusionadorDecodificaciones` (dedupe de "ambos"), `PoliticaCarga` (reduccion de profundidad por prioridad), casos de uso de medir, importar y exportar.
- **Capa Infraestructura (I/O y procesos; no es nativa segun el criterio de ADR-006):** `ProcesoJt9` y `ProcesoWsprd` (lanzamiento, captura de salida, parseo, tiempo maximo, limpieza), `DetectorInstalacionWsjtx`, `ParserHistorialWsjtx`, `AlmacenInformes`, `ComprobadorRelojSistema` (`IComprobadorRelojSistema`, compartido con el PRP de satelites).
- **Nativo.ModosDigitales (solo implementa interfaces de Dominio; Infraestructura no lo referencia):** `GeneradorMaterialSintetico` (implementa `IGeneradorMaterialSintetico`; usa `GeneradorAudioFt8` y ruido calibrado), `RestadorSenales` (multipasada, si hace falta) y `CanalDecodificacion` (cola y decodificador por flujo para el multiflujo, tambien consumido por el destino "decodificador" del PRP de SDR avanzado).
- **Herramienta nueva:** proyecto de consola `RadioAficionado.Benchmark` (referencia a Aplicacion e Infraestructura).
- **Servicio:** API de calidad y de importacion, panel Razor local (vanilla JS, i18n, temas, sin CDN), configuracion de motor por modo, integracion del multiflujo con el servidor UDP compatible con WSJT-X existente (`ServidorUdpWsjtx`, o su sucesor `EmisorUdpWsjtx` del PRP de interoperabilidad de log).
- **Escritorio:** panel de calidad y de motor por modo (cliente del Servicio).
- **Web publica y Mobile:** sin cambios.

### Modelo de Datos

Sin cambios en base de datos: `SCHEMA.md` no se modifica. El informe (`informe-calidad-*.json`), los umbrales (`umbrales-calidad.json` en el repositorio, versionado) y el historial importado (JSON por lineas comprimido por mes en la carpeta de datos del Servicio) son ficheros. Si el historial importado crece a millones de lineas y las consultas se vuelven lentas, se pasa a una tabla en un PRP futuro, con migracion revisada (ADR-008).

### Integraciones

- `jt9.exe` y `wsprd.exe` de la instalacion de WSJT-X del usuario (GPL-3.0, proceso aparte, sin enlazar ni redistribuir; el aviso de licencia se muestra al activar y en "Acerca de").
- `ft8_lib` (biblioteca nativa, MIT segun su proyecto: **a verificar**) via P/Invoke ya existente.
- `ServidorUdpWsjtx` (o su sucesor `EmisorUdpWsjtx`) para mostrar tambien los mensajes del motor externo en JTAlert y GridTracker; los mensajes fusionados de "ambos" se emiten una sola vez.
- `IAudioPipeline` y, opcionalmente, los canales del SDR avanzado como flujos.

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Parametros invalidos (modo, ruta, material) | 400 | Campo y motivo |
| No autenticado / no autorizado | 401 / 403 | "No autorizado" |
| Informe o modo no encontrado | 404 | "No encontrado" |
| Medicion ya en curso | 409 | "Medicion en curso" |
| Motor externo o biblioteca no disponible | 503 | Causa y accion recomendada |
| Archivo de historial invalido | 422 | Lineas descartadas y motivo |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (no existe: se crea al archivar con la arquitectura vigente mas este delta; hoy la arquitectura esta en ADR-001 a ADR-008).

- **AÑADIDO:** `ComparadorDecodificaciones`, `CalculadorSensibilidad`, `FusionadorDecodificaciones`, `PoliticaCarga` (Aplicacion); `ProcesoJt9`, `ProcesoWsprd`, `DetectorInstalacionWsjtx`, `ParserHistorialWsjtx`, `AlmacenInformes`, `ComprobadorRelojSistema` (Infraestructura); `GeneradorMaterialSintetico`, `CanalDecodificacion`, `RestadorSenales` (Nativo.ModosDigitales); proyecto `RadioAficionado.Benchmark` y su proyecto de pruebas o categoria de pruebas; API y panel de calidad; ADR (motor externo como proceso aparte por GPL, referencia y protocolo de medicion).
- **MODIFICADO:** `RegistroDecodificadores` y el flujo de decodificacion del Servicio (eleccion de motor por modo y multiflujo), `DecodificadorFt8` y `DecodificadorFt4` (multipasada y estado "no disponible" explicito si falta la biblioteca nativa).
- **ELIMINADO:** nada.

Invariantes: Dominio sin dependencias de infraestructura; el motor GPL solo como proceso externo (nunca referenciado como ensamblado ni enlazado); el material del usuario no se sube a ningun servicio; sin SQL (no hay cambios de BD).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo que ya funciona (Art. 5 y 7) y dejar constancia de lo que no esta probado.
**Entregable:** `docs/specs/decodificadores.md` con el comportamiento actual (18 decodificadores, interfaz, dependencia nativa de FT8 y FT4) y tests de caracterizacion que pasan antes de cambiar nada; se anota en `PENDIENTES.md` donde se despliega `ft8_lib`.

### Fase 1: Banco de pruebas y linea base de calidad
**Objetivo:** Medir antes de mejorar.
**Entregable:** `RadioAficionado.Benchmark`, `ComparadorDecodificaciones`, `ParserHistorialWsjtx`, material sintetico, manifiesto de material real, resolver la prueba de `jt9` con 0 decodificaciones, primer informe de linea base: FT8 contra el historial real y la referencia viva; FT4 y WSPR contra la referencia viva y el sintetico (no hay historial de recepcion); Q65 con el sintetico de `q65sim`; JT65 y JT9 marcados "sin referencia" mientras no se verifique un simulador o un codificador de la copia de WSJT-X que permita material con verdad conocida; umbrales iniciales, exportacion del informe (tabla y resumen en Markdown y HTML local), manifiesto de casos dorados y registro de los huecos en `DEUDA.md`.
**Depende de:** Fase 0

### Fase 2: Importacion del historial y comparacion diaria
**Objetivo:** Que el usuario aproveche su historial.
**Entregable:** importacion de `ALL.TXT` y `ALL_WSPR.TXT` (idempotente, con descartes motivados, mensajes de otro indicativo propio marcados con su origen, prueba de rendimiento de 100 000 lineas), importacion de historiales de JTDX y MSHV si su formato coincide (si no, pasa a PRP futuro), consulta por dia y comparacion con lo que decodifica la aplicacion sobre la grabacion del mismo periodo.
**Depende de:** Fase 1

### Fase 3: Motor externo opcional
**Objetivo:** Usar WSJT-X como programa aparte, con seguridad.
**Entregable:** `DetectorInstalacionWsjtx`, `ProcesoJt9` y `ProcesoWsprd` con carpeta temporal propia, tiempo maximo y limpieza, eleccion Propio, Externo o Ambos por modo, `FusionadorDecodificaciones`, aviso de licencia, modos sin decodificador propio (FST4, FST4W, JT4, MSK144, QRA64) ofrecidos con el motor externo, sugerencia basada en el informe, aviso cuando cambia la version detectada, validacion de la ruta configurada, decodificacion de WAV sueltos arrastrados a la pantalla; tests con un ejecutable falso.
**Depende de:** Fase 1

### Fase 4: Mejora de decodificadores guiada por el informe
**Objetivo:** Cerrar los huecos medidos.
**Entregable:** mejoras priorizadas por el informe (multipasada con resta de senales, ajustes de sincronizacion y profundidad, correccion de errores de los decodificadores gestionados), profundidad de decodificacion configurable por modo (rapida, normal, profunda) con su coste medido y perfiles de rendimiento (ahorro de CPU o maxima sensibilidad), cada una con su antes y despues en el informe y sin bajar ningun umbral; lo que no alcance el objetivo va a `DEUDA.md` con su causa.
**Depende de:** Fases 1 y 3

### Fase 5: Multiflujo
**Objetivo:** Varios flujos a la vez sin perder periodos.
**Entregable:** `CanalDecodificacion` por flujo, `PoliticaCarga` con reduccion de profundidad por prioridad, decodificacion de varias subbandas de FT8 y FT4 dentro del mismo audio con prioridad por frecuencia, comprobacion del reloj del equipo con `IComprobadorRelojSistema` (umbral de 1 s), prueba de 4 flujos durante 30 minutos, integracion con el servidor UDP compatible con WSJT-X y con los canales del SDR avanzado cuando existan.
**Depende de:** Fase 4

### Fase 6: Interfaces
**Objetivo:** Que el usuario lo vea y lo use.
**Entregable:** panel de calidad en el Servicio (Razor, vanilla JS, graficos locales sin CDN con paleta por tema) y en el Escritorio, pantalla de motor por modo, importacion, comparacion de informes, reproduccion del audio y espectro de un periodo con perdidos, panel de salud de la decodificacion en vivo, casos dorados con un clic, accesibilidad del informe (tablas navegables por teclado, resumen hablado y descripcion textual de las graficas), ayuda y estados vacio, carga y error (Art. 12), i18n (Art. 1), temas de la Regla 2.
**Depende de:** Fases 2, 3 y 5

### Fase 7: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR, `docs/specs/decodificadores.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, informe final de calidad archivado y PENDIENTES.md.
**Depende de:** Fase 6

---

## Pre-Mortem

1. **Riesgo tecnico:** el emparejado o la referencia enganan (la referencia no es la verdad, el historial se genero con otra version o profundidad, o `jt9` no se comporta igual por fichero que en vivo) y se optimiza hacia una medida equivocada.
2. **Riesgo funcional:** mejorar un modo estropea otro, o la multipasada anade extras falsos que parecen mejoras; o la biblioteca nativa de FT8 no se despliega y la medida de FT8 sale vacia sin que nadie lo note.
3. **Riesgo operativo y legal:** el motor externo deja procesos huerfanos, llena la carpeta temporal o consume toda la CPU; o se redistribuye por error un ejecutable GPL sin cumplir sus obligaciones.

**Mitigaciones:**
- Riesgo 1: doble referencia (historial y reejecucion), material sintetico con verdad conocida, version y parametros en cada informe, y comprobacion cruzada del emparejado con casos escritos a mano; se anota que la referencia es comparacion, no verdad.
- Riesgo 2: umbrales que no retroceden como puerta, extras clasificados por validez, "no disponible" explicito (nunca cero) y prueba rapida con salto dinamico y motivo; la integracion continua avisa si la biblioteca falta.
- Riesgo 3: carpeta temporal propia por llamada con borrado garantizado, tiempo maximo y terminacion del arbol de procesos, limite de procesos externos a la vez, deteccion de la instalacion del usuario sin copiar binarios al repositorio ni al instalador, y aviso de licencia visible; test que falla si el empaquetado incluye `jt9.exe` o `wsprd.exe`.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
- Curvas de sensibilidad por modo en una grafica comparable con la referencia, con paleta por tema.
- Comparacion entre dos informes (antes y despues de un cambio) con diferencia por modo y por periodo.
- Reproducir el audio de un periodo con perdidos, con su espectro, desde el propio informe.
- Exportacion del informe a tabla y a resumen en Markdown y HTML local.
- Profundidad de decodificacion configurable por modo (rapida, normal, profunda) y medicion de su coste.
- Perfiles de rendimiento: ahorro de CPU (menos pasadas) frente a maxima sensibilidad.

### Ronda 2 — Lo que se escapa a otros
- Soporte de modos de WSJT-X sin decodificador propio (FST4, FST4W, JT4, MSK144, QRA64) a traves del motor externo; se incorpora.
- Decodificacion de varias subbandas de FT8 y FT4 a la vez dentro del mismo audio, al estilo de MSHV y JTDX, con prioridad por frecuencia; se incorpora al multiflujo.
- Listas de indicativos para decodificacion con informacion previa (indicativos favoritos o del contacto en curso) que ayudan a decodificar senales debiles, como hacen otros programas; PRP futuro por su complejidad.
- Importar tambien historiales de otros programas (JTDX y MSHV usan formatos parecidos): se incorpora si el formato coincide con el de WSJT-X, si no pasa a PRP futuro.
- Accesibilidad del informe: tablas navegables por teclado, resumen hablado de los resultados y descripcion textual de las graficas.
- Decodificacion de ficheros WAV sueltos arrastrados a la pantalla, sin necesidad de radio.

### Ronda 3 — Lo que nadie ha pensado
- Panel de salud de la decodificacion en vivo: tasa de decodificacion por periodo frente a la media del propio usuario en esa banda y hora, para detectar un problema de antena, de nivel de audio o de reloj; se incorpora.
- Comprobacion del reloj del equipo contra un servidor de hora (el error de DT sistematico es la causa mas comun de decodificar menos); se incorpora con el comprobador de hora compartido `IComprobadorRelojSistema` del PRP de satelites (umbrales distintos por uso: 1 s aqui, 2 s alli).
- Banco de regresion con las grabaciones del usuario como "casos dorados" con un clic ("este periodo debe decodificarse siempre"); se incorpora.
- Medicion de variacion entre ejecuciones de la IA y del decodificador gestionado con semillas distintas, para detectar pruebas inestables como la ya conocida; PRP futuro de calidad de pruebas.
- Aporte opcional y anonimo de metricas de calidad (sin audio ni mensajes) para comparar versiones: PRP futuro de plataforma.
- Aviso a quien use el motor externo si la version cambia (un nuevo WSJT-X puede cambiar la salida); se incorpora a la Fase 3.

**Incorporado al alcance:** Ronda 1 completa, los modos sin decodificador propio via motor externo, las subbandas en multiflujo, importacion de historiales con formato de WSJT-X, accesibilidad del informe, arrastrar WAV, panel de salud, comprobacion de reloj, casos dorados y aviso de cambio de version. **Pasan a PRP futuro (a anotar en `ROADMAP.md`):** decodificacion con informacion previa de indicativos, calidad de pruebas inestables y aporte anonimo de metricas.

Escenarios adicionales de lo incorporado (al Delta de este PRP en la implementacion):

- **CUANDO** el usuario arrastra un WAV a la pantalla **ENTONCES** se decodifica con el motor elegido y se muestran los mensajes sin necesidad de radio.
- **CUANDO** la tasa de decodificacion de la banda cae por debajo de la mitad de la media del usuario durante tres periodos seguidos **ENTONCES** se muestra un aviso con las causas habituales.
- **CUANDO** el reloj del equipo difiere mas de 1 s del servidor de hora **ENTONCES** se avisa de que el DT estara desplazado.
- **CUANDO** el usuario marca un periodo como caso dorado **ENTONCES** queda guardado y si deja de decodificarse la comprobacion de umbrales falla.
- **CUANDO** cambia la version del motor externo detectada **ENTONCES** se avisa y se propone repetir la medicion.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A (informe determinista, 95 % de recuperacion o hueco registrado, umbral de sensibilidad, 4 flujos sin perdidas).
- **Testing:** unitarios (emparejado, metricas, parser del historial, fusion), integracion (ejecutable falso de motor externo, flujos paralelos) y banco bajo orden; todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/decodificadores.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Servicio y Escritorio; sin migraciones; `SCHEMA.md` sin cambios.
- **Seguridad y licencias:** `/project:seguridad` ejecutado; el motor externo solo como proceso aparte; ningun binario GPL en el repositorio ni en el instalador (test); sin audio del usuario subido a ningun servicio.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR, informe final de calidad.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- La biblioteca nativa de FT8 no esta en el repositorio y las pruebas asumen que no esta: ninguna prueba comprueba decodificacion real.
- `jt9` por fichero devolvio 0 decodificaciones en una prueba de lectura con un periodo que tiene mensajes en el historial; el nombre del fichero debe seguir el patron de fecha y hora.
- Cada ejecucion de `jt9` escribe ficheros en sus rutas de datos y temporales.
- El historial real de recepcion del usuario es solo de FT8 (1330 lineas `Rx`); FT4, MSK144 y WSPR no tienen referencia historica de recepcion.

### Anti-Patrones Descubiertos
- Cero medida de calidad de decodificacion frente a una referencia.
- Solo FT8 y FT4 usan decodificador nativo; el resto gestionado sin referencia de calidad.

### Soluciones Utiles
- Los nombres de WAV de WSJT-X coinciden con las marcas de tiempo de su historial: sirven de clave de emparejado.
