# PRP: Herramientas extra (memorias de radio tipo CHIRP, calculadoras de antena e integracion con SatDump)

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1 del proyecto)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el radioaficionado gestione sus memorias de radio (canales, repetidores, frecuencias favoritas) importandolas y exportandolas en el formato que usan otros programas de programacion de radios, que disponga de calculadoras de antena y de linea de transmision fiables (dipolo, vertical, yagi, balun, perdidas de linea, ROE) con un motor de calculo propio, y que pueda preparar y lanzar desde la aplicacion la recepcion de imagenes de satelite con la herramienta externa SatDump, sin que el producto dependa de ella.

## Por Que

| Problema | Solucion |
|----------|----------|
| Las memorias de la radio viven en otros programas y no se pueden reutilizar ni respaldar aqui | Libreta de memorias propia con importacion y exportacion de ficheros de hoja de calculo compatibles con CHIRP |
| Las herramientas actuales solo convierten potencias y calculan distancia entre localizadores | Calculadoras de antena y de linea con explicacion de cada resultado |
| Calcular una antena a mano o con hojas sueltas produce errores de corte | Longitudes con factor de velocidad, tolerancias y avisos de resultado dudoso |
| No se sabe cuanta potencia se pierde en el cable ni cuanto empeora la ROE | Calculo de perdida total del cable con o sin ROE, y de potencia que llega a la antena |
| Recibir imagenes de satelites meteorologicos exige configurar a mano otra herramienta y vigilar los pasos | La aplicacion conoce los pasos, prepara los parametros y lanza la herramienta externa con un clic |
| Simular una antena con rigor requiere programas especializados | Opcionalmente se puede usar un simulador externo ya instalado, sin incluirlo en el producto |
| Los usuarios piden EchoLink | Se descarta: depende de un protocolo propietario con validacion de indicativo |

## Criterios de Exito

- [ ] Importar un fichero de memorias de 500 canales y verlas en la libreta tarda menos de 5 s; exportarlas tarda menos de 5 s.
- [ ] Una exportacion en formato propio reimportada produce exactamente las mismas memorias (ida y vuelta sin perdida) en el 100 % de los casos de prueba; en formato CHIRP la unica perdida admitida son los campos sin equivalente, y se avisa de ellos antes de exportar.
- [ ] Una fila invalida en la importacion no impide importar las demas: se informa de cada fila rechazada con su motivo (100 % de los casos de prueba).
- [ ] Cada calculadora devuelve resultados con error menor del 1 % respecto a valores de referencia publicados para al menos 5 casos por calculadora (para el yagi, la referencia son las propias tablas de diseno publicadas: se valida que el motor reproduce la tabla, no que la antena fisica rinda igual).
- [ ] Todo calculo muestra la formula usada, las unidades y las hipotesis (factor de velocidad, impedancia), y rechaza entradas imposibles (frecuencia menor o igual a 0, ROE menor de 1) con un mensaje.
- [ ] La perdida total de un cable con ROE coincide con la formula de referencia con diferencia menor de 0,05 dB en los casos de prueba.
- [ ] El producto funciona al 100 % sin SatDump ni simulador de antenas instalados; cada funcion externa se desactiva con un mensaje que explica como activarla.
- [ ] 0 ficheros ni licencias de herramientas externas se incluyen en el instalador; la licencia de cada herramienta externa se muestra al activarla.
- [ ] Cada herramienta tiene ayuda corta y ejemplo precargado (Art. 12) y estados de vacio, carga y error.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario importa un fichero de memorias **ENTONCES** ve las memorias validas en la libreta y un resumen de las rechazadas con motivo.
- [ ] **CUANDO** el usuario exporta sus memorias **ENTONCES** obtiene un fichero que otros programas de programacion de radios pueden abrir.
- [ ] **CUANDO** el usuario calcula un dipolo para 7,1 MHz **ENTONCES** ve la longitud total, la de cada brazo y las hipotesis usadas.
- [ ] **CUANDO** el usuario introduce un cable, una longitud, una frecuencia y la ROE **ENTONCES** ve la perdida en dB y la potencia que llega a la antena.
- [ ] **CUANDO** el usuario pulsa "Preparar recepcion" en un paso de satelite **ENTONCES** se lanza la herramienta externa con los parametros del paso, o se explica como instalarla.

## Restricciones

- Las memorias NO se envian a la radio con controladores propios: solo se importa y exporta el fichero; la programacion de la radio la hace el programa especializado del usuario. Si la radio esta conectada, se puede aplicar una memoria concreta (frecuencia y modo) a la radio activa.
- El motor de calculo es propio; no se incorpora codigo de terceros.
- Las herramientas externas (SatDump, simulador de antenas) son procesos que instala el usuario; no se distribuyen con el producto y su licencia se respeta y se muestra.
- EchoLink queda descartado.
- No se envia ningun dato del usuario a servicios externos para estas funciones.
- No se elimina funcionalidad existente (Art. 5): el conversor de potencias y la distancia entre localizadores se conservan.
- Funciona sin conexion.

## Dependencias

- Sistema de temas (aspecto de las pantallas nuevas) y i18n (textos traducibles).
- Para aplicar una memoria a la radio: el control de radio ya existente (y el del PRP de control de radio cuando llegue).
- Para la recepcion de satelites: los pasos de satelite ya existentes y, opcionalmente, un receptor SDR y SatDump instalado.

---

## Comportamiento Esperado

### Flujo Principal

1. Memorias: el usuario abre la libreta de memorias, importa un fichero o crea memorias a mano, las agrupa (por ejemplo "Repetidores locales", "Satelites", "Emergencias"), las ordena, busca y edita; las exporta o aplica una a la radio.
2. Calculadoras: el usuario elige una (dipolo, vertical, yagi, balun, perdidas de linea, ROE), introduce valores o usa el ejemplo precargado, y ve el resultado con la explicacion y un esquema; puede guardar el calculo con nombre y compartirlo como texto.
3. Perdidas: el usuario elige tipo de cable, longitud, frecuencia y, opcionalmente, la ROE; ve perdida adaptada, perdida extra por ROE, perdida total y potencia en antena.
4. Satelites: en la lista de pasos, el usuario pulsa "Preparar recepcion"; si SatDump esta configurado, la aplicacion lo lanza con el satelite, la hora y la salida; al terminar muestra las imagenes generadas en una galeria.
5. Simulacion opcional: si el usuario tiene un simulador de antenas instalado y lo activa, puede enviarle el diseno y ver impedancia y ganancia.

### Casos Limite

- Si el fichero de memorias tiene una cabecera distinta o columnas desconocidas: se importa lo reconocible y se informa de las columnas ignoradas; nunca se pierde el fichero original.
- Si el fichero tiene frecuencias fuera de las bandas de radioaficion: se importan con aviso (puede ser de uso comercial o PMR) y quedan marcadas.
- Si hay memorias duplicadas (misma frecuencia, modo y tonos): se ofrece fusionar, omitir o importar de todos modos.
- Si se pide un yagi de mas elementos de los soportados: se explica el limite y se ofrece el mas cercano.
- Si el calculo da una longitud irreal (por ejemplo, menos de 1 cm): se rechaza con explicacion.
- Si la ROE es 1 o la frecuencia sale del rango de la tabla del cable: se explica la extrapolacion y se marca como estimacion.
- Si SatDump no esta instalado, tiene otra version o termina con error: se muestra el motivo y la salida de la herramienta; la aplicacion sigue funcionando.
- Si el simulador externo se cuelga: se cancela por tiempo maximo y se libera.
- Si el usuario no tiene radio conectada: "Aplicar a la radio" se desactiva con la razon.

---

## Delta de Especificacion

> No existen `docs/specs/memorias-radio.md`, `docs/specs/calculadoras-antena.md` ni `docs/specs/integracion-satdump.md`: todo es AÑADIDO. La Fase 0 documenta las herramientas actuales.

**Spec viva afectada:** `docs/specs/herramientas-extra.md`

### AÑADIDO

#### Requisito: Libreta de memorias
El sistema DEBE permitir crear, editar, agrupar, buscar, ordenar y borrar memorias de radio con frecuencia, modo, tonos, separacion de repetidor, potencia y notas.

- **CUANDO** el usuario crea una memoria valida **ENTONCES** aparece en su grupo.
- **CUANDO** el usuario borra una memoria **ENTONCES** se pide confirmacion y se puede deshacer durante la sesion.
- **CUANDO** el usuario busca por nombre o frecuencia **ENTONCES** ve solo las coincidentes.

#### Requisito: Importacion de memorias
El sistema DEBE importar memorias desde ficheros de hoja de calculo compatibles con CHIRP y desde su propio formato, validando cada fila.

- **CUANDO** el fichero es valido **ENTONCES** todas las filas se importan.
- **CUANDO** una fila es invalida **ENTONCES** se rechaza con motivo y las demas se importan.
- **CUANDO** hay columnas desconocidas **ENTONCES** se ignoran y se informa de ellas.
- **CUANDO** hay duplicados **ENTONCES** el usuario elige fusionar, omitir o importar todos.

#### Requisito: Exportacion de memorias
El sistema DEBE exportar memorias en formato compatible con CHIRP y en formato propio completo, sin perdida en la ida y vuelta del formato propio y avisando de los campos sin equivalente en el formato CHIRP.

- **CUANDO** el usuario exporta en formato propio y reimporta **ENTONCES** obtiene las mismas memorias.
- **CUANDO** una memoria usa un campo sin equivalente en el formato elegido **ENTONCES** se avisa de lo que no se exporta.

#### Requisito: Aplicar una memoria a la radio activa
El sistema DEBE permitir poner la frecuencia y el modo de una memoria en la radio conectada.

- **CUANDO** el usuario aplica una memoria con la radio conectada **ENTONCES** la radio cambia a esa frecuencia y modo.
- **CUANDO** no hay radio conectada **ENTONCES** la accion esta desactivada con su motivo.

#### Requisito: Calculadora de dipolo y vertical
El sistema DEBE calcular las longitudes de un dipolo de media onda y de una vertical de cuarto de onda con factor de velocidad ajustable.

- **CUANDO** el usuario introduce una frecuencia valida **ENTONCES** ve las longitudes total y por brazo con las hipotesis usadas.
- **CUANDO** la frecuencia es menor o igual a 0 **ENTONCES** se rechaza con mensaje.

#### Requisito: Calculadora de yagi
El sistema DEBE proponer longitudes y separaciones de elementos para yagis de 2 a 6 elementos a partir de tablas de diseno publicadas.

- **CUANDO** el usuario elige frecuencia y numero de elementos **ENTONCES** ve longitud y posicion de cada elemento y la ganancia orientativa.
- **CUANDO** el diseno es una aproximacion **ENTONCES** se indica la fuente y el margen de error esperado.

#### Requisito: Calculadora de balun y transformadores
El sistema DEBE calcular la relacion de transformacion necesaria y las longitudes de los baluns de cable coaxial mas habituales.

- **CUANDO** el usuario introduce las impedancias de origen y de carga **ENTONCES** ve la relacion y el tipo recomendado.
- **CUANDO** elige un balun de cable **ENTONCES** ve la longitud con el factor de velocidad del cable.

#### Requisito: Perdidas de linea y ROE
El sistema DEBE calcular la perdida de un cable por tipo, longitud y frecuencia, la perdida adicional por ROE y la potencia que llega a la antena, y convertir entre ROE, coeficiente de reflexion y perdida de retorno.

- **CUANDO** el usuario introduce cable, longitud, frecuencia y potencia **ENTONCES** ve perdida y potencia en antena.
- **CUANDO** anade la ROE **ENTONCES** ve la perdida adicional y la total.
- **CUANDO** introduce potencia directa y reflejada **ENTONCES** ve la ROE resultante.

#### Requisito: Explicacion y guardado de calculos
El sistema DEBE mostrar la formula, las unidades y las hipotesis de cada calculo y permitir guardarlo con nombre y exportarlo como texto.

- **CUANDO** el usuario guarda un calculo **ENTONCES** queda disponible para reabrirlo con los mismos valores.
- **CUANDO** el usuario exporta un calculo **ENTONCES** obtiene un texto con entradas, resultados y formulas.

#### Requisito: Simulador externo de antenas opcional
El sistema DEBE permitir, de forma opcional, enviar un diseno a un simulador de antenas ya instalado por el usuario y mostrar impedancia y ganancia.

- **CUANDO** el simulador no esta configurado **ENTONCES** la funcion esta desactivada y explica como activarla.
- **CUANDO** el simulador tarda mas del tiempo maximo **ENTONCES** se cancela y se informa.
- **CUANDO** se activa por primera vez **ENTONCES** se muestra la licencia del simulador y el usuario debe aceptar.

#### Requisito: Integracion opcional con SatDump
El sistema DEBE permitir configurar la ruta de SatDump, preparar la recepcion para un paso de satelite, lanzarlo como proceso externo y mostrar las imagenes que genere.

- **CUANDO** el usuario pulsa "Preparar recepcion" con SatDump configurado **ENTONCES** se lanza con los parametros del paso.
- **CUANDO** SatDump no esta configurado **ENTONCES** se explica como instalarlo y donde indicar su ruta.
- **CUANDO** SatDump termina con error **ENTONCES** se muestra el motivo y la salida.
- **CUANDO** termina bien **ENTONCES** las imagenes aparecen en la galeria del paso.

#### Requisito: Funcionamiento sin herramientas externas
El sistema DEBE funcionar completo sin SatDump ni simulador de antenas.

- **CUANDO** no hay herramientas externas **ENTONCES** memorias y calculadoras funcionan y las funciones externas explican como activarse.

#### Requisito: Descarte de EchoLink
El sistema NO DEBE ofrecer integracion con EchoLink.

- **CUANDO** el usuario busca EchoLink en la ayuda **ENTONCES** encuentra la explicacion de por que no esta incluido y alternativas abiertas.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- **Herramientas existentes:** `Servicio/Views/Operacion/Herramientas.cshtml` y `Web/Views/Utilidades/Herramientas.cshtml` con `wwwroot/js/herramientas.js` (modulo `Herramientas`): conversor de potencia (dBm, W, mW) y distancia/azimut entre localizadores (Haversine). El script existe duplicado en Servicio y Web y los dos ficheros difieren. No hay calculadoras de antena, ROE ni perdidas.
- **Memorias:** no existe nada ("memorias") en el codigo ni tabla en `SCHEMA.md`. `IControlRig` ofrece `CambiarFrecuenciaAsync(Frecuencia)` y `CambiarModoAsync(ModoOperacion, SubModoOperacion?)`; `Frecuencia` es un `readonly record struct` con `Hz` (long).
- **Satelites:** `IServicioSatelites` (`ObtenerSatelitesAsync`, `CalcularPosicionAsync`, `PredecirPasosAsync`, `ObtenerProximoPasoAsync`), `CalculadorOrbital` y `SatelitesApiController` (`api/satelites`). No hay referencias a SatDump. `Nativo.Sdr` encapsula SoapySDR (P/Invoke).
- **Contexto de datos:** `ContextoRadioAficionado` tiene solo `Qsos` y `Activaciones`; las configuraciones Fluent son compartidas entre SQLite y Postgres (ADR-008). Las migraciones de SQLite viven en `Infraestructura.Sqlite/Migraciones` y Escritorio, Movil y Servicio llaman a `Database.Migrate()` al arrancar (verificado). La Web aplica `RateLimitingMiddleware` (util para calculadoras publicas). No verificado: si Escritorio y Servicio comparten el mismo fichero SQLite (`RutaBaseDatos`) o cada uno tiene el suyo.
- **Cumplimiento y radio:** existe `IServicioCompliance` en Dominio (usado para el aviso de limites de licencia). `PanelRigViewModel` usa el control de radio de Escritorio, que el PRP de control de radio sustituira por un cliente del Servicio; `PanelMemoriasViewModel` depende solo de `IControlRig` para funcionar con ambos.
- **Formato CHIRP:** el formato de hoja de calculo generico de CHIRP usa una cabecera del estilo `Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,cToneFreq,DtcsCode,DtcsPolarity,Mode,TStep,Skip,Comment` (versiones recientes anaden columnas como potencia y modo cruzado). Esto se recuerda de la documentacion publica y **no esta verificado**: la Fase 1 lo contrasta con un fichero real exportado por el usuario o con la documentacion oficial y, si difiere, se ajusta el lector tolerante. Si no hay fichero real, se asume el formato recordado (Regla 4) y se anota en `PENDIENTES.md` con como comprobarlo (exportar un fichero desde CHIRP e importarlo) y que hacer si falla (ajustar el lector tolerante a las columnas reales).
- **Licencias de herramientas externas (no verificado, revisar en Fase 1):** SatDump se distribuye bajo GPL-3.0; invocarlo como proceso separado instalado por el usuario no obliga a cambiar la licencia del producto, pero no se distribuye con el. De NEC-2 se sabe que el codigo original es de dominio publico, y las implementaciones libres (como nec2c) tienen licencias propias; se usa solo como proceso externo instalado por el usuario y se muestra su licencia. Su linea de comandos exacta tampoco esta verificada.
- **Formulas:** los calculos de dipolo, vertical y balun son de formula cerrada (frecuencia, factor de velocidad). Las perdidas de cable usan tablas de atenuacion de catalogo por tipo y frecuencia, interpoladas; los datos de catalogo y su fuente se registran en la Fase 1 (no verificados).

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Donde vive el calculo | Motor en C# puro en Dominio, expuesto por API en Servicio y Web; los scripts solo dibujan la entrada y el resultado, sin repetir formulas (evita la duplicacion actual) |
| Almacen de memorias | Tabla propia en el contexto principal con migracion de SQLite; solo en Servicio, Escritorio y Movil si usan la misma base (no se sincroniza con la Web en este PRP). Tras el PRP de control de radio, Escritorio accede a las memorias por la API del Servicio para no tener dos copias; hasta entonces cada aplicacion usa su base local. En Postgres la entidad se mantiene fuera del modelo (`Ignore` si el proveedor es Npgsql) para que la linea base de migraciones de Postgres de `prp-saneamiento-tecnico` no la incluya (no verificado que sea viable: se confirma en la Fase 2) |
| Formato de memorias | Lector tolerante de CHIRP y formato propio completo; sin controladores de radio |
| Calculos guardados | Se guardan como memorias de calculo en la configuracion JSON local (no BD), por ser pequenos y personales |
| Tablas de cable | Fichero de datos editable por el usuario con tipos incluidos y sus fuentes anotadas |
| Yagi | Tablas de diseno publicadas con orientacion de ganancia; no es una simulacion y se avisa |
| Simulacion NEC | Opcional, proceso externo con tiempo maximo y sin shell; el usuario instala y acepta la licencia; si no se aprueba la licencia en revision, la funcion queda como idea futura (decision asumida: se implementa la Fase 6 y se anota en `PENDIENTES.md` la revision de licencia; si el usuario la rechaza, se desactiva sin borrar codigo) |
| Resiliencia (Art. 19) | Las herramientas externas se llaman con tiempo maximo y, tras 3 fallos seguidos, el adaptador se desactiva temporalmente (interruptor de circuito) con mensaje y reactivacion manual |
| SatDump | Proceso externo, ruta configurable, perfiles de recepcion por tipo de satelite; no se incluye ni se enlaza; salida a carpeta propia con limpieza configurable |
| Web publica | Calculadoras publicas sin sesion y con limite de peticiones; memorias y herramientas externas solo en la app de casa y escritorio (necesitan acceso local) |
| EchoLink | Descartado (protocolo propietario) |

### Arquitectura Afectada

- **Capa Dominio:** `MemoriaRadio` (entidad), `GrupoMemorias`, `ModoDuplex`, `IRepositorioMemorias`, `ILectorMemorias`, `IEscritorMemorias`, motor `CalculadorAntenas` (dipolo, vertical, yagi, balun), `CalculadorLineaTransmision` (perdida, ROE, perdida de retorno), `CatalogoCables`, `IEjecutorHerramientaExterna`. Sin dependencias nuevas.
- **Capa Aplicacion:** casos de uso de importar, exportar, deduplicar y aplicar memorias; casos de uso de calculo y de preparacion de recepcion de satelite.
- **Capa Infraestructura:** `LectorMemoriasChirp`, `EscritorMemoriasChirp`, `LectorMemoriasPropio`, `RepositorioMemorias`, `EjecutorProcesoExterno` (lista de argumentos sin shell, tiempo maximo, salida acotada), `AdaptadorSatDump`, `AdaptadorSimuladorNec`, `GeneradorTarjetasNec`.
- **Infraestructura.Sqlite:** migracion de `MemoriasRadio` (Art. 15), SQL revisado.
- **Servicio:** controladores API de memorias, calculadoras, satelites externos; paneles Razor con vanilla JS e i18n; galeria de imagenes de SatDump.
- **Web publica:** solo la API de calculadoras y su pagina (sin memorias ni herramientas externas).
- **Escritorio:** `PanelMemoriasViewModel`, `PanelCalculadorasViewModel` y vistas Avalonia; accion "aplicar a la radio".
- **Compartido:** DTOs de calculo.

### Modelo de Datos

Verificado contra `SCHEMA.md`: la tabla no existe. Entra en `ContextoRadioAficionado` sin `ToTable(...)` (ADR-008: SQLite deriva el nombre del `DbSet` `MemoriasRadio`; si algun dia se crea en Postgres, se mapea a `memorias_radio`). La Web no aplica `Migrate()`, por lo que Postgres no se ve afectado.

| Tabla | Columna | Tipo | Descripcion |
|-------|---------|------|-------------|
| MemoriasRadio | Id | guid, PK | Identificador |
| MemoriasRadio | Grupo | texto, no nulo | Nombre del grupo (por defecto "General") |
| MemoriasRadio | Nombre | texto, no nulo, max 32 | Etiqueta de la memoria |
| MemoriasRadio | FrecuenciaHz | entero largo, `CHECK (FrecuenciaHz > 0)` | Frecuencia de recepcion |
| MemoriasRadio | Duplex | texto, `CHECK (Duplex IN ('Ninguno','Mas','Menos','Split'))` | Tipo de separacion |
| MemoriasRadio | SeparacionHz | entero largo, nulo | Separacion o frecuencia de transmision |
| MemoriasRadio | Modo | texto, no nulo | Modo (FM, USB, LSB, CW, AM, ...) |
| MemoriasRadio | TipoTono | texto, `CHECK (TipoTono IN ('Ninguno','Tono','TSQL','DTCS','Cruzado'))` | Tipo de tono |
| MemoriasRadio | TonoRxHz10 / TonoTxHz10 | entero, nulos | Tonos en decimas de Hz |
| MemoriasRadio | CodigoDtcs | entero, nulo | Codigo DTCS |
| MemoriasRadio | PotenciaVatios | real, nulo | Potencia |
| MemoriasRadio | Orden | entero | Posicion en el grupo |
| MemoriasRadio | Notas | texto, nulo | Comentario |
| MemoriasRadio | FechaCreacion | texto ISO "O" | Coherente con el resto del modelo (DEUDA de fechas) |
| MemoriasRadio | (Grupo, Nombre, FrecuenciaHz, Modo) | indice | Deteccion de duplicados (no unico: el usuario puede forzar duplicados) |

### Integraciones

- SatDump (proceso local, opcional, GPL-3.0, no distribuido): linea de comandos y pipelines a verificar en la Fase 5 contra su documentacion.
- Simulador NEC (proceso local, opcional): licencia y linea de comandos a verificar en la Fase 6.
- Formato CHIRP (fichero): contrastado en la Fase 1.
- Paquetes NuGet: ninguno nuevo previsto (lectura de hojas de calculo con codigo propio, sin dependencias; a verificar con Art. 22 si se opta por un paquete).

### Contrato de Errores

| Escenario | Codigo HTTP | Mensaje / cuerpo |
|-----------|-------------|------------------|
| Entrada de calculo invalida (frecuencia, ROE, longitud) | 400 | Campo y motivo |
| Fichero de memorias vacio, ilegible o demasiado grande (mayor de 5 MB) | 400 / 413 | Motivo; el fichero original no se modifica |
| Memoria o calculo no encontrado | 404 | "No encontrado" |
| Importacion en curso | 409 | "Importacion en curso" |
| Herramienta externa no configurada o ausente | 503 | Causa y accion recomendada |
| Herramienta externa excede el tiempo | 504 | "La herramienta no respondio a tiempo" |
| Error interno | 500 | Mensaje generico, detalle en log con CorrelationId |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (verificado el 2026-11-23: no existe todavia; lo crea `prp-saneamiento-tecnico`. Si ya existe al archivar este PRP se actualiza; si no, se crea con la arquitectura vigente mas este delta).

- **AÑADIDO:** entidad y tabla `MemoriasRadio`, `CalculadorAntenas`, `CalculadorLineaTransmision`, `CatalogoCables`, lectores y escritores de memorias, `EjecutorProcesoExterno`, `AdaptadorSatDump`, `AdaptadorSimuladorNec`, paneles en Servicio y Escritorio, API de calculadoras en Servicio y Web, ADR de motor de calculo unico en C# y herramientas externas como proceso (numero provisional ADR-014; varios PRP proponen el mismo numero, se asigna el siguiente libre al archivar).
- **MODIFICADO:** `herramientas.js` y vistas de herramientas (se anaden calculadoras sin quitar las existentes), `DbContext` compartido (nuevo `DbSet`).
- **ELIMINADO:** nada.

Invariantes: Dominio sin dependencias de infraestructura; procesos externos sin shell y con lista de argumentos; ninguna herramienta externa distribuida; Web publica sin acceso a memorias; no contradice ADR-001 a ADR-008 (respeta ADR-007: la Web no accede a hardware ni a herramientas locales, y ADR-008: sin `ToTable` explicito en la entidad nueva).

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Proteger lo existente (Art. 5 y 7).
**Entregable:** `docs/specs/herramientas-extra.md` con el comportamiento actual de las herramientas; tests de caracterizacion del conversor de potencia y de la distancia entre localizadores (extraidos a funciones probables sin cambiar resultados).

### Fase 1: Motor de calculo
**Objetivo:** Calculadoras correctas y verificadas.
**Entregable:** `CalculadorAntenas`, `CalculadorLineaTransmision`, `CatalogoCables` con fuentes, casos de referencia (5 por calculadora, error menor del 1 %), explicacion de formulas, trazador de ROE, calculadoras de acoplador, de radiales y de horizonte, comparador de cables (los calculos puros de las ideas incorporadas; su pantalla va en la Fase 7); contraste del formato CHIRP con fichero real o anotacion en `PENDIENTES.md`.
**Depende de:** Fase 0

### Fase 2: Memorias (datos y ficheros)
**Objetivo:** Libreta y formatos.
**Entregable:** `MemoriaRadio`, migracion, repositorio, lectores y escritores (CHIRP tolerante y propio), validacion por fila, deduplicado, tests de ida y vuelta.
**Depende de:** Fase 0

### Fase 3: API y paneles
**Objetivo:** Que el usuario lo use.
**Entregable:** controladores, paneles Servicio y Escritorio, pagina publica de calculadoras con limite de peticiones, ayuda y estados (Art. 12), i18n (Art. 1), temas; "aplicar a la radio" con verificacion previa de limites de licencia mediante `IServicioCompliance`; articulo de ayuda sobre EchoLink (por que no esta incluido y alternativas abiertas); guardado de calculos con nombre y notas y exportacion como texto.
**Depende de:** Fases 1 y 2

### Fase 4: Proceso externo seguro
**Objetivo:** Base comun para herramientas externas.
**Entregable:** `EjecutorProcesoExterno` (sin shell, tiempo maximo, salida acotada, carpeta temporal privada, interruptor de circuito tras 3 fallos seguidos), pruebas con ejecutable falso.
**Depende de:** Fase 0

### Fase 5: SatDump
**Objetivo:** Preparar y lanzar la recepcion de satelites.
**Entregable:** `AdaptadorSatDump`, ruta configurable, perfiles por tipo de satelite, boton en pasos, galeria, limpieza de salidas; linea de comandos verificada contra la documentacion.
**Depende de:** Fases 3 y 4

### Fase 6 (opcional): Simulador de antenas externo
**Objetivo:** Simulacion bajo demanda.
**Entregable:** `GeneradorTarjetasNec`, `AdaptadorSimuladorNec`, vista de resultados; condicionada a la revision de licencia.
**Depende de:** Fases 3 y 4

### Fase 7: Ampliaciones incorporadas
**Objetivo:** Completar el conjunto.
**Entregable:** pantallas del trazador de ROE frente a frecuencia, de acopladores, de radiales, de horizonte y del comparador de cables, hoja imprimible de memorias y aviso de limites de licencia al aplicar una memoria (ver Ampliaciones; el motor de calculo viene de la Fase 1).
**Depende de:** Fase 3

### Fase 8: Cierre
**Objetivo:** Documentar.
**Entregable:** ADR de motor de calculo y herramientas externas, `docs/specs/herramientas-extra.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, SCHEMA.md.
**Depende de:** Fase 7

---

## Pre-Mortem

1. **Riesgo tecnico:** el formato real de CHIRP no coincide con el recordado, o la linea de comandos de SatDump o del simulador cambia entre versiones, y la importacion o el lanzamiento fallan en silencio.
2. **Riesgo funcional:** una calculadora devuelve una longitud ligeramente erronea (factor de velocidad, tablas de yagi mal aplicadas) y el usuario corta una antena mal.
3. **Riesgo operativo:** la ejecucion de procesos externos abre un fallo de seguridad (argumentos con datos de usuario, ruta manipulada) o deja procesos colgados y archivos temporales.

**Mitigaciones:**
- Riesgo 1: lector tolerante con informe de columnas ignoradas; contraste con un fichero real en la Fase 1 y registro de version de la herramienta; ante un error, mostrar salida y no inventar resultados.
- Riesgo 2: casos de referencia publicados con tolerancia, formula visible junto a cada resultado, aviso de "calculo orientativo; ajustar con analizador" y tablas de yagi con su fuente.
- Riesgo 3: ejecutor sin shell con lista de argumentos, ruta validada y fijada por el usuario, tiempo maximo, salida acotada, limpieza garantizada y test de que un nombre con caracteres especiales no se interpreta.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta
1. Importar listas de repetidores desde ficheros CSV de directorios publicos (como fichero que aporta el usuario, sin descargar nada).
2. Trazador de ROE frente a frecuencia a partir de puntos medidos con el analizador (el usuario escribe o pega los puntos).
3. Calculadora de acopladores y de bobinas de carga (valores de L y C para adaptar impedancias).
4. Calculadora de radiales y plano de tierra para verticales.
5. Memorias de calculo con nombre y notas, exportables como texto.

### Ronda 2 — Lo que se escapa a otros
1. Importar y exportar el formato de memorias de otros programas de radio y de listados de canales PMR y de emergencias, con aviso si la frecuencia no es de radioaficion.
2. Calculadora de presupuesto de enlace (potencia, ganancias, perdidas, sensibilidad) para VHF/UHF y satelites.
3. Calculadora de distancia al horizonte y alcance en VHF segun alturas de antena.
4. Perfil de recepcion de SatDump por tipo de satelite (APT, LRPT, HRPT) con valores razonables.
5. Impresion de una hoja de memorias para llevar en la mochila (tabla imprimible).

### Ronda 3 — Lo que nadie ha pensado
1. Comparador de dos antenas o dos cables lado a lado con la diferencia en dB.
2. Modo "campo": calculadoras con teclado numerico grande y sin conexion, optimizadas para pantalla de movil.
3. Alertas de memoria caducada (repetidor cambiado o cerrado) con la fecha de ultima verificacion por memoria.
4. Cuaderno de antenas del usuario: cada antena construida con sus medidas reales y la ROE medida, para comparar teoria y practica.
5. Verificador de limites de potencia y bandas por licencia al aplicar una memoria (se apoya en el modulo de cumplimiento normativo existente).

**Se incorporan al alcance:** R1 puntos 2, 3, 4 y 5 (Fases 1 y 7); R2 puntos 3, 4 y 5 (Fases 1, 5 y 7); R3 puntos 1 y 5 (Fases 3 y 7).
**Pasan a PRP futuro (ROADMAP):** R1 punto 1 (repetidores desde directorios, depende de licencia de datos), R2 puntos 1 y 2 (PMR y presupuesto de enlace, un PRP de utilidades de enlace), R3 puntos 2, 3 y 4 (modo campo con movil, caducidad de memorias y cuaderno de antenas).

**Escenarios de las ideas incorporadas (completan el Delta):**

- **CUANDO** el usuario pega puntos de ROE medidos **ENTONCES** ve la curva de ROE frente a frecuencia y la frecuencia de mejor adaptacion.
- **CUANDO** el usuario pide un acoplador **ENTONCES** ve los valores de L y C para adaptar las impedancias dadas.
- **CUANDO** el usuario pide radiales **ENTONCES** ve numero y longitud recomendados por banda.
- **CUANDO** el usuario calcula el horizonte **ENTONCES** ve la distancia para las alturas dadas.
- **CUANDO** el usuario elige un perfil de satelite **ENTONCES** se rellenan los parametros de recepcion del tipo correspondiente.
- **CUANDO** el usuario imprime la hoja de memorias **ENTONCES** obtiene una tabla legible en una pagina.
- **CUANDO** el usuario compara dos cables **ENTONCES** ve la diferencia de perdida en dB.
- **CUANDO** el usuario aplica una memoria fuera de los limites de su licencia **ENTONCES** se le avisa antes de cambiar la radio.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`; JS con `'use strict'`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A.
- **Testing:** unitarios (calculadoras con casos de referencia, lectores y escritores, ejecutor con ejecutable falso) e integracion (controladores, migracion); todos pasan (`dotnet test`); el test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/herramientas-extra.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** servicios en DI de Servicio, Escritorio y Web (solo calculadoras); migracion aplicada; `SCHEMA.md` actualizado.
- **Seguridad:** `/project:seguridad`; procesos externos sin shell, ruta validada, tiempo maximo; ficheros importados con limite de tamano.
- **Documentacion:** CHANGELOG.md, ESTRUCTURA.md, ADR de motor de calculo; licencias de herramientas externas anotadas.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n aplicado (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- `herramientas.js` esta duplicado en Servicio y Web y los dos ficheros ya difieren.
- No verificado: formato exacto de CHIRP y linea de comandos de SatDump y del simulador.

### Anti-Patrones Descubiertos
- Formulas repetidas en script y en servidor llevan a resultados distintos.

### Soluciones Utiles
- (pendiente)
