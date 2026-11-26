# Especificacion: Propagacion HF y datos solares

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area.

**Area:** Propagacion (indices solares, prediccion por banda, MUF, panel)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Indices solares con cache y respaldo

El sistema DEBE ofrecer los indices solares (SFI, Kp, Ap, manchas) con una cache de duracion configurable y devolver valores de respaldo si la consulta remota falla por red o cancelacion.

### Escenario: Consulta repetida usa la cache
- **CUANDO** se piden los indices dos veces dentro del intervalo de actualizacion
- **ENTONCES** la segunda respuesta sale de la cache sin nueva peticion HTTP
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (ObtenerIndicesSolaresAsync_ConsultaRepetida_UsaCache)

### Escenario: Cache invalidada
- **CUANDO** se invalida la cache y se piden de nuevo los indices
- **ENTONCES** se vuelve a consultar el origen
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (ObtenerIndicesSolaresAsync_DespuesDeInvalidar_NoUsaCache)

### Escenario: Fallo de red
- **CUANDO** la peticion HTTP falla con HttpRequestException o TaskCanceledException
- **ENTONCES** se devuelven los indices de respaldo (SFI 100, Kp 2, Ap 7, 60 manchas) y se registra un aviso
- **Test:** (sin test)

### Escenario: Respuesta remota ignorada (carencia conocida)
- **CUANDO** la consulta remota del servicio de prediccion tiene exito
- **ENTONCES** el contenido recibido NO se interpreta: el analizador devuelve siempre los valores fijos SFI 120, Kp 2, Ap 8 y 85 manchas; los datos reales de NOAA solo llegan por el cliente de datos solares completos
- **Test:** (sin test)

### Escenario: Validez de los indices
- **CUANDO** se evalua un conjunto de indices
- **ENTONCES** es valido si SFI esta entre 60 y 300, Kp entre 0 y 9, y Ap y manchas no son negativos; el flujo es alto desde 150, bajo bajo 90 y las condiciones se consideran perturbadas con Kp 4 o mas
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (IndicesSolares_ValoresValidos_EsValidoTrue)

### Escenario: Indices fuera de rango
- **CUANDO** el SFI esta fuera del rango permitido
- **ENTONCES** los indices no son validos
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (IndicesSolares_SfiFueraDeRango_EsValidoFalse)

---

## Requisito: Prediccion de propagacion por banda HF

El sistema DEBE predecir para cada banda HF de 160 m a 10 m (10 bandas) un nivel (Nulo, Pobre, Regular, Bueno, Excelente), una descripcion, la mejor ventana horaria y las regiones alcanzables, segun la hora solar local, el SFI, el Kp y la distancia.

### Escenario: SFI alto abre las bandas altas
- **CUANDO** el SFI es alto y es de dia
- **ENTONCES** las bandas altas (15 m, 12 m, 10 m) salen abiertas
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_SfiAlto_BandasAltasAbiertas)

### Escenario: SFI bajo cierra las bandas altas
- **CUANDO** el SFI es bajo
- **ENTONCES** las bandas altas salen cerradas o muy degradadas y 40 m sigue funcionando
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_SfiBajo_BandasAltasCerradas)

### Escenario: Noche favorece las bandas bajas
- **CUANDO** la hora solar local de origen es nocturna (antes de las 6 o desde las 18)
- **ENTONCES** las bandas bajas (160 m a 40 m) obtienen mayor puntuacion que de dia
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_Nocturno_BandasBajasFavorecidas)

### Escenario: Dia favorece las bandas medias
- **CUANDO** la hora solar local es diurna
- **ENTONCES** las bandas medias (30 m, 20 m, 17 m) se favorecen y las bajas se degradan
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_Diurno_BandasMediasFavorecidas)

### Escenario: Perturbacion geomagnetica
- **CUANDO** el Kp es 4 o mayor
- **ENTONCES** el nivel de cada banda con propagacion baja un escalon, sin bajar de Pobre
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_KpAlto_DegradaPropagacion)

### Escenario: Regiones alcanzables segun nivel
- **CUANDO** el nivel es Excelente en una banda media o alta
- **ENTONCES** las regiones incluyen Local, Regional, Continental, Intercontinental y Global; con nivel Nulo la lista esta vacia
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_NivelExcelente_IncluyeRegionesGlobales)

### Escenario: Nivel nulo sin regiones
- **CUANDO** la puntuacion de una banda es inferior a 20
- **ENTONCES** el nivel es Nulo y no hay regiones alcanzables
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (PredecirPropagacionAsync_NivelNulo_SinRegiones)

### Escenario: Mejor banda hacia un destino
- **CUANDO** se pide la mejor banda entre origen y destino
- **ENTONCES** se devuelve la banda de mayor nivel entre las que no son Nulo, o null si todas lo son
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Propagacion/ServicioPropagacionTests.cs (ObtenerMejorBandaAsync_DistanciaLarga_PrefiereMedias)

---

## Requisito: Estimacion de MUF y prediccion con aprendizaje automatico

El sistema DEBE ofrecer un analizador de propagacion con ML.NET que, ademas de probabilidad y confianza por banda, estima la frecuencia maxima utilizable (MUF) como SFI por 0,12 mas 5, limitada entre 3 y 50 MHz.

### Escenario: MUF crece con el SFI
- **CUANDO** se estima la MUF con un SFI alto y con uno bajo
- **ENTONCES** la MUF del SFI alto es mayor
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (MufEstimado_SfiAlto_MayorQueSfiBajo)

### Escenario: Probabilidades en rango
- **CUANDO** se predice cualquier banda HF
- **ENTONCES** la probabilidad y el nivel de confianza quedan en el rango valido
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (ProbabilidadEnRangoValido_ParaCualquierBanda)

### Escenario: Perturbacion reduce la confianza
- **CUANDO** hay perturbacion geomagnetica
- **ENTONCES** la confianza de la prediccion se reduce
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (ConPerturbacionGeomagnetica_ConfianzaReducida)

### Escenario: Entrenamiento con datos sinteticos (carencia conocida)
- **CUANDO** se entrena el modelo
- **ENTONCES** se usan datos generados sinteticamente (semilla fija 42), no mediciones historicas reales; ademas existe un test historicamente no determinista sobre el umbral de SFI alto en banda alta
- **Test:** tests/RadioAficionado.IA.Tests/AnalizadorPropagacionMlNetTests.cs (EntrenarDosVeces_ConLosMismosDatosYElMismoReloj_DaLasMismasPredicciones)

---

## Requisito: API de propagacion

El sistema DEBE exponer GET /api/propagacion con los indices actuales y condiciones por grupo de bandas, y los endpoints /api/propagacion/solar, /historico y /alertas con los datos solares completos de NOAA y N0NBH.

### Escenario: Respuesta con indices reales
- **CUANDO** el servicio devuelve indices
- **ENTONCES** la respuesta incluye sfi, sn, a, k, la fecha de actualizacion y las condiciones de cuatro grupos de bandas (80m-40m, 30m-20m, 17m-15m, 12m-10m) con estado de dia y noche
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/PropagacionApiControllerTests.cs (ObtenerPropagacion_ConIndicesReales_IncluyeBandas)

### Escenario: Fallo del servicio devuelve datos de ejemplo (carencia conocida)
- **CUANDO** la obtencion de indices lanza una excepcion
- **ENTONCES** el endpoint responde 200 con valores de ejemplo fijos (SFI 165, SN 128, A 8, K 2) en lugar de un error
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/PropagacionApiControllerTests.cs (ObtenerPropagacion_ServicioFalla_RetornaOkConDatosEjemplo)

### Escenario: Respuesta con datos
- **CUANDO** hay indices reales
- **ENTONCES** la respuesta es 200 con sus valores
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/PropagacionApiControllerTests.cs (ObtenerPropagacion_ConIndicesReales_RetornaOkConDatos)

### Escenario: Dependencias nulas
- **CUANDO** se construye el controlador con servicio o cliente solar nulo
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/PropagacionApiControllerTests.cs (Constructor_ConClienteSolarNulo_LanzaArgumentNullException)

### Escenario: Datos solares completos con cache
- **CUANDO** se consultan los datos completos, el historico de 30 dias o las alertas
- **ENTONCES** el cliente combina NOAA y N0NBH, y guarda en cache 5 minutos los datos completos y 30 minutos los historicos de SFI y Kp
- **Test:** (sin test)

---

## Requisito: Panel de propagacion

El sistema DEBE mostrar la prediccion en el panel de escritorio con colores resueltos desde recursos del tema y actualizarla automaticamente cada 30 minutos.

### Escenario: Colores por nivel
- **CUANDO** el panel colorea un nivel de propagacion, un valor de SFI o un valor de Kp
- **ENTONCES** el color se resuelve a un recurso del tema activo y los niveles extremos no comparten color
- **Test:** tests/RadioAficionado.Escritorio.Tests/ViewModels/ColoresDeTemaDePropagacionTests.cs (ObtenerColorNivel_NivelesDistintos_NoComparteColorEntreExtremos)

### Escenario: Autoactualizacion
- **CUANDO** transcurren 30 minutos con el panel creado
- **ENTONCES** se vuelven a pedir indices y predicciones
- **Test:** (sin test)
