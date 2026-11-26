# PRP: Pruebas extremo a extremo con hardware real (radio, SDR, emuladores) y registro de resultados

**Fecha:** 2026-11-23
**Autor:** Claude (con Felipe Costales)
**Estado:** Borrador (decisiones tomadas con las opciones recomendadas, Regla 1)
**Veredicto:** go
**Proyecto:** RadioAficionado

---

# PARTE A — QUE (sin tecnologia)

## Objetivo

Que el usuario pueda comprobar, con su propio equipo y sin conocimientos de programacion, que la plataforma funciona de verdad con una radio real, un receptor SDR real y un telefono (emulado o fisico): con guias paso a paso, listas de comprobacion, herramientas que miden y verifican, y un registro de resultados que se pega en `PENDIENTES.md`. Como el usuario no esta presente durante la construccion, el PRP define con precision que se da por supuesto mientras se construye y que se comprueba al final.

## Por Que

| Problema | Solucion |
|----------|----------|
| Todo el codigo de control de radio, SDR y movil se prueba solo con simulados: nadie ha comprobado que funcione con hardware real | Plan de pruebas reales con identificadores, resultado esperado y metrica |
| El usuario no esta durante la construccion y el trabajo no se puede parar a esperar | Se construye asumiendo que funciona y cada supuesto queda anotado con como comprobarlo |
| Probar con una radio real tiene riesgos (transmitir por error, dejar el PTT pegado) | Pruebas de transmision con avisos, carga artificial, duracion maxima y liberacion siempre |
| Montar el entorno de pruebas (emulador, drivers, motor de la radio) es lioso | Guias paso a paso y un verificador de entorno que dice que falta y como instalarlo |
| Un resultado "me va mal" sin datos no se puede arreglar | Herramienta que genera un informe con version, sistema, medidas y errores, sin datos secretos |
| Un test que se salta por falta de hardware parece verde y engana | Resumen que separa "pasa", "falla" y "no probado" y convierte cada "no probado" en un pendiente |
| No hay forma de comparar con otros programas ni de repetir una prueba | Metricas reproducibles (latencias, muestras perdidas) y fichas de compatibilidad por modelo de radio |

## Criterios de Exito

- [ ] Existe una guia paso a paso para cada uno de los 5 escenarios (radio real, transmision con carga artificial, SDR real, emulador Android, simulador iOS) y una guia de extremo a extremo; un usuario sin conocimientos tecnicos completa la del radio real en menos de 30 minutos. *(Prueba de usuario manual.)*
- [ ] El verificador de entorno responde en menos de 10 s y para cada elemento ausente indica que es y como instalarlo (100 % de los elementos comprobados).
- [ ] El 100 % de las pruebas que necesitan hardware se saltan sin fallar cuando no hay hardware, y el resumen las lista como "no probadas" con su identificador.
- [ ] 0 pruebas de transmision se ejecutan sin una orden explicita del usuario, un aviso de carga artificial y una confirmacion escrita.
- [ ] Cada prueba de transmision dura como maximo 2 s de transmision pedida por la herramienta y deja el PTT liberado en el 100 % de los casos, incluso si la prueba falla o se cancela. Hay tres excepciones, todas con confirmacion escrita adicional y un tope duro de 12 s por prueba: `HW-PTT-06` (comprueba el limite de tiempo con el limite del perfil reducido a 10 s, nunca con 180 s reales), y las pruebas de corte (`HW-MOV-04`, `HW-MOV-05` y la de corte de red de `HW-E2E`), cuya duracion es el tiempo hasta la liberacion por falta de latido (2 s) mas el margen de 2 s de la prueba.
- [ ] El informe de resultados se genera en menos de 5 s y tiene 0 apariciones de contrasenas, claves, tokens o direcciones IP.
- [ ] La herramienta mide la latencia de cambio de frecuencia y de PTT y la compara con los umbrales del PRP de control de radio (500 ms y 200 ms, percentil 95), indicando "cumple", "no cumple" o "no concluyente" (menos de 50 muestras validas).
- [ ] El resumen final muestra un semaforo y el porcentaje de comprobaciones confirmadas, y nunca cuenta una prueba "no probada" como superada (100 % de las ejecuciones).
- [ ] El 100 % de los supuestos hechos durante la construccion aparece en la matriz de supuestos con: que se asumio, como comprobarlo y que hacer si no es cierto.

**Criterios como escenario:**

- [ ] **CUANDO** el usuario ejecuta las pruebas sin radio conectada **ENTONCES** ninguna falla, todas las que requieren radio se marcan "no probadas" y el resumen las enumera.
- [ ] **CUANDO** el usuario pide una prueba de transmision **ENTONCES** la herramienta muestra el aviso de carga artificial y baja potencia, exige escribir una confirmacion y libera el PTT al terminar.
- [ ] **CUANDO** el usuario termina una guia **ENTONCES** obtiene un bloque de resultados listo para pegar en `PENDIENTES.md`.
- [ ] **CUANDO** el usuario registra un resultado **ENTONCES** las lineas existentes de `PENDIENTES.md` no se modifican; el resultado se anade al final como entrada nueva.
- [ ] **CUANDO** el usuario ejecuta la herramienta en modo simulado **ENTONCES** todo el circuito se recorre contra dispositivos simulados, no se toca hardware y el informe lo marca como "simulado".
- [ ] **CUANDO** una comprobacion falla **ENTONCES** el informe incluye lo necesario para reabrirla como tarea (version, sistema, ajustes, medidas y mensaje de error).

## Restricciones

- Ninguna prueba transmite sin confirmacion humana explicita; la primera guia de transmision exige carga artificial o potencia minima y una frecuencia permitida por la licencia del usuario. Antes de transmitir se recuerda por escrito que solo se transmite en frecuencias y potencias permitidas por la licencia del usuario.
- Las credenciales de la cuenta web que necesite la prueba extremo a extremo se piden de forma interactiva o por variable de entorno; nunca se aceptan como argumento de linea de ordenes, nunca se escriben en el informe ni en el historial del terminal que genera la herramienta, y se descartan al terminar (Art. 6).
- Las pruebas con hardware nunca se ejecutan en la integracion continua ni forman parte de la compuerta de `dotnet test` en rojo: se saltan solas.
- No se envian informes, datos ni credenciales a servicios externos: el usuario los copia y pega a mano (Art. 6).
- Los informes no incluyen datos secretos; los datos personales (indicativo) solo si el usuario lo acepta.
- No se modifica el codigo del producto: este PRP anade herramientas, pruebas y documentacion.
- No hay acceso a iOS desde Windows sin un Mac: las pruebas de iOS requieren un Mac del usuario o un servicio de compilacion en la nube; sin ellos quedan como pendiente.
- La herramienta nunca modifica lineas existentes de `PENDIENTES.md` (Art. 5): solo anade entradas nuevas.

## Dependencias

- `prp-control-rig-hamlib` (Fases 1 a 3 para probar conexion, CAT y PTT; Fase 4 para el relay).
- `prp-ptt-gpio-cm108` (para las pruebas de PTT por tarjeta y por pin).
- `prp-movil-control-remoto` (para las pruebas en emulador y telefono).
- `prp-sdr-avanzado` (parcialmente: las pruebas de SDR de este PRP cubren lo que ya existe hoy).
- Hardware y cuentas del usuario: una radio con interfaz de control, un receptor SDR, un emulador Android, un Mac para iOS (opcional) y la web publica.

---

## Comportamiento Esperado

### Flujo Principal

1. El usuario abre la guia del escenario que quiere probar (por ejemplo, "radio real") y ejecuta el verificador de entorno.
2. El verificador muestra una lista con semaforo: motor de la radio presente, puertos serie detectados, receptor SDR detectado, emulador disponible, version de la app y de la web. Para cada elemento en rojo dice como arreglarlo.
3. El usuario sigue la guia: la herramienta le va pidiendo cada paso, ejecuta la comprobacion y muestra "pasa", "falla" o "no probada" con la medida.
4. Las pruebas que transmiten piden aviso y confirmacion escrita antes de empezar y duran como maximo 2 s.
5. Al terminar, la herramienta genera un informe y un bloque de resultados en formato de lista de comprobacion.
6. El usuario pega ese bloque en `PENDIENTES.md` (o pide a la herramienta que lo anada al final) y marca como confirmadas las entradas que corresponda.
7. Si algo falla, el usuario copia el informe y lo comparte para reabrirlo como tarea.

### Casos Limite

- Si no hay hardware: todo se salta, el resumen lo dice y no se produce ningun error.
- Si el hardware esta presente pero ocupado por otro programa (por ejemplo, otro programa tiene el puerto): se informa de que esta ocupado y no se insiste.
- Si la prueba de PTT no se confirma por escrito: no se ejecuta y se registra "cancelada por el usuario".
- Si el usuario cancela una prueba de transmision a medias: el PTT se libera de inmediato.
- Si el emulador no arranca (virtualizacion desactivada en el equipo): la guia explica como activarla y ofrece probar solo en un telefono fisico.
- Si el usuario no tiene un Mac: la guia de iOS lo indica, se anota como pendiente y se compila la app iOS en un servicio en la nube solo para comprobar que construye.
- Si el servidor publico no esta disponible: las pruebas extremo a extremo se pueden hacer contra una instalacion local de la web (la guia lo explica).
- Si el informe contiene un dato que parece secreto: se sustituye por una marca y se avisa.

---

## Delta de Especificacion

> Spec viva `docs/specs/pruebas-hardware.md` no existe todavia: todo es AÑADIDO. Area de verificacion, sin comportamiento previo del producto.

**Spec viva afectada:** `docs/specs/pruebas-hardware.md`

### AÑADIDO

#### Requisito: Verificacion del entorno
El sistema DEBE comprobar si el equipo tiene lo necesario para cada escenario de prueba y explicar como conseguir lo que falte.

- **CUANDO** el usuario ejecuta el verificador **ENTONCES** ve el estado de cada elemento (presente, ausente, no verificable) en menos de 10 s.
- **CUANDO** el usuario ejecuta el verificador en modo simulado **ENTONCES** los elementos se muestran como "simulado" y ninguno cuenta como presente.
- **CUANDO** falta un elemento **ENTONCES** se indica que es, para que sirve y como instalarlo en el sistema actual.
- **CUANDO** el verificador no puede comprobar un elemento **ENTONCES** lo marca "no verificable" y no lo da por bueno.

#### Requisito: Pruebas que se saltan solas sin hardware
El sistema DEBE saltar sin fallar toda prueba que necesite hardware cuando este no este disponible, y NO DEBE contarlas como superadas.

- **CUANDO** se ejecutan las pruebas sin hardware **ENTONCES** ninguna falla.
- **CUANDO** termina la ejecucion **ENTONCES** el resumen separa "superadas", "falladas" y "no probadas" y enumera las no probadas con su identificador.
- **CUANDO** hay pruebas obligatorias sin probar **ENTONCES** el resultado de salida de la herramienta indica que la verificacion esta incompleta.

#### Requisito: Guias paso a paso por escenario
El sistema DEBE ofrecer una guia para radio real, transmision con carga artificial, SDR real, emulador Android, simulador iOS y extremo a extremo.

- **CUANDO** el usuario abre una guia **ENTONCES** ve los requisitos previos, los pasos numerados, el resultado esperado de cada paso y que hacer si no sale.
- **CUANDO** un paso implica transmitir **ENTONCES** la guia lo destaca con el aviso de seguridad.
- **CUANDO** el sistema del usuario es Windows, Linux o macOS **ENTONCES** la guia ofrece los comandos de su sistema.

#### Requisito: Listas de comprobacion con identificadores
El sistema DEBE ofrecer listas de comprobacion donde cada prueba tiene un identificador estable, una accion, un resultado esperado y una medida cuando aplique.

- **CUANDO** se consulta una lista **ENTONCES** cada prueba tiene identificador, accion, resultado esperado y medida.
- **CUANDO** se anade una prueba nueva **ENTONCES** recibe un identificador que no se reutiliza.
- **CUANDO** un resultado se registra **ENTONCES** se vincula al identificador de la prueba.

#### Requisito: Modo guiado de pruebas
El sistema DEBE ofrecer un modo guiado que ejecute los pasos de una lista, pida confirmaciones al usuario y anote cada resultado.

- **CUANDO** el usuario inicia el modo guiado de un escenario **ENTONCES** la herramienta recorre las pruebas en orden, ejecuta las automaticas y pregunta por las manuales.
- **CUANDO** el usuario responde "no se" o "omitir" **ENTONCES** la prueba queda "no probada" con la nota del usuario.
- **CUANDO** el usuario interrumpe el modo guiado **ENTONCES** se guardan los resultados obtenidos hasta ese momento.
- **CUANDO** el usuario pide una prueba de fallo (desenchufar el cable, matar el motor, cortar la red) **ENTONCES** la herramienta le indica que provoque el fallo, espera, comprueba la recuperacion y registra el tiempo que tardo.

#### Requisito: Registro de resultados en PENDIENTES
El sistema DEBE generar un bloque de resultados pegable y permitir anadirlo al final de `PENDIENTES.md` sin modificar las lineas existentes.

- **CUANDO** el usuario pide el bloque de resultados **ENTONCES** obtiene una lista de comprobacion con el estado, la medida y la fecha de cada prueba.
- **CUANDO** el usuario pide anadirlo a `PENDIENTES.md` **ENTONCES** se agrega una seccion nueva al final y el resto del archivo queda igual (el contenido previo queda byte a byte igual).
- **CUANDO** el mismo resultado se registra dos veces **ENTONCES** la segunda entrada lleva otra fecha y no sustituye a la primera.

#### Requisito: Seguridad de las pruebas de transmision
El sistema DEBE exigir orden explicita, aviso de carga artificial y confirmacion escrita antes de cualquier prueba que transmita, limitar su duracion y liberar siempre el PTT.

- **CUANDO** una prueba va a transmitir **ENTONCES** muestra el aviso y espera que el usuario escriba la confirmacion.
- **CUANDO** la prueba dura 2 s **ENTONCES** se detiene y libera el PTT.
- **CUANDO** la prueba falla o se cancela **ENTONCES** el PTT se libera igualmente.
- **CUANDO** se ejecutan las pruebas automaticas por defecto **ENTONCES** ninguna transmite.
- **CUANDO** una prueba va a transmitir **ENTONCES** el aviso incluye el recordatorio de transmitir solo con la frecuencia y la potencia que permite la licencia del usuario.
- **CUANDO** la prueba es la del limite de tiempo (`HW-PTT-06`) **ENTONCES** exige una confirmacion adicional, reduce el limite del perfil a 10 s, comprueba la liberacion automatica y restaura el limite anterior aunque la prueba falle.

#### Requisito: Medicion de latencias
El sistema DEBE medir la latencia de cambio de frecuencia, de PTT y del viaje de ida y vuelta por la web, y compararla con los umbrales de los PRP.

- **CUANDO** se ejecuta la medicion **ENTONCES** se obtienen al menos 50 muestras y se informa mediana y percentil 95.
- **CUANDO** el percentil 95 supera el umbral **ENTONCES** el resultado dice "no cumple" con el valor medido.
- **CUANDO** hay menos de 50 muestras validas **ENTONCES** el resultado se marca "no concluyente".
- **CUANDO** el percentil 95 empeora mas de un 20 % respecto a la ultima medicion guardada del mismo escenario **ENTONCES** se avisa de la regresion con ambos valores.
- **CUANDO** el usuario pide la prueba de larga duracion **ENTONCES** se ejecuta durante 8 horas sin transmitir y se registran reconexiones, memoria y muestras perdidas.

#### Requisito: Verificacion del receptor SDR
El sistema DEBE detectar receptores SDR, capturar una senal de referencia y medir la perdida de muestras y la desviacion de frecuencia.

- **CUANDO** hay un receptor conectado **ENTONCES** aparece en la lista con su nombre y capacidades.
- **CUANDO** se captura durante 10 s a la tasa elegida **ENTONCES** se informa del numero de muestras perdidas.
- **CUANDO** el usuario indica la frecuencia de una emisora conocida **ENTONCES** se informa de la desviacion medida en partes por millon.
- **CUANDO** no hay receptor **ENTONCES** las pruebas de SDR quedan "no probadas".
- **CUANDO** el usuario activa la grabacion opcional **ENTONCES** la captura se guarda en un archivo local para repetir la prueba sin receptor.

#### Requisito: Pruebas en emulador Android y simulador iOS
El sistema DEBE ofrecer scripts y guias para construir, instalar y ejecutar la app movil en un emulador Android y para compilar y probar la app iOS.

- **CUANDO** el usuario ejecuta el script de Android **ENTONCES** se crea o reutiliza un emulador, se instala la app y se abre.
- **CUANDO** el emulador no puede conectar con una web local **ENTONCES** la guia explica la direccion especial del emulador y como confiar en el certificado de desarrollo.
- **CUANDO** no hay Mac **ENTONCES** la guia de iOS lo indica y propone la compilacion en la nube como comprobacion minima.

#### Requisito: Prueba extremo a extremo radio, casa, web y movil
El sistema DEBE guiar una prueba completa donde un comando del movil llega a la radio real y su estado vuelve al movil.

- **CUANDO** el usuario cambia la frecuencia desde el movil **ENTONCES** la prueba comprueba que la radio la cambio y que el movil muestra el valor real.
- **CUANDO** el usuario corta la red del movil en mitad de una transmision de prueba **ENTONCES** la prueba comprueba que el PTT se libero en menos de 2 s.
- **CUANDO** la web local o publica no esta disponible **ENTONCES** la prueba se marca "no probada" con el motivo.

#### Requisito: Informe de resultados exportable y sin secretos
El sistema DEBE generar un informe con la version, el sistema, los ajustes y las medidas, y NO DEBE incluir contrasenas, claves, tokens ni direcciones IP.

- **CUANDO** se genera el informe **ENTONCES** incluye version de la app, sistema, ajustes no secretos, medidas y errores.
- **CUANDO** un dato parece secreto **ENTONCES** se sustituye por una marca y se avisa al usuario.
- **CUANDO** se genera el informe **ENTONCES** lleva un sello (huella) que permite detectar si se edito a mano antes de reabrir una tarea.
- **CUANDO** el usuario exporta el paquete de resultados **ENTONCES** obtiene un archivo con los informes y sin registros de la aplicacion, salvo que lo pida expresamente.

#### Requisito: Ficha de compatibilidad por modelo de radio
El sistema DEBE generar, tras las pruebas de radio, una ficha por modelo con los ajustes que funcionaron y el resultado de cada prueba.

- **CUANDO** termina la lista de radio **ENTONCES** se genera una ficha con modelo, version del motor, ajustes usados, resultados y el fabricante del adaptador serie o de audio si el usuario lo indica.
- **CUANDO** el usuario ejecuta la prueba en modo de solo lectura **ENTONCES** se omiten todas las pruebas que transmiten y la ficha lo indica.

#### Requisito: Matriz de supuestos de construccion
El sistema DEBE mantener una matriz con cada supuesto hecho durante la construccion, como comprobarlo y que hacer si no es cierto.

- **CUANDO** un PRP asume algo no comprobable en la construccion **ENTONCES** se anota en `PENDIENTES.md` (fuente unica) y la matriz lo refleja sin copiarlo a mano.
- **CUANDO** el usuario confirma un supuesto **ENTONCES** se marca como confirmado con la fecha.
- **CUANDO** un supuesto resulta falso **ENTONCES** se anota la correccion y se reabre como tarea.

---

# PARTE B — COMO (tecnico)

## Contexto Tecnico

### Hallazgos de la investigacion

- No existe ninguna prueba con hardware real. Las pruebas de integracion usan `[Trait("Category", "Integration")]` con `WebApplicationFactory` e InMemory; no hay trait `Hardware`.
- En el equipo de desarrollo **no estan** en el PATH `rigctld`, `rigctl`, `adb`, `rtl_test` ni `SoapySDRUtil`. Estan instalados los workloads `android`, `ios` y `maccatalyst` de .NET. Consecuencia: durante la construccion las pruebas que necesitan el motor de la radio o el SDR se saltan; el usuario las ejecuta al final en su equipo.
- `SoapySdrNativo` hace P/Invoke a la libreria `SoapySDR` (nombre `SoapySDR`); `ReceptorSoapySdr` implementa `IReceptorSdr` (conectar, frecuencia, ganancia, ancho de banda) y existe `ServicioWaterfallSdr`. `IReceptorSdr` expone las muestras IQ por el evento `MuestrasRecibidas` (verificado: arrays `MuestrasI` y `MuestrasQ`), pero no un contador de perdidas ni de desbordamientos (verificado: la interfaz no lo declara; el uso del codigo de retorno de `readStream` como indicador de perdida: no verificado). Como este PRP no modifica codigo del producto, las "muestras perdidas" se estiman contando las muestras recibidas frente a las esperadas (tasa por tiempo) y se informa como "estimadas"; un contador real en `IReceptorSdr` pasa a `prp-sdr-avanzado` o a `DEUDA.md`.
- `ClienteRigctld` y `ClienteCatSerial` implementan `IControlRig`; el motor Hamlib lo empaqueta el PRP de control de radio (Fase 8). El modelo `Dummy` de Hamlib (id 1) permite probar sin radio.
- El Servicio expone `/health` (trivial) y los Hubs `/hubs/rig`, `/hubs/waterfall`, `/hubs/decodificaciones`, `/hubs/estado`; la Web los relaya por `/hubs/relay-rig` y `/hubs/tunel-servicio`.
- `PENDIENTES.md` ya existe con secciones fijas y el formato "[ ] PRP / fase — Que se asumio — Como comprobarlo — Si no es cierto".
- No existen las carpetas `scripts/` ni `tools/` en el repositorio; `docs/` tiene `adr`, `investigacion`, `migraciones`, `prp` y `referencia`.

### Decisiones tomadas (opciones recomendadas)

| Decision | Eleccion |
|---|---|
| Herramienta | Aplicacion de consola .NET `ra-pruebas` (`tools/RadioAficionado.PruebasHardware`), con ordenes `entorno`, `rig`, `ptt`, `sdr`, `latencia`, `remoto`, `guiada`, `informe`, `supuestos`, `anadir-pendientes` y `exportar` y los modificadores `--simulado`, `--solo-lectura` y `--larga` |
| Pruebas automaticas | Proyecto `tests/RadioAficionado.Hardware.Tests` con `[Trait("Category", "Hardware")]` y un atributo `FactHardware` que se salta si falta la variable de entorno del dispositivo (`RA_HW_RIG`, `RA_HW_SDR`, `RA_HW_ANDROID`; la de permiso de transmision es `RA_HW_PERMITIR_TX`); nunca falla por ausencia de hardware |
| Pruebas obligatorias | Una prueba es obligatoria cuando pertenece al escenario que el usuario pidio (por ejemplo, `ra-pruebas rig` hace obligatorias las `HW-RIG`); en el modo `guiada` lo son todas las del escenario elegido. En `dotnet test` ninguna es obligatoria (se saltan) |
| Argumentos y paquetes | La consola usa analisis de argumentos propio sin paquetes nuevos; cualquier paquete que se anada pasa por Art. 22 (version, mantenimiento y CVE) |
| Scripts | `scripts/pruebas-hardware/` con PowerShell y bash para entorno, emulador Android, entorno local de la web y recogida de datos del movil |
| Guias | `docs/guias/` con una guia por escenario y las listas de comprobacion con identificadores `HW-ENT`, `HW-RIG`, `HW-PTT`, `HW-SDR`, `HW-MOV`, `HW-E2E` |
| Registro de resultados | JSON por prueba y bloque Markdown; `anadir-pendientes` solo anade una seccion nueva al final de `PENDIENTES.md`, nunca edita lineas |
| Matriz de supuestos | `PENDIENTES.md` es la fuente unica de supuestos; la orden `supuestos` genera la matriz (supuesto, prueba `HW-*` que lo comprueba, estado) leyendolo, y no se mantiene una segunda lista a mano |
| Transmision de larga duracion | `HW-PTT-06` reduce el limite del perfil a 10 s (minimo permitido por `prp-ptt-gpio-cm108`) en lugar de esperar 180 s; si el coordinador de PTT aun no permite limite configurable, la prueba queda "no probada" y se anota |
| Transmision | Solo con orden explicita `--transmitir`, variable `RA_HW_PERMITIR_TX=SI`, aviso y confirmacion escrita, 2 s maximo, liberacion en `finally` y por cancelacion |
| iOS | Guia para Mac propio; comprobacion minima de que compila en un servicio de CI con Mac (tarea del flujo de CI, preparada, no ejecutada) |
| Construccion sin usuario | Nivel A (automatico con simulados) se ejecuta en construccion; Nivel B (scripts, emulador) se prepara y compila; Nivel C (hardware real) se anota en `PENDIENTES.md` con su ID |

### Arquitectura Afectada

- **Proyectos nuevos de herramientas:** `tools/RadioAficionado.PruebasHardware` (consola, net10.0) y `tests/RadioAficionado.Hardware.Tests` (xUnit, FluentAssertions, Moq). Referencian `Nativo.Rig`, `Nativo.Sdr`, `Compartido` y `Dominio`; ningun proyecto del producto los referencia.
- **Capa Dominio / Aplicacion / Infraestructura:** sin cambios.
- **Servicio y Web:** sin cambios; la herramienta los usa por sus Hubs y `/health` como cliente.
- **Mobile:** sin cambios de codigo; se anaden scripts y guias.
- **Raiz del repositorio:** `RadioAficionado.slnx` incluye los dos proyectos nuevos; carpetas `scripts/pruebas-hardware/`, `docs/guias/` y `pruebas-hardware/resultados/` (ignorada por git salvo `LEEME.md`, con su linea nueva en `.gitignore`).
- **CI:** job opcional de macOS, anadido como job nuevo (sin tocar los jobs existentes, que tambien modifica `prp-saneamiento-tecnico`), que solo compila `Mobile.iOS` para simulador (sin firma); no despliega.

### Modelo de Datos

Sin cambios en base de datos (`SCHEMA.md` sin cambios). El resultado de cada prueba es un fichero JSON local:

| Campo | Tipo | Descripcion |
|-------|------|-------------|
| id | texto | Identificador estable (por ejemplo `HW-RIG-03`) |
| estado | texto (superada, fallada, no_probada, cancelada) | Resultado |
| fecha | texto ISO "O" | Momento de la prueba |
| version_app | texto | Version de la app y de los componentes |
| sistema | texto | Sistema operativo y arquitectura |
| medidas | objeto (nombre, valor, unidad) | Latencias, muestras perdidas, desviacion |
| ajustes | objeto | Ajustes no secretos usados (modelo de radio, velocidad, tasa SDR) |
| nota | texto, nulo | Comentario del usuario o mensaje de error |

### Integraciones

- Hamlib (`rigctld` y `rigctl`) cuando esta presente; el Servicio local y la Web como clientes de sus Hubs.
- SoapySDR y los modulos del receptor (RTL-SDR u otros) del sistema; en Windows, el instalador de SoapySDR con modulos; en Linux y macOS, los paquetes del sistema (no verificado cual se recomienda: se fija en la Fase 3).
- Android SDK (`adb`, `emulator`, `avdmanager`) a partir de `ANDROID_HOME` o de la ruta por defecto de Visual Studio (no verificado en este equipo); Xcode y el simulador en un Mac.

### Contrato de Errores

No hay API HTTP. La herramienta devuelve codigos de salida:

| Escenario | Codigo de salida | Mensaje / cuerpo |
|-----------|------------------|------------------|
| Todas las pruebas ejecutadas superadas | 0 | Resumen con totales |
| Alguna prueba fallada | 1 | Lista de pruebas falladas con medida y motivo |
| Entorno incompleto o pruebas obligatorias sin probar | 2 | Lista de elementos ausentes y como instalarlos |
| Uso incorrecto de la herramienta | 3 | Ayuda de la orden |
| Prueba abortada por seguridad (sin confirmacion, sin variable de permiso o cancelada) | 4 | Motivo; el PTT queda liberado |

### Delta de arquitectura

**Arquitectura vigente afectada:** `ARQUITECTURA.md` (se crea en `prp-saneamiento-tecnico`; este delta se suma).

- **AÑADIDO:** proyecto de herramienta `RadioAficionado.PruebasHardware`, proyecto `RadioAficionado.Hardware.Tests`, `scripts/pruebas-hardware/`, `docs/guias/`, el trait `Hardware`, el atributo `FactHardware`, la convencion de identificadores `HW-*` y la matriz de supuestos.
- **MODIFICADO:** `RadioAficionado.slnx` (dos proyectos mas), `.gitignore` (una linea para `pruebas-hardware/resultados/`), `.github/workflows/ci.yml` (job opcional nuevo) y la convencion de `PENDIENTES.md` (seccion "Resultados de pruebas reales", solo anade).
- **ELIMINADO:** nada.

Invariantes: ningun proyecto del producto depende de las herramientas ni de las pruebas de hardware; las pruebas de hardware no transmiten por defecto; el contenido de los informes pasa siempre por el filtro de secretos.

---

## Blueprint (Fases)

### Fase 0: Linea base
**Objetivo:** Fijar el punto de partida (Art. 5 y 7).
**Entregable:** inventario de las pruebas de integracion existentes y de sus traits, comprobacion de que toda la bateria actual pasa antes de anadir proyectos, y lista de lo que falta en el equipo de desarrollo (motor de la radio, `adb`, SDR) escrita en `docs/guias/estado-entorno.md`.

### Fase 1: Herramienta base, entorno y registro
**Objetivo:** Verificar el entorno y registrar resultados con seguridad.
**Entregable:** `ra-pruebas entorno` (semaforo e instrucciones por sistema), modelo `ResultadoPrueba`, modo `--simulado`, filtro de secretos, generacion de informe con sello (huella) y bloque Markdown, resumen final con semaforo y porcentaje confirmado, `anadir-pendientes` (solo anade), `exportar` (paquete sin logs por defecto), codigos de salida; atributo `FactHardware` y trait `Hardware`; tests con dobles.
**Depende de:** Fase 0

### Fase 2: Radio y PTT
**Objetivo:** Probar conexion, CAT, PTT y latencias con la radio real o el modelo `Dummy`.
**Entregable:** ordenes `rig`, `ptt` y `latencia`; pruebas `HW-RIG` y `HW-PTT`; medicion de percentil 95 contra los umbrales del PRP de control de radio con comparacion contra la medicion anterior (aviso si empeora un 20 %); modo `--solo-lectura`; ficha de compatibilidad por modelo; prueba de transmision con todas las salvaguardas (aviso de licencia, confirmacion escrita, 2 s, excepcion controlada de `HW-PTT-06`); tests contra el modelo `Dummy` cuando el motor este presente (si no, se saltan).
**Depende de:** Fase 1 y `prp-control-rig-hamlib` Fases 1 a 3 (y `prp-ptt-gpio-cm108` para los metodos nuevos)

### Fase 3: SDR
**Objetivo:** Verificar un receptor real.
**Entregable:** orden `sdr` (lista, abrir, capturar 10 s, estimar muestras perdidas por recuento, medir desviacion en partes por millon con una emisora de referencia), grabacion opcional de la captura, pruebas `HW-SDR`, doble de `IReceptorSdr` con tono sintetico para las pruebas automaticas, guia de instalacion de controladores por sistema.
**Depende de:** Fase 1

### Fase 4: Movil (emulador y telefono) e iOS
**Objetivo:** Poder ejecutar y medir la app movil.
**Entregable:** scripts de Android (crear emulador, instalar, abrir, `adb reverse`, bateria y datos), guia para web local con certificado de desarrollo, guia de iOS con Mac, tarea opcional de CI en macOS; pruebas `HW-MOV`.
**Depende de:** Fase 1 y `prp-movil-control-remoto` (Fase 3 en adelante)

### Fase 5: Extremo a extremo, guias y matriz de supuestos
**Objetivo:** Cerrar el circuito completo y documentar todo.
**Entregable:** orden `remoto` (ida y vuelta, con credenciales solo interactivas o por variable de entorno), pruebas `HW-E2E` (incluido el corte de red con PTT), todas las guias (con el anexo de Raspberry Pi y formato accesible), listas de comprobacion, orden `supuestos` que genera la matriz desde `PENDIENTES.md`, modo `guiada` con inyeccion guiada de fallos, modo `--larga` de 8 horas.
**Depende de:** Fases 2, 3 y 4

### Fase 6: Ejecucion automatica y cierre
**Objetivo:** Dejar todo listo para el usuario.
**Entregable:** ejecucion en la construccion de lo automatico (Nivel A), volcado de cada prueba no probada a `PENDIENTES.md` con su ID, `docs/specs/pruebas-hardware.md`, `ARQUITECTURA.md`, CHANGELOG.md, ESTRUCTURA.md, DEUDA.md.
**Depende de:** Fase 5

### Catalogo de pruebas (resumen de las listas de comprobacion)

| ID | Prueba | Resultado esperado / medida |
|----|--------|------------------------------|
| HW-ENT-01 | Motor de la radio presente y version fijada | Version y huella coinciden con las del PRP de control de radio |
| HW-ENT-02 | Puertos serie y dispositivos de audio detectados | Lista con al menos el de la radio |
| HW-ENT-03 | Receptor SDR y controladores | Dispositivo listado |
| HW-ENT-04 | Emulador Android y `adb` | Emulador arrancable |
| HW-ENT-05 | Virtualizacion activa | Sin error de aceleracion |
| HW-RIG-01 | Conectar con el perfil y "Probar CAT" | Frecuencia leida en menos de 5 s |
| HW-RIG-02 | Cambiar frecuencia desde la app | Radio y app coinciden; p95 menor de 500 ms |
| HW-RIG-03 | Cambiar modo y banda | La radio refleja el cambio |
| HW-RIG-04 | Leer S-meter, SWR y ALC (en transmision de prueba) | Valores plausibles, sin error |
| HW-RIG-05 | Split ninguno, radio y simulado | La frecuencia de transmision es la esperada |
| HW-RIG-06 | Desenchufar el cable USB | Estado "desconectado" y reconexion al volver |
| HW-RIG-07 | Apagar la radio | Estado "desconectado" y reintento con espera creciente |
| HW-RIG-08 | Matar el proceso del motor | Reinicio en menos de 10 s |
| HW-RIG-09 | Puerto ocupado por otro programa | Mensaje "puerto ocupado" sin reintento en bucle |
| HW-PTT-01 | Probar PTT por orden con carga artificial | Transmite 2 s como maximo y libera |
| HW-PTT-02 | Probar PTT por DTR y por RTS | La linea activa la radio; libera siempre |
| HW-PTT-03 | Probar PTT por tarjeta CM108 | Transmite y libera; p95 de liberacion menor de 100 ms |
| HW-PTT-04 | Probar PTT por pin de placa (Linux) | Transmite y libera |
| HW-PTT-05 | Cierre brusco de la app transmitiendo | Al volver a abrir, PTT liberado en menos de 3 s |
| HW-PTT-06 | Limite de tiempo con el limite del perfil reducido a 10 s | Se libera sin intervencion a los 10 s (con carga artificial); tope duro de la prueba 12 s |
| HW-SDR-01 | Listar y abrir receptor | Abre sin error |
| HW-SDR-02 | Capturar 10 s a 2,4 Msps | Muestras perdidas igual a 0 o informadas |
| HW-SDR-03 | Ganancia y ancho de banda | Cambios reflejados en el espectro |
| HW-SDR-04 | Emisora de referencia | Desviacion en partes por millon informada |
| HW-SDR-05 | Waterfall del SDR en la app | Imagen en vivo con la emisora visible |
| HW-SDR-06 | Desconectar el receptor en caliente | Aviso sin cierre brusco de la app |
| HW-MOV-01 | Instalar y abrir en el emulador | Arranca en menos de 3 s tras el primer arranque |
| HW-MOV-02 | Iniciar sesion contra la web local o publica | Panel visible; sin contrasena guardada |
| HW-MOV-03 | Cambiar frecuencia desde el movil | p95 menor de 500 ms |
| HW-MOV-04 | PTT mantenido, soltar, bloqueo de pantalla y segundo plano | Siempre liberado; en menos de 2 s |
| HW-MOV-05 | Modo avion durante una transmision de prueba | PTT liberado en menos de 2 s |
| HW-MOV-06 | Waterfall en bajo consumo | Trafico menor de 5 KB/s |
| HW-MOV-07 | Giro de pantalla y una mano | Controles accesibles |
| HW-MOV-08 | Telefono fisico (si lo hay) | Mismos resultados que en el emulador |
| HW-E2E-01 | Radio, casa, web y movil: cambio de frecuencia | Coinciden los cuatro puntos |
| HW-E2E-02 | Revocar el dispositivo desde la web | El movil pierde acceso en menos de 10 s |
| HW-E2E-03 | Cae la conexion de casa | El movil muestra "radio no disponible" |
| HW-E2E-04 | Dos clientes pidiendo PTT | Solo uno lo obtiene |

La lista completa con pasos vive en `docs/guias/`; esta tabla fija los identificadores y los umbrales.

### Matriz de supuestos de construccion

Esta tabla es la matriz inicial de referencia; la matriz vigente la genera la orden `supuestos` a partir de `PENDIENTES.md` (fuente unica) y la vincula con las pruebas `HW-*`.

| Supuesto durante la construccion | Como se comprueba al final | Si no es cierto |
|---|---|---|
| El motor de la radio (version fijada) arranca y habla con el modelo `Dummy` | `ra-pruebas entorno` y `ra-pruebas rig --simulado` | Revisar la ruta y la version; reabrir la Fase 1 del PRP de control de radio |
| Los valores por defecto por modelo funcionan con la radio del usuario | `HW-RIG-01` y `HW-RIG-02` | Anotar excepciones por modelo en una ficha de compatibilidad |
| El PTT por orden, DTR, RTS, tarjeta o pin libera siempre | `HW-PTT-01` a `HW-PTT-06` con carga artificial | Prioridad maxima: reabrir el coordinador de PTT |
| El receptor SDR no pierde muestras a 2,4 Msps | `HW-SDR-02` | Bajar la tasa y documentar el limite del equipo |
| La app movil funciona igual en emulador y telefono real | `HW-MOV-01` a `HW-MOV-08` | Anotar diferencias y ajustar la guia |
| iOS compila y funciona | Guia de iOS en un Mac o tarea de CI | Dejar iOS como pendiente de PRP propio |
| Las latencias cumplen los umbrales | `ra-pruebas latencia` y `ra-pruebas remoto` | Analizar el cuello (red, motor o ViewModel) y reabrir |

---

## Pre-Mortem

1. **Riesgo de seguridad:** una prueba transmite por error (en la integracion continua, en un equipo con antena conectada o sin carga artificial) o deja el PTT pegado.
2. **Riesgo funcional:** las pruebas saltadas por falta de hardware dan una falsa sensacion de "todo verde" y los fallos reales aparecen en produccion.
3. **Riesgo operativo:** el informe de resultados filtra datos sensibles (claves, tokens, direcciones) al copiarse a un chat o a `PENDIENTES.md`, o la herramienta sobrescribe lineas del archivo de pendientes.

**Mitigaciones:**
- Riesgo 1: la transmision exige orden `--transmitir`, variable de entorno de permiso, aviso y confirmacion escrita; 2 s maximo; liberacion en `finally` y al cancelar; las pruebas automaticas por defecto no transmiten (test que lo comprueba); nada de esto corre en CI.
- Riesgo 2: el resumen separa "superadas", "falladas" y "no probadas", nunca suma las no probadas a las superadas, la salida es 2 si hay obligatorias sin probar, y cada "no probada" genera una entrada en `PENDIENTES.md`.
- Riesgo 3: filtro de secretos con test (patrones de claves, tokens, direcciones IP y correos), paquete sin logs por defecto, `anadir-pendientes` abre el archivo en modo "anadir al final" y un test comprueba que el contenido previo queda byte a byte igual.

---

## Ampliaciones propuestas (3 rondas)

### Ronda 1 — Lo que falta

- **R1.1 Ficha de compatibilidad por modelo de radio:** modelo, version del motor, ajustes que funcionaron y resultado de `HW-RIG`; exportable a un fichero. *Incorporada* (Informe, Fase 2).
- **R1.2 Capturas de referencia reproducibles:** guardar audio o IQ de una prueba para repetirla sin hardware y detectar regresiones. *Incorporada* como grabacion opcional de la captura de SDR (Fase 3); la reproduccion generalizada pasa a `prp-modo-demo-grabacion`.
- **R1.3 Prueba de larga duracion (8 horas) con registro de reconexiones, memoria y muestras perdidas.** *Incorporada* como modo `--larga` (Fase 5).
- **R1.4 Comparacion de latencias entre versiones:** guarda las medidas y avisa si empeoran mas de un 20 %. *Incorporada* (Medicion de latencias, Fase 2).
- **R1.5 Resumen final con semaforo y porcentaje de comprobaciones confirmadas.** *Incorporada* (Fase 1).

### Ronda 2 — Lo que se escapa a otros programas y usuarios

- **R2.1 Linux y macOS con las mismas guias:** comandos por sistema y comprobacion de permisos de puertos y dispositivos. *Incorporada* (Guias paso a paso, Fases 1 a 4).
- **R2.2 Raspberry Pi como equipo de casa (arm64):** guia y lista especifica (puertos, GPIO, rendimiento). *Incorporada* como anexo de la guia de radio real (Fase 5).
- **R2.3 "Prueba con la radio de un amigo" en 10 minutos:** perfil de visitante con solo lectura (sin PTT). *Incorporada* como orden `rig --solo-lectura` (Fase 2).
- **R2.4 Comparacion lado a lado con WSJT-X y otros programas con la misma radio.** *PRP futuro* (se cubre en `prp-calidad-decodificadores`).
- **R2.5 Pruebas con interfaces de audio y adaptadores serie de distintos fabricantes:** tabla comunitaria de adaptadores que dan problemas. *Incorporada* como campo en la ficha de compatibilidad (Fase 2).
- **R2.6 Accesibilidad de las guias:** formato legible por lector de pantalla y con texto alternativo. *Incorporada* (Fase 5).

### Ronda 3 — Lo que nadie ha pensado

- **R3.1 Modo `--simulado` de la propia herramienta:** ejecuta todo el circuito contra dispositivos simulados, para validar la herramienta y para entrenarse sin riesgo. *Incorporada* (Fase 1).
- **R3.2 Inyeccion guiada de fallos:** la herramienta pide desenchufar el cable, matar el motor o cortar la red y comprueba la recuperacion. *Incorporada* en `HW-RIG-06` a `HW-RIG-08` y `HW-MOV-05` (Fases 2 y 4).
- **R3.3 Aviso legal antes de transmitir:** recordatorio de que se transmite solo en frecuencias y potencias permitidas por la licencia del usuario. *Incorporada* (Seguridad de las pruebas de transmision, Fase 2).
- **R3.4 Medicion de bateria y datos del movil durante la prueba (`dumpsys` de Android).** *Incorporada* (Fase 4).
- **R3.5 Sello del informe (huella) para detectar ediciones manuales antes de reabrir una tarea.** *Incorporada* (Fase 1).
- **R3.6 Telemetria opcional de compatibilidad (compartir fichas de forma voluntaria con la comunidad).** *PRP futuro* (`prp-plataforma-accesibilidad`): exige consentimiento y un servicio de recogida.

**Para ROADMAP (PRP futuros a anotar):** reproduccion generalizada de capturas (cubierto por `prp-modo-demo-grabacion`), comparacion con WSJT-X (cubierto por `prp-calidad-decodificadores`) y telemetria de compatibilidad (cubierto por `prp-plataforma-accesibilidad`); no hace falta un PRP nuevo.

---

## Verificacion de Implementacion

- **Calidad de codigo:** compila sin errores ni warnings nuevos; sin `var`; null safety; metodos publicos con `/// <summary>`.
- **Funcionalidad:** cumple todos los Criterios de Exito de la Parte A; el modo `--simulado` recorre todo el circuito.
- **Testing:** tests unitarios de la herramienta (filtro de secretos, `anadir-pendientes`, codigos de salida, seguridad de la transmision) y pruebas `Hardware` que se saltan sin dispositivo; `dotnet test` en verde sin hardware. El test flaky conocido de IA no cuenta como regresion.
- **Convergencia:** el bucle (Paso 4.5) cerro con 0 escenarios del delta sin cubrir y 0 tests rojos.
- **Spec y arquitectura vivas:** `docs/specs/pruebas-hardware.md` y `ARQUITECTURA.md` sincronizados; `lint_specs.py` sin errores.
- **Integracion:** proyectos nuevos en `RadioAficionado.slnx`; sin migraciones; `SCHEMA.md` sin cambios.
- **Seguridad:** `/project:seguridad`; 0 secretos en informes; ninguna prueba transmite por defecto.
- **Documentacion:** guias, listas de comprobacion, matriz de supuestos, CHANGELOG.md, ESTRUCTURA.md, entradas `HW-*` en `PENDIENTES.md`.
- **Consistencia de nombrado** entre capas (Art. 23) e i18n de los mensajes de la herramienta (Art. 1).

---

## Aprendizajes

> Se llena DURANTE la implementacion. No borrar.

### Gotchas
- En el equipo de desarrollo no hay motor de radio, `adb`, SoapySDR ni `rtl_test` en el PATH: las pruebas de hardware se saltaran hasta que el usuario los instale.
- Un emulador Android no puede acceder al USB del equipo anfitrion (ni a la radio ni al SDR).
- El simulador de iOS solo existe en macOS.

### Anti-Patrones Descubiertos
- Ninguna prueba distingue "no probada" de "superada".

### Soluciones Utiles
- El modelo `Dummy` de Hamlib permite probar el circuito sin radio.
