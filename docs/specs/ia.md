# Especificacion: Inteligencia artificial con ML.NET y ONNX

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP.

**Area:** Inteligencia artificial (analizador de propagacion, clasificador de senales, entrenamiento y ONNX)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Prediccion de propagacion por banda

El sistema DEBE predecir la probabilidad de apertura de una banda HF a partir de los indices solares, con un modelo FastTree entrenado en memoria al construir el analizador con datos sinteticos y semilla fija.

### Escenario: Prediccion con SFI alto en banda alta
- **CUANDO** se predice una banda alta (por ejemplo 10 m) con un SFI alto
- **ENTONCES** la probabilidad de apertura resultante es alta (superior a 0.3)
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (SfiAlto_BandaAlta_ProbabilidadAlta)

### Escenario: Prediccion en rango valido
- **CUANDO** se predice cualquier banda de la lista HF
- **ENTONCES** la probabilidad y el nivel de confianza quedan entre 0 y 1 (la probabilidad se recorta con Clamp y se redondea a 4 decimales)
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (ProbabilidadEnRangoValido_ParaCualquierBanda)

### Escenario: Banda no HF
- **CUANDO** se predice una banda que no esta entre las diez bandas HF (160 m a 10 m)
- **ENTONCES** no se lanza excepcion y se usa como caracteristica la frecuencia por defecto 14.175 MHz
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (PredecirAsync_ConBandaNoHf_NoLanzaExcepcion)

### Escenario: Indices nulos
- **CUANDO** se predice con indices solares nulos
- **ENTONCES** se lanza `ArgumentNullException`
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (PredecirAsync_ConIndicesNull_LanzaExcepcion)

### Escenario: Reloj inyectado nulo
- **CUANDO** se construye el analizador con un `TimeProvider` nulo
- **ENTONCES** se lanza excepcion; la hora UTC y el mes de la prediccion salen del reloj inyectado
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (Constructor_ConRelojNulo_LanzaExcepcion)

### Escenario: Reproducibilidad del entrenamiento
- **CUANDO** se entrena el analizador dos veces con los mismos datos y el mismo reloj
- **ENTONCES** las predicciones son identicas (semilla 42 y un solo hilo en FastTree)
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (EntrenarDosVeces_ConLosMismosDatosYElMismoReloj_DaLasMismasPredicciones)

---

## Requisito: Prediccion de todas las bandas con datos auxiliares

El sistema DEBE devolver una prediccion por cada una de las diez bandas HF, con nivel de confianza heuristico, hora optima UTC y MUF estimado.

### Escenario: Lista completa de bandas
- **CUANDO** se pide la prediccion de todas las bandas
- **ENTONCES** se devuelve una lista con las diez bandas HF, una prediccion por banda
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (PredecirTodasLasBandas_ContieneTodasLasBandasHf)

### Escenario: Perturbacion geomagnetica
- **CUANDO** los indices indican condiciones perturbadas
- **ENTONCES** la confianza baja respecto al caso tranquilo (base 0.85, menos 0.15 por perturbacion, menos 0.10 si el SFI esta fuera de 65-250, menos 0.05 en 160 m y 10 m, limitada a 0.3-0.95)
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (ConPerturbacionGeomagnetica_ConfianzaReducida)

### Escenario: Hora optima por banda
- **CUANDO** se consulta la hora optima de una banda baja o de una banda alta
- **ENTONCES** las bajas devuelven una hora nocturna y las altas una diurna (tabla fija por banda; las bandas fuera de la tabla devuelven nulo)
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (HoraOptima_BandaBaja_EsNocturna)

### Escenario: MUF estimado
- **CUANDO** se compara el MUF con SFI alto frente a SFI bajo
- **ENTONCES** el MUF con SFI alto es mayor (formula SFI por 0.12 mas 5, limitada a 3-50 MHz)
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (MufEstimado_SfiAlto_MayorQueSfiBajo)

### Escenario: Cancelacion
- **CUANDO** el token de cancelacion ya esta cancelado al pedir todas las bandas
- **ENTONCES** se lanza excepcion de cancelacion
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (PredecirTodasLasBandas_ConCancelacion_LanzaExcepcion)

---

## Requisito: Clasificacion de senales por espectro con ML.NET

El sistema DEBE clasificar el modo de una senal a partir de su espectro con un modelo SDCA de maxima entropia entrenado en memoria con datos sinteticos, reduciendo el espectro a 64 bins y devolviendo modo, confianza y alternativas.

### Escenario: Pico estrecho
- **CUANDO** se clasifica un espectro con un unico pico estrecho
- **ENTONCES** el modo detectado es CW
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesMlNetTests.cs (EspectroCw_DetectaPicoEstrecho)

### Escenario: Espectro de ruido
- **CUANDO** se clasifica un espectro de ruido
- **ENTONCES** el modo resultante se mapea a CW, porque "Ruido" y los nombres desconocidos se convierten a CW como valor de reserva (carencia conocida: no existe un modo de ruido en el dominio)
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesMlNetTests.cs (EspectroRuido_DetectaRuido)

### Escenario: Espectro vacio
- **CUANDO** se clasifica un espectro vacio
- **ENTONCES** no se lanza excepcion; se trata como un espectro de ceros de 64 bins
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesMlNetTests.cs (EspectroVacio_NoLanzaExcepcion)

### Escenario: Espectro grande
- **CUANDO** el espectro tiene mas de 64 valores
- **ENTONCES** se reduce a 64 bins promediando bloques antes de clasificar
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesMlNetTests.cs (EspectroGrande_ReducidoPorBinning)

### Escenario: Confianza y alternativas
- **CUANDO** se clasifica cualquier espectro
- **ENTONCES** la confianza esta entre 0 y 1 (softmax sobre las puntuaciones) y el resto de modos se devuelven como alternativas
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesMlNetTests.cs (ConfianzaEnRangoValido)

### Escenario: Clasificacion por lote
- **CUANDO** se clasifica un lote de espectros
- **ENTONCES** se devuelve un resultado por espectro; una lista vacia devuelve lista vacia y una lista nula lanza excepcion
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesMlNetTests.cs (ClasificarLote_ConListaVacia_RetornaListaVacia)

---

## Requisito: Clasificacion con ONNX y reserva en ML.NET

El sistema DEBE clasificar con el modelo ONNX "clasificador_senales" cuando este cargado en el motor de inferencia y, si no lo esta, delegar en el clasificador ML.NET.

### Escenario: Sin modelo ONNX cargado
- **CUANDO** se clasifica y el modelo ONNX no esta cargado
- **ENTONCES** se usa el clasificador ML.NET como reserva y se devuelve su resultado
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesOnnxTests.cs (Clasificar_SinModeloOnnx_UsaFallbackMlNet)

### Escenario: Con modelo cargado
- **CUANDO** el modelo esta cargado
- **ENTONCES** el espectro se reduce a 64 bins, se normaliza dividiendo por su maximo, se ejecuta la inferencia y las puntuaciones pasan por softmax para ordenar modo principal y alternativas
- **Test:** (sin test)

### Escenario: Lote vacio
- **CUANDO** se clasifica un lote vacio
- **ENTONCES** se devuelve una lista vacia sin consultar el motor
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesOnnxTests.cs (ClasificarLote_ListaVacia_RetornaVacia)

### Escenario: Argumentos invalidos
- **CUANDO** se clasifica un lote nulo, o se construye con motor o reserva nulos
- **ENTONCES** se lanza `ArgumentNullException`; un espectro vacio no lanza excepcion (se procesa por la reserva) y un token ya cancelado lanza cancelacion
- **Test:** tests/RadioAficionado.IA.Tests/ClasificadorSenalesOnnxTests.cs (ClasificarLote_ConNull_LanzaExcepcion)

---

## Requisito: Motor de inferencia ONNX

El sistema DEBE cargar, ejecutar y descargar modelos ONNX por nombre, con una sesion por modelo y ejecucion serializada por modelo mediante semaforo.

### Escenario: Estado sin modelos
- **CUANDO** no se ha cargado ningun modelo
- **ENTONCES** `ModeloEstaCargado` devuelve falso y `ObtenerModelosCargados` devuelve una lista vacia
- **Test:** tests/RadioAficionado.IA.Tests/MotorInferenciaOnnxTests.cs (ObtenerModelosCargados_SinModelos_RetornaListaVacia)

### Escenario: Carga con ruta invalida
- **CUANDO** se carga un modelo con una ruta inexistente
- **ENTONCES** se lanza `FileNotFoundException`; con ruta o nombre nulos o vacios se lanza `ArgumentException`
- **Test:** tests/RadioAficionado.IA.Tests/MotorInferenciaOnnxTests.cs (CargarModeloAsync_RutaInvalida_LanzaExcepcion)

### Escenario: Inferencia sin modelo
- **CUANDO** se ejecuta una inferencia con un modelo no cargado
- **ENTONCES** se lanza `InvalidOperationException` indicando que hay que llamar a CargarModeloAsync
- **Test:** tests/RadioAficionado.IA.Tests/MotorInferenciaOnnxTests.cs (EjecutarInferenciaAsync_SinModelo_LanzaExcepcion)

### Escenario: Descarga y liberacion
- **CUANDO** se descarga un modelo inexistente o se llama a Dispose varias veces
- **ENTONCES** no se lanza excepcion
- **Test:** tests/RadioAficionado.IA.Tests/MotorInferenciaOnnxTests.cs (Dispose_MultiplesVeces_NoLanzaExcepcion)

### Escenario: Lote vacio de inferencias
- **CUANDO** se ejecuta un lote vacio
- **ENTONCES** se devuelve una lista vacia
- **Test:** tests/RadioAficionado.IA.Tests/MotorInferenciaOnnxTests.cs (EjecutarInferenciaLoteAsync_ListaVacia_RetornaListaVacia)

### Escenario: Recarga de un modelo ya cargado
- **CUANDO** se carga un modelo con un nombre que ya tiene sesion
- **ENTONCES** la sesion anterior se libera y se sustituye por la nueva
- **Test:** (sin test)

---

## Requisito: Entrenamiento y exportacion de modelos a ONNX

El sistema DEBE entrenar con datos sinteticos ampliados el clasificador (2000 muestras por tipo) y el analizador (3500 muestras), evaluarlos sobre un 20% reservado, exportarlos a ONNX y devolver metricas.

### Escenario: Entrenar el clasificador
- **CUANDO** se entrena y exporta el clasificador a una ruta valida
- **ENTONCES** se escribe el archivo ONNX y se devuelven precision macro, perdida logaritmica, matriz de confusion textual y duracion
- **Test:** tests/RadioAficionado.IA.Tests/EntrenadorModelosIaTests.cs (EntrenarClasificador_Completo_RetornaMetricas)

### Escenario: Entrenar el analizador
- **CUANDO** se entrena y exporta el analizador
- **ENTONCES** se devuelven R cuadrado, RMSE, MAE y duracion
- **Test:** tests/RadioAficionado.IA.Tests/EntrenadorModelosIaTests.cs (EntrenarAnalizador_Completo_RetornaMetricas)

### Escenario: Entrenar todos los modelos
- **CUANDO** se entrenan todos los modelos en un directorio
- **ENTONCES** se crean `clasificador_senales.onnx` y `analizador_propagacion.onnx`, creando el directorio si no existe
- **Test:** tests/RadioAficionado.IA.Tests/EntrenadorModelosIaTests.cs (EntrenarTodos_CreaArchivosOnnx)

### Escenario: Rutas invalidas
- **CUANDO** la ruta de salida o el directorio es nulo o vacio
- **ENTONCES** se lanza `ArgumentException`
- **Test:** tests/RadioAficionado.IA.Tests/EntrenadorModelosIaTests.cs (EntrenarClasificador_RutaVacia_LanzaExcepcion)

### Escenario: Exportador estatico
- **CUANDO** se usa `ExportadorModeloOnnx` con una ruta nula o vacia
- **ENTONCES** se lanza `ArgumentException`
- **Test:** tests/RadioAficionado.IA.Tests/ExportadorModeloOnnxTests.cs (ExportarClasificador_RutaVacia_LanzaExcepcion)

### Escenario: Clasificador entrenado sin RTTY ni PSK (carencia conocida)
- **CUANDO** el entrenador genera los datos del clasificador
- **ENTONCES** solo incluye seis modos (CW, SSB, FM, FT8, AM, Ruido), aunque el clasificador ONNX interpreta ocho clases
- **Test:** (sin test)

---

## Requisito: Generacion de datos sinteticos

El sistema DEBE generar espectros sinteticos por modo y registros de propagacion con la cantidad pedida y probabilidades en rango.

### Escenario: Cantidad de espectros
- **CUANDO** se piden N espectros de un modo (CW, SSB, FM, FT8 o ruido)
- **ENTONCES** se devuelven exactamente N
- **Test:** tests/RadioAficionado.IA.Tests/GeneradorDatosSinteticosTests.cs (GenerarEspectrosCw_RetornaCantidadCorrecta)

### Escenario: Espectros CW con pico
- **CUANDO** se generan espectros CW
- **ENTONCES** cada uno tiene un pico dominante
- **Test:** tests/RadioAficionado.IA.Tests/GeneradorDatosSinteticosTests.cs (GenerarEspectrosCw_EspectrosTienenPico)

### Escenario: Datos de propagacion
- **CUANDO** se generan datos de propagacion
- **ENTONCES** la cantidad es la pedida y las probabilidades estan entre 0 y 1
- **Test:** tests/RadioAficionado.IA.Tests/GeneradorDatosSinteticosTests.cs (GenerarDatosPropagacion_ProbabilidadesEnRango)
