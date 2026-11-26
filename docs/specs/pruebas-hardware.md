# Especificacion: Pruebas con hardware real (ra-pruebas, simuladores, informes y registro de resultados)

> **Spec viva del PRP `prp-pruebas-hardware-real`.** Describe el comportamiento ACTUAL de la herramienta de verificacion `tools/RadioAficionado.PruebasHardware` (`ra-pruebas`) y de `tests/RadioAficionado.Hardware.Tests`. Area de verificacion: no cambia el comportamiento del producto. Se actualiza al archivar un PRP con delta en esta area.

**Area:** pruebas con hardware real y verificacion
**Ultima actualizacion:** 2026-11-26 (PRP `prp-pruebas-hardware-real`, fases construibles sin hardware; lo que exige radio, SDR, telefono o Mac reales queda en `PENDIENTES.md` con su `HW-*`)

---

## Requisito: Verificacion del entorno

El sistema DEBE comprobar si el equipo tiene lo necesario para cada escenario de prueba y explicar como conseguir lo que falte.

### Escenario: Entorno comprobado en menos de 10 s
- **CUANDO** el usuario ejecuta `ra-pruebas entorno`
- **ENTONCES** ve el estado de cada elemento (presente, ausente, no verificable) en menos de 10 s; una sonda que se cuelga se marca "no verificable" al agotarse el tiempo

### Escenario: Entorno simulado
- **CUANDO** el usuario ejecuta `ra-pruebas entorno --simulado`
- **ENTONCES** los elementos se muestran como "simulado" y ninguno cuenta como presente

### Escenario: Falta un elemento
- **CUANDO** falta un elemento o no se puede verificar
- **ENTONCES** se indica que es, para que sirve y como instalarlo en el sistema actual (Windows, Linux o macOS) y no se da por bueno

## Requisito: Pruebas que se saltan solas sin hardware

El sistema DEBE saltar sin fallar toda prueba que necesite hardware cuando este no este disponible, y NO DEBE contarlas como superadas.

### Escenario: Sin hardware
- **CUANDO** se ejecutan las pruebas sin hardware
- **ENTONCES** ninguna falla: las de `dotnet test` marcadas `[Trait("Category","Hardware")]` con `FactHardware` se saltan con un motivo que lleva el identificador `HW-*`, y las de `ra-pruebas` quedan "no probadas" con el motivo

### Escenario: Resumen que separa
- **CUANDO** termina una ejecucion
- **ENTONCES** el resumen separa superadas, falladas, no probadas y canceladas, enumera las no probadas con su identificador y nunca cuenta una no probada como superada

### Escenario: Verificacion incompleta
- **CUANDO** hay pruebas obligatorias (las del escenario pedido) sin probar
- **ENTONCES** el codigo de salida es 2 (0 todo superado, 1 alguna fallada, 3 uso incorrecto, 4 abortada por seguridad)

### Escenario: Semaforo y porcentaje
- **CUANDO** se muestra el resumen
- **ENTONCES** el semaforo es `[VERDE]`, `[AMBAR]`, `[ROJO]` o `[SIMULADO]` (con texto, nunca solo color) y el porcentaje solo cuenta las pruebas superadas con hardware real

## Requisito: Listas de comprobacion con identificadores

El sistema DEBE ofrecer listas de comprobacion donde cada prueba tiene un identificador estable, una accion, un resultado esperado y una medida cuando aplique.

### Escenario: Catalogo
- **CUANDO** se consulta `ra-pruebas catalogo`
- **ENTONCES** cada prueba tiene identificador con formato `HW-(ENT|RIG|PTT|SDR|MOV|E2E|TNC)-nn`, accion y resultado esperado; los identificadores no se reutilizan

### Escenario: Resultado vinculado
- **CUANDO** se registra un resultado
- **ENTONCES** se guarda como JSON propio (`<id>.json`) con estado (superada, fallada, no_probada, cancelada), fecha ISO, version, sistema, medidas, ajustes no secretos y nota

## Requisito: Modo guiado de pruebas

El sistema DEBE ofrecer un modo guiado que ejecute los pasos de un escenario, pida confirmaciones y anote cada resultado.

### Escenario: Recorrido
- **CUANDO** el usuario ejecuta `ra-pruebas guiada <escenario|todo>`
- **ENTONCES** recorre las pruebas en orden, ejecuta las automaticas y pregunta por las manuales

### Escenario: No se o omitir
- **CUANDO** el usuario responde "no se" u "omitir"
- **ENTONCES** la prueba queda "no probada" con la nota del usuario

### Escenario: Interrupcion
- **CUANDO** el usuario interrumpe (cierra la entrada o pulsa Ctrl+C)
- **ENTONCES** se guardan los resultados obtenidos y el resto queda "no probado"

### Escenario: Fallo guiado
- **CUANDO** una prueba pide provocar un fallo (desenchufar el cable, apagar la radio, matar el motor, desenchufar el SDR)
- **ENTONCES** la herramienta indica que lo provoque, espera, comprueba la recuperacion con espera creciente y registra el tiempo que tardo

## Requisito: Registro de resultados en PENDIENTES

El sistema DEBE generar un bloque de resultados pegable y permitir anadirlo al final de `PENDIENTES.md` sin modificar las lineas existentes.

### Escenario: Bloque
- **CUANDO** el usuario pide el bloque
- **ENTONCES** obtiene una lista de comprobacion con estado, medida y fecha; solo se marca `[x]` una prueba superada con hardware real

### Escenario: Anadir sin tocar
- **CUANDO** el usuario ejecuta `ra-pruebas anadir-pendientes`
- **ENTONCES** se agrega una seccion nueva al final y el contenido previo queda byte a byte igual (el archivo se abre solo en modo anadir y se comprueba despues)

### Escenario: Mismo resultado dos veces
- **CUANDO** el mismo resultado se registra dos veces
- **ENTONCES** la segunda entrada lleva otra fecha y no sustituye a la primera

## Requisito: Seguridad de las pruebas de transmision

El sistema DEBE exigir orden explicita, aviso de carga artificial y confirmacion escrita antes de cualquier prueba que transmita, limitar su duracion y liberar siempre el PTT.

### Escenario: Cerrojos
- **CUANDO** una prueba va a transmitir
- **ENTONCES** exige `--transmitir`, la variable `RA_HW_PERMITIR_TX=SI` (salvo en simulado), muestra el aviso (carga artificial, licencia, duracion) y espera la frase escrita; sin orden queda "no probada", sin variable o sin frase queda "cancelada" (salida 4)

### Escenario: Duracion
- **CUANDO** la prueba transmite
- **ENTONCES** dura como maximo 2 s, salvo `HW-PTT-06`, `HW-MOV-04`, `HW-MOV-05` y `HW-E2E-05` (tope duro de 12 s y segunda frase de confirmacion)

### Escenario: Liberacion garantizada
- **CUANDO** la prueba falla, se cancela o el soltar falla
- **ENTONCES** el PTT se libera igualmente (liberacion en `finally`, tres reintentos y liberacion forzada) y el resultado informa de si quedo liberado

### Escenario: Por defecto no transmite
- **CUANDO** se ejecutan las pruebas automaticas por defecto o en solo lectura
- **ENTONCES** ninguna transmite

### Escenario: Limite de tiempo
- **CUANDO** se ejecuta `HW-PTT-06`
- **ENTONCES** exige confirmacion adicional, reduce el limite a 10 s, comprueba la liberacion automatica y restaura el limite anterior aunque falle

## Requisito: Medicion de latencias

El sistema DEBE medir la latencia de cambio de frecuencia y de PTT y compararla con los umbrales de los PRP.

### Escenario: Mediana y percentil 95
- **CUANDO** se ejecuta la medicion
- **ENTONCES** se obtienen al menos 50 muestras y se informa mediana y percentil 95 contra 500 ms (frecuencia), 200 ms (PTT) y 100 ms (liberacion CM108)

### Escenario: No concluyente
- **CUANDO** hay menos de 50 muestras validas
- **ENTONCES** la prueba queda "no probada" con "no concluyente"

### Escenario: Regresion
- **CUANDO** el percentil 95 empeora mas de un 20 % respecto a la ultima medicion guardada
- **ENTONCES** se avisa con ambos valores

### Escenario: Larga duracion
- **CUANDO** el usuario pide `--larga`
- **ENTONCES** se ejecuta `HW-RIG-10` durante 8 horas (configurable) sin transmitir y se registran errores, reconexiones, memoria y muestras perdidas; si se interrumpe se guarda lo medido

## Requisito: Verificacion del receptor SDR

El sistema DEBE detectar receptores SDR, capturar una senal y medir la perdida de muestras y la desviacion de frecuencia.

### Escenario: Captura
- **CUANDO** se captura durante 10 s a la tasa elegida
- **ENTONCES** se informa de las muestras recibidas, las esperadas y las perdidas ESTIMADAS (el receptor no las cuenta)

### Escenario: Desviacion
- **CUANDO** el usuario indica la frecuencia de una emisora conocida
- **ENTONCES** se informa de la desviacion en partes por millon; si la senal es debil o hay varias emisoras es "no concluyente"

### Escenario: Grabacion y repeticion
- **CUANDO** el usuario activa `--grabar`
- **ENTONCES** la captura se guarda en un archivo local (`.iq` mas `.json`) y `--reproducir` repite la prueba sin receptor

## Requisito: Prueba extremo a extremo y movil

El sistema DEBE guiar una prueba donde un comando del movil llega a la radio real y su estado vuelve al movil.

### Escenario: Cambio de frecuencia
- **CUANDO** el usuario cambia la frecuencia en el movil y escribe lo que muestra
- **ENTONCES** la prueba la compara con la de la radio real (tolerancia 500 Hz)

### Escenario: Corte de red
- **CUANDO** el usuario corta la red, bloquea la pantalla o manda la app a segundo plano con el PTT mantenido
- **ENTONCES** la herramienta mide con la radio el tiempo hasta que deja de transmitir (menos de 2 s, tolerancia de medicion 0,5 s) y, si no se libera, la libera a la fuerza y marca fallada

### Escenario: Web no disponible
- **CUANDO** la web no responde en `/health`
- **ENTONCES** la prueba queda "no probada" con el motivo

## Requisito: Informe de resultados exportable y sin secretos

El sistema DEBE generar un informe con la version, el sistema, los ajustes y las medidas, y NO DEBE incluir contrasenas, claves, tokens ni direcciones IP.

### Escenario: Filtro de secretos
- **CUANDO** un dato parece secreto (clave, token, cabecera de autorizacion, clave privada, IP, correo o el indicativo si no se acepto incluirlo)
- **ENTONCES** se sustituye por una marca y se avisa al usuario con el numero de sustituciones

### Escenario: Sello
- **CUANDO** se genera el informe
- **ENTONCES** lleva una huella SHA-256 que `ra-pruebas verificar-sello` comprueba para detectar ediciones a mano

### Escenario: Paquete
- **CUANDO** el usuario ejecuta `ra-pruebas exportar`
- **ENTONCES** obtiene un `.zip` con los informes y sin registros de la aplicacion (ni capturas IQ) salvo peticion expresa

### Escenario: Credenciales
- **CUANDO** se pasa una credencial como argumento (`--clave`, `--password`, `--token`, `--usuario`...)
- **ENTONCES** la herramienta la rechaza (salida 3) sin repetirla

## Requisito: Ficha de compatibilidad por modelo de radio

El sistema DEBE generar, tras las pruebas de radio, una ficha por modelo con los ajustes y el resultado de cada prueba.

### Escenario: Ficha
- **CUANDO** termina una ejecucion con pruebas `HW-RIG` o `HW-PTT`
- **ENTONCES** se genera `ficha-<modelo>.md` con modelo, version del motor, ajustes, resultados y el fabricante del adaptador si se indico

### Escenario: Solo lectura
- **CUANDO** la ejecucion fue en solo lectura
- **ENTONCES** la ficha lo indica

## Requisito: Matriz de supuestos de construccion

El sistema DEBE generar la matriz de supuestos leyendo `PENDIENTES.md` (fuente unica).

### Escenario: Matriz
- **CUANDO** el usuario ejecuta `ra-pruebas supuestos`
- **ENTONCES** obtiene una tabla con cada supuesto vinculado a las pruebas `HW-*` que lo comprueban (por identificador explicito o por palabras clave), su estado y la fecha de confirmacion si consta

## Requisito: Simuladores

El sistema DEBE poder ejecutar el mismo plan contra dispositivos simulados sin tocar hardware ni red.

### Escenario: Modo simulado
- **CUANDO** el usuario ejecuta cualquier orden con `--simulado`
- **ENTONCES** se usan un radio simulado (con fallos inyectables), un receptor SDR simulado (tono, ruido, error en ppm, perdida de bloques) y un TNC KISS simulado en memoria; el interactor responde solo; el reloj puede comprimirse; y el informe y el resumen lo marcan como simulado sin contarlo como confirmado

## Requisito: Aislamiento

El sistema DEBE mantener la herramienta y sus pruebas fuera del producto.

### Escenario: Dependencias
- **CUANDO** se compila el producto
- **ENTONCES** ningun proyecto de `src/` referencia la herramienta ni las pruebas de hardware, y las pruebas `Hardware` nunca transmiten ni forman parte de la integracion continua (se saltan solas)
