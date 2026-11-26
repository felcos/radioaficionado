# Especificacion: Waterfall de audio y pipeline de audio

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP que modifique esta area. El SDR y su waterfall quedan fuera: los cubre `sdr.md`.

**Area:** Waterfall (espectro de audio, DSP) y pipeline de audio
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Pipeline de audio con suscriptores

El sistema DEBE capturar audio PCM de 16 bits mono desde un dispositivo de entrada (por defecto a 12000 Hz, en bloques de 100 ms) y repartirlo a los suscriptores registrados, sin que el fallo de un suscriptor detenga la captura.

### Escenario: Estado inicial
- **CUANDO** se crea el pipeline sin iniciar la captura
- **ENTONCES** no esta activo y su tasa de muestreo es 0
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Audio/PipelineAudioTests.cs (EstaActivo_Inicial_EsFalso)

### Escenario: Suscripcion
- **CUANDO** un consumidor valido se suscribe
- **ENTONCES** recibe un identificador unico distinto por cada suscripcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Audio/PipelineAudioTests.cs (Suscribir_MultiplesConsumidores_RetornaIdsDistintos)

### Escenario: Consumidor nulo
- **CUANDO** se suscribe un consumidor nulo
- **ENTONCES** se lanza ArgumentNullException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Audio/PipelineAudioTests.cs (Suscribir_ConsumidorNulo_LanzaArgumentNullException)

### Escenario: Desuscribir un identificador inexistente
- **CUANDO** se desuscribe un identificador que no existe
- **ENTONCES** no se lanza excepcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Audio/PipelineAudioTests.cs (Desuscribir_IdInexistente_NoLanzaExcepcion)

### Escenario: Liberar sin captura
- **CUANDO** se libera el pipeline sin haber iniciado captura
- **ENTONCES** no se lanza excepcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Audio/PipelineAudioTests.cs (DisposeAsync_SinCaptura_NoLanzaExcepcion)

### Escenario: Identificador de dispositivo de entrada
- **CUANDO** se inicia la captura con un identificador que no tiene formato "in:N" con N entero no negativo, o vacio
- **ENTONCES** se lanza ArgumentException; si el pipeline ya esta activo se lanza InvalidOperationException
- **Test:** (sin test; las pruebas actuales no inician captura porque requieren hardware de audio)

### Escenario: Solo Windows (carencia conocida)
- **CUANDO** se inicia la captura o la transmision en una plataforma que no es Windows
- **ENTONCES** se lanza PlatformNotSupportedException (la implementacion usa NAudio y WinMM); el listado de dispositivos devuelve una lista vacia
- **Test:** (sin test)

### Escenario: Errores de suscriptores sin registro (carencia conocida)
- **CUANDO** un suscriptor lanza una excepcion al recibir una muestra
- **ENTONCES** la excepcion se descarta en silencio, sin registro en el log
- **Test:** (sin test)

---

## Requisito: Reproduccion y listado de dispositivos

El sistema DEBE listar dispositivos de entrada ("in:N") y salida ("out:N") en Windows y reproducir audio PCM por el dispositivo de salida por defecto con un buffer que descarta muestras si se desborda.

### Escenario: Transmision de audio
- **CUANDO** se transmite un bloque de muestras no vacio
- **ENTONCES** se crea la salida de audio en la primera llamada, a la tasa de captura o 12000 Hz si no hay captura, y se encolan las muestras; un bloque vacio no hace nada
- **Test:** (sin test)

### Escenario: Listado de dispositivos
- **CUANDO** se piden los dispositivos en Windows
- **ENTONCES** se devuelven las entradas como "in:i" y las salidas como "out:i" con su nombre
- **Test:** (sin test)

---

## Requisito: Procesamiento de espectro por FFT

El sistema DEBE convertir bloques de muestras PCM16 en lineas de espectro en decibelios usando una FFT con ventana Hann, un piso de -120 dB y resolucion igual a la tasa de muestreo dividida por el tamano de la FFT, de 0 Hz a la mitad de la tasa de muestreo.

### Escenario: Linea de espectro valida
- **CUANDO** se procesa un bloque con exactamente el tamano de la FFT que contiene una senoidal
- **ENTONCES** se devuelve una linea con marca de tiempo, magnitudes en dB (N/2 mas 1 bins), resolucion y rango de frecuencias
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ProcesadorEspectroTests.cs (Procesar_MuestrasPcmConSeno_DevuelveLineaEspectroValida)

### Escenario: Tamano de bloque incorrecto
- **CUANDO** el bloque no tiene exactamente el tamano de la FFT
- **ENTONCES** se lanza ArgumentException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ProcesadorEspectroTests.cs (Procesar_CantidadMuestrasIncorrecta_LanzaArgumentException)

### Escenario: Tasa de muestreo invalida
- **CUANDO** la tasa de muestreo es 0 o negativa
- **ENTONCES** el constructor lanza ArgumentOutOfRangeException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ProcesadorEspectroTests.cs (Constructor_TasaMuestreoCero_LanzaArgumentOutOfRangeException)

### Escenario: Procesado por bloques con solapamiento
- **CUANDO** se procesa un bloque largo con un solapamiento entre 0 y 99 por ciento (por defecto 50)
- **ENTONCES** se devuelven varias lineas con el avance correspondiente; con menos muestras que la ventana la lista esta vacia, y un solapamiento fuera de rango lanza ArgumentOutOfRangeException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ProcesadorEspectroTests.cs (ProcesarBloque_ConSolapamiento_DevuelveMultiplesLineas)

### Escenario: Uso tras liberar
- **CUANDO** se procesa tras Dispose
- **ENTONCES** se lanza ObjectDisposedException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ProcesadorEspectroTests.cs (Procesar_DespuesDeDispose_LanzaObjectDisposedException)

---

## Requisito: Implementacion de FFT con seleccion automatica

El sistema DEBE usar la FFT nativa FFTW3 si esta disponible y, si no, la implementacion gestionada Cooley-Tukey (tamano potencia de 2), con el mismo resultado funcional.

### Escenario: Sin FFTW3
- **CUANDO** FFTW3 no esta disponible o falla la creacion de su plan
- **ENTONCES** se usa Cooley-Tukey y el nombre de la implementacion lo refleja
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/FabricaTransformadaFourierTests.cs (Crear_SinFftw3_RetornaCooleyTukey)

### Escenario: Senoidal pura
- **CUANDO** se transforma una senoidal pura
- **ENTONCES** el pico aparece en la frecuencia correcta
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/TransformadaCooleyTukeyTests.cs (CalcularMagnitudDb_SenosPuros_PicoEnFrecuenciaCorrecta)

### Escenario: Silencio
- **CUANDO** la entrada es silencio
- **ENTONCES** todas las magnitudes quedan por debajo del piso minimo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/TransformadaCooleyTukeyTests.cs (CalcularMagnitudDb_Silencio_TodosPorDebajoDelPisoMinimo)

### Escenario: Tamano no potencia de 2
- **CUANDO** se crea una transformada Cooley-Tukey con un tamano que no es potencia de 2
- **ENTONCES** se lanza ArgumentException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/TransformadaCooleyTukeyTests.cs (Constructor_TamanoNoPotenciaDe2_LanzaArgumentException)

### Escenario: Funciones de ventana
- **CUANDO** se aplican las ventanas Hann, Hamming o Blackman-Harris
- **ENTONCES** son simetricas, con los extremos y el centro esperados (Hann 0 y 1; Hamming 0,08 y 1)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/VentanasDspTests.cs (AplicarHann_EsSimetrica)

### Escenario: Ventanas Hamming y Blackman-Harris sin uso en el espectro (carencia conocida)
- **CUANDO** se calcula el espectro del waterfall
- **ENTONCES** la ventana es siempre Hann; Hamming y Blackman-Harris existen pero no son seleccionables
- **Test:** (sin test)

---

## Requisito: Servicio de waterfall

El sistema DEBE generar lineas de espectro a partir del audio del pipeline mientras el servicio esta activo, con un tamano de FFT por defecto de 2048 y un 50 por ciento de solapamiento, y avisar mediante el evento LineaEspectroGenerada.

### Escenario: Inicio con pipeline activo
- **CUANDO** se inicia el waterfall con el pipeline de audio activo
- **ENTONCES** el servicio queda activo, toma la tasa de muestreo del pipeline y se suscribe a su audio
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ServicioWaterfallTests.cs (IniciarAsync_ConPipelineActivo_ActivaServicio)

### Escenario: Inicio con pipeline inactivo
- **CUANDO** se inicia el waterfall con el pipeline inactivo
- **ENTONCES** se lanza InvalidOperationException
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ServicioWaterfallTests.cs (IniciarAsync_ConPipelineInactivo_LanzaExcepcion)

### Escenario: Inicio repetido
- **CUANDO** se inicia un servicio ya activo
- **ENTONCES** no hace nada
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ServicioWaterfallTests.cs (IniciarAsync_YaActivo_NoHaceNada)

### Escenario: Parada
- **CUANDO** se detiene un servicio activo
- **ENTONCES** se desuscribe del pipeline y queda inactivo; detener uno no iniciado no lanza excepcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ServicioWaterfallTests.cs (DetenerAsync_DespuesDeIniciar_DesactivaServicio)

### Escenario: Linea generada al llenar el buffer
- **CUANDO** se acumulan tantas muestras como el tamano de la FFT
- **ENTONCES** se dispara el evento con las magnitudes y el rango de frecuencias, y la segunda mitad del buffer se conserva para el solapamiento
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ServicioWaterfallTests.cs (LineaEspectroGenerada_AlRecibirMuestraCompleta_DisparaEvento)

### Escenario: Tamano de FFT personalizado
- **CUANDO** se inicia con un tamano de FFT distinto del predeterminado
- **ENTONCES** el servicio usa ese tamano
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Dsp/ServicioWaterfallTests.cs (IniciarAsync_ConTamanoFftPersonalizado_UsaElTamanoEspecificado)

---

## Requisito: Distribucion del waterfall por SignalR

El sistema DEBE enviar a todos los clientes conectados al hub de waterfall cada linea de espectro como bytes de 0 a 255 (rango de -120 dB a 0 dB), limitando el envio a unos 30 fotogramas por segundo (intervalo minimo de 33 ms).

### Escenario: Conversion de magnitudes
- **CUANDO** se convierten magnitudes de -120 dB a 0 dB
- **ENTONCES** se mapean linealmente de 0 a 255, con silencio igual a 0 y maximo igual a 255, recortando los valores fuera de rango
- **Test:** tests/RadioAficionado.Servicio.Tests/Hubs/HubWaterfallTests.cs (ConvertirMagnitudesABytes_RangoCompleto_MapeoLinealCorrecto)

### Escenario: Rendimiento de la conversion
- **CUANDO** se convierte una linea de 2048 magnitudes
- **ENTONCES** la conversion es rapida (la prueba fija un limite de tiempo)
- **Test:** tests/RadioAficionado.Servicio.Tests/Hubs/HubWaterfallTests.cs (ConvertirMagnitudesABytes_Tamano2048_RendimientoAceptable)

### Escenario: Suscripcion unica y limite de fotogramas
- **CUANDO** se conecta el primer cliente al hub
- **ENTONCES** el hub se suscribe una sola vez (estado estatico) al evento del servicio de waterfall y descarta las lineas que llegan antes de 33 ms desde el ultimo envio
- **Test:** (sin test)

### Escenario: Consumidores locales del evento
- **CUANDO** el servicio genera una linea
- **ENTONCES** tambien la reciben el panel de escritorio y el cliente de relevo SignalR remoto
- **Test:** (sin test)
