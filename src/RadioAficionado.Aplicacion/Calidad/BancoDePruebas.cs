using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Parametros de una medicion del banco de pruebas.</summary>
/// <param name="Titulo">Titulo del informe.</param>
/// <param name="CarpetaWavReal">Carpeta con las grabaciones del usuario (solo lectura); nulo para no usar material real.</param>
/// <param name="UsarSintetico">True para medir tambien el material sintetico.</param>
/// <param name="Sintetico">Parametros del material sintetico (SNR, casos por nivel y semilla).</param>
/// <param name="Densidades">Senales superpuestas por periodo a medir en el sintetico (1 = una senal).</param>
/// <param name="Modos">Modos a medir.</param>
/// <param name="ReferenciaViva">True para medir tambien contra el motor externo reejecutado (si esta instalado).</param>
/// <param name="MaximoPeriodosReales">Maximo de periodos reales (muestra estratificada).</param>
/// <param name="Profundidad">Profundidad del motor externo (1 a 3).</param>
/// <param name="Concurrencia">Ejecuciones simultaneas del motor externo.</param>
/// <param name="CarpetaTrabajo">Carpeta temporal para el material sintetico (se crea y se borra); nulo para usar la temporal del sistema.</param>
/// <param name="ToleranciaHz">Tolerancia de frecuencia del emparejado.</param>
/// <param name="Dia">Si se indica, solo se miden los periodos reales de ese dia (comparacion diaria del historial).</param>
public sealed record ConfiguracionMedicion(
    string Titulo,
    string? CarpetaWavReal,
    bool UsarSintetico,
    ConfiguracionSintetico Sintetico,
    IReadOnlyList<int> Densidades,
    IReadOnlyList<ModoOperacion> Modos,
    bool ReferenciaViva = true,
    int MaximoPeriodosReales = 300,
    int Profundidad = 3,
    int Concurrencia = 4,
    string? CarpetaTrabajo = null,
    int ToleranciaHz = ComparadorDecodificaciones.ToleranciaHzPorDefecto,
    DateOnly? Dia = null);

/// <summary>Avance de una medicion.</summary>
/// <param name="Fase">Fase (<c>seleccion</c>, <c>real</c>, <c>sintetico</c>, <c>informe</c>).</param>
/// <param name="Hecho">Unidades hechas.</param>
/// <param name="Total">Unidades totales de la fase.</param>
/// <param name="Detalle">Detalle opcional (modo en curso).</param>
public sealed record ProgresoMedicion(string Fase, int Hecho, int Total, string? Detalle);

/// <summary>Entrada del manifiesto de material real (solo el nombre, el tamano y el SHA-256; el audio no se copia).</summary>
/// <param name="IdPeriodo">Periodo.</param>
/// <param name="Nombre">Nombre del fichero.</param>
/// <param name="Tamano">Tamano en bytes.</param>
/// <param name="Sha256">Huella SHA-256 en hexadecimal.</param>
public sealed record EntradaManifiesto(string IdPeriodo, string Nombre, long Tamano, string Sha256);

/// <summary>Resultado de una medicion: el informe y el manifiesto del material real usado.</summary>
/// <param name="Informe">Informe.</param>
/// <param name="Manifiesto">Manifiesto del material real.</param>
public sealed record ResultadoBanco(InformeCalidad Informe, IReadOnlyList<EntradaManifiesto> Manifiesto);

/// <summary>Seleccion determinista y estratificada de periodos reales.</summary>
public static class SelectorMaterial
{
    /// <summary>
    /// Selecciona hasta <paramref name="maximo"/> periodos repartidos entre pocos, medios y muchos mensajes de referencia. Si hay menos
    /// periodos que el maximo se usan todos.
    /// </summary>
    /// <param name="periodosConConteo">Periodos y numero de mensajes de referencia de cada uno.</param>
    /// <param name="maximo">Maximo de periodos.</param>
    /// <returns>Periodos elegidos, ordenados.</returns>
    public static IReadOnlyList<string> Seleccionar(IReadOnlyDictionary<string, int> periodosConConteo, int maximo)
    {
        ArgumentNullException.ThrowIfNull(periodosConConteo);
        List<KeyValuePair<string, int>> ordenados = periodosConConteo.OrderBy(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();
        if (maximo <= 0 || ordenados.Count <= maximo)
        {
            return ordenados.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        }

        List<string> elegidos = new();
        int estratos = 3;
        for (int e = 0; e < estratos; e++)
        {
            int desde = ordenados.Count * e / estratos;
            int hasta = ordenados.Count * (e + 1) / estratos;
            int cupo = (maximo * (e + 1) / estratos) - (maximo * e / estratos);
            int tamano = hasta - desde;
            for (int i = 0; i < cupo && i < tamano; i++)
            {
                elegidos.Add(ordenados[desde + (int)((long)i * tamano / cupo)].Key);
            }
        }

        return elegidos.Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
    }
}

/// <summary>
/// Banco de pruebas: mide los decodificadores propios y el motor externo contra el historial real, la referencia viva y el material
/// sintetico, y produce un informe reproducible.
/// </summary>
/// <remarks>
/// Nunca cuenta "no disponible" como cero: un decodificador sin biblioteca o que solo detecta simbolos aparece con su estado y su
/// motivo. Las grabaciones del usuario se leen sin modificarse; el motor externo trabaja sobre copias en carpetas temporales propias.
/// </remarks>
public sealed class BancoDePruebas
{
    private const int TasaEsperadaHz = 12000;

    private readonly IRegistroDecodificadores? _registro;
    private readonly IMotorDecodificacionExterno? _motor;
    private readonly IGeneradorMaterialSintetico? _generador;
    private readonly IAlmacenHistorialWsjtx? _historial;
    private readonly TimeProvider _reloj;
    private readonly ILogger<BancoDePruebas>? _logger;

    /// <summary>Crea el banco de pruebas.</summary>
    /// <param name="registro">Registro de decodificadores propios (opcional).</param>
    /// <param name="motor">Motor externo (opcional).</param>
    /// <param name="generador">Generador de material sintetico (opcional).</param>
    /// <param name="historial">Almacen del historial importado de WSJT-X (opcional).</param>
    /// <param name="reloj">Reloj (para la fecha del informe).</param>
    /// <param name="logger">Registro (opcional).</param>
    public BancoDePruebas(
        IRegistroDecodificadores? registro,
        IMotorDecodificacionExterno? motor,
        IGeneradorMaterialSintetico? generador,
        IAlmacenHistorialWsjtx? historial,
        TimeProvider? reloj = null,
        ILogger<BancoDePruebas>? logger = null)
    {
        _registro = registro;
        _motor = motor;
        _generador = generador;
        _historial = historial;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>Nombre del modo tal como lo escribe WSJT-X en su historial.</summary>
    /// <param name="modo">Modo.</param>
    /// <returns>Texto del modo.</returns>
    public static string NombreModoHistorial(ModoOperacion modo) => modo.ToString().ToUpperInvariant();

    /// <summary>Formato con el que se listan los mensajes en el detalle de un periodo.</summary>
    /// <param name="m">Mensaje.</param>
    /// <returns>Texto con frecuencia.</returns>
    public static string FormatoLinea(MensajeReferencia m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return string.Create(CultureInfo.InvariantCulture, $"{NormalizadorMensajes.Normalizar(m.Texto)} @ {m.FrecuenciaHz} Hz");
    }

    /// <summary>Ejecuta la medicion.</summary>
    /// <param name="configuracion">Parametros.</param>
    /// <param name="progreso">Avance (opcional).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Informe y manifiesto.</returns>
    public async Task<ResultadoBanco> MedirAsync(ConfiguracionMedicion configuracion, IProgress<ProgresoMedicion>? progreso = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        Acumulador acc = new();
        List<EntradaManifiesto> manifiesto = new();
        int concurrencia = Math.Clamp(configuracion.Concurrencia, 1, 8);

        if (!string.IsNullOrWhiteSpace(configuracion.CarpetaWavReal))
        {
            await MedirRealAsync(configuracion, acc, manifiesto, concurrencia, progreso, ct).ConfigureAwait(false);
        }

        if (configuracion.UsarSintetico)
        {
            await MedirSinteticoAsync(configuracion, acc, manifiesto, concurrencia, progreso, ct).ConfigureAwait(false);
        }

        progreso?.Report(new ProgresoMedicion("informe", 1, 1, null));
        InformeCalidad informe = acc.Construir(configuracion, manifiesto, _motor, _reloj, concurrencia);
        return new ResultadoBanco(informe, manifiesto);
    }

    // ---------------------------------------------------------------- material real

    private async Task MedirRealAsync(ConfiguracionMedicion cfg, Acumulador acc, List<EntradaManifiesto> manifiesto, int concurrencia, IProgress<ProgresoMedicion>? progreso, CancellationToken ct)
    {
        string carpeta = cfg.CarpetaWavReal!;
        if (!Directory.Exists(carpeta))
        {
            acc.Avisos.Add($"carpeta_no_encontrada:{Path.GetFileName(carpeta)}");
            return;
        }

        foreach (ModoOperacion modo in cfg.Modos)
        {
            ct.ThrowIfCancellationRequested();
            string nombreModo = NombreModoHistorial(modo);
            IReadOnlyList<LineaHistorial> lineas = _historial is null
                ? Array.Empty<LineaHistorial>()
                : await _historial.ConsultarRxPorModoAsync(nombreModo, ct).ConfigureAwait(false);

            string? prefijoDia = cfg.Dia?.ToString("yyMMdd", CultureInfo.InvariantCulture);
            Dictionary<string, List<MensajeReferencia>> referenciaPorPeriodo = lineas
                .Where(l => prefijoDia is null || l.IdPeriodo.StartsWith(prefijoDia, StringComparison.Ordinal))
                .GroupBy(l => l.IdPeriodo)
                .ToDictionary(g => g.Key, g => g.Select(l => new MensajeReferencia(l.IdPeriodo, modo, l.Texto, l.FrecuenciaAudioHz, l.Snr, l.DeltaTiempo, "historial")).ToList());

            if (referenciaPorPeriodo.Count == 0)
            {
                // Sin historial de recepcion: solo cabe la referencia viva sobre grabaciones cuyo modo se conozca; no se adivina el modo de un WAV.
                foreach (string fuente in new[] { FuentesMedicion.Propio, FuentesMedicion.Externo })
                {
                    acc.Modos.Add(Vacio(nombreModo, fuente, "real", TiposReferencia.Historial, EstadosMedicion.SinReferencia, "sin_historial_de_recepcion"));
                }

                continue;
            }

            // Comprobar el material: existe, formato esperado y audio completo.
            Dictionary<string, AudioWav> validos = new(StringComparer.Ordinal);
            Dictionary<string, string> rutas = new(StringComparer.Ordinal);
            Dictionary<string, int> conteo = new(StringComparer.Ordinal);
            foreach (string id in referenciaPorPeriodo.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                string ruta = Path.Combine(carpeta, id + ".wav");
                if (!File.Exists(ruta))
                {
                    acc.Omitir(id + ".wav", "sin_wav");
                    continue;
                }

                try
                {
                    AudioWav audio = FormatoWav.Leer(ruta);
                    if (audio.TasaHz != TasaEsperadaHz)
                    {
                        acc.Omitir(id + ".wav", "tasa_no_esperada");
                    }
                    else if (audio.DuracionSegundos < 14.5)
                    {
                        acc.Omitir(id + ".wav", "duracion_no_esperada");
                    }
                    else if (audio.SegundosConSenal() < (int)audio.DuracionSegundos - 1)
                    {
                        acc.Omitir(id + ".wav", "wav_truncado");
                    }
                    else
                    {
                        validos[id] = audio;
                        rutas[id] = ruta;
                        conteo[id] = referenciaPorPeriodo[id].Count;
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    acc.Omitir(id + ".wav", "formato_no_valido");
                }
            }

            IReadOnlyList<string> elegidos = SelectorMaterial.Seleccionar(conteo, cfg.MaximoPeriodosReales);
            progreso?.Report(new ProgresoMedicion("seleccion", elegidos.Count, conteo.Count, nombreModo));
            foreach (string id in elegidos)
            {
                FileInfo info = new(rutas[id]);
                manifiesto.Add(new EntradaManifiesto(id, info.Name, info.Length, Sha256Hex(rutas[id])));
            }

            List<MensajeReferencia> referencia = elegidos.SelectMany(id => referenciaPorPeriodo[id]).ToList();
            Dictionary<string, IReadOnlyList<MensajeReferencia>> propio = new();
            Dictionary<string, IReadOnlyList<MensajeReferencia>> externo = new();

            // Decodificador propio (solo si entrega mensajes completos).
            EstadoPropio estadoPropio = EvaluarPropio(modo);
            if (estadoPropio.Capacidad == CapacidadDecodificacion.MensajesCompletos)
            {
                int hecho = 0;
                foreach (string id in elegidos)
                {
                    ct.ThrowIfCancellationRequested();
                    propio[id] = await DecodificarPropioAsync(modo, validos[id], id, nombreModo, acc, ct).ConfigureAwait(false);
                    progreso?.Report(new ProgresoMedicion("real", ++hecho, elegidos.Count, nombreModo + "/propio"));
                }
            }

            // Motor externo.
            bool externoDisponible = _motor is not null && _motor.Disponibilidad.Disponible && _motor.ModosSoportados.Contains(modo);
            if (externoDisponible)
            {
                int hecho = 0;
                using SemaphoreSlim cupo = new(concurrencia);
                List<Task> tareas = new();
                object bloqueo = new();
                foreach (string id in elegidos)
                {
                    string ruta = rutas[id];
                    string idLocal = id;
                    await cupo.WaitAsync(ct).ConfigureAwait(false);
                    tareas.Add(Task.Run(async () =>
                    {
                        try
                        {
                            ResultadoMotorExterno r = await _motor!.DecodificarAsync(ruta, modo, cfg.Profundidad, ct).ConfigureAwait(false);
                            lock (bloqueo)
                            {
                                if (r.Fallo)
                                {
                                    acc.Avisos.Add($"motor_externo_fallo:{idLocal}:{r.Motivo}");
                                    externo[idLocal] = Array.Empty<MensajeReferencia>();
                                    acc.FalloExterno(nombreModo);
                                }
                                else
                                {
                                    externo[idLocal] = r.Mensajes;
                                    acc.Coste(nombreModo, FuentesMedicion.Externo, r.SegundosDuracion, 0, r.SegundosDuracion);
                                }

                                hecho++;
                            }

                            progreso?.Report(new ProgresoMedicion("real", hecho, elegidos.Count, nombreModo + "/externo"));
                        }
                        finally
                        {
                            cupo.Release();
                        }
                    }, ct));
                }

                await Task.WhenAll(tareas).ConfigureAwait(false);
            }

            // Resumenes. Fallos del motor externo: el periodo se mide como sin mensajes y se avisa.
            List<MensajeReferencia> obtenidosPropio = propio.Values.SelectMany(x => x).ToList();
            List<MensajeReferencia> obtenidosExterno = externo.Values.SelectMany(x => x).ToList();

            // Propio contra historial.
            if (estadoPropio.Capacidad == CapacidadDecodificacion.MensajesCompletos)
            {
                acc.AnadirComparacion(nombreModo, FuentesMedicion.Propio, "real", TiposReferencia.Historial, referencia, obtenidosPropio, elegidos.Count, cfg.ToleranciaHz);
            }
            else
            {
                acc.Modos.Add(Vacio(nombreModo, FuentesMedicion.Propio, "real", TiposReferencia.Historial, EstadoDe(estadoPropio.Capacidad), estadoPropio.Motivo));
            }

            // Externo contra historial.
            if (externoDisponible)
            {
                acc.AnadirComparacion(nombreModo, FuentesMedicion.Externo, "real", TiposReferencia.Historial, referencia, obtenidosExterno, elegidos.Count, cfg.ToleranciaHz);
                if (cfg.ReferenciaViva && estadoPropio.Capacidad == CapacidadDecodificacion.MensajesCompletos)
                {
                    acc.AnadirComparacion(nombreModo, FuentesMedicion.Propio, "real", TiposReferencia.Viva, obtenidosExterno, obtenidosPropio, elegidos.Count, cfg.ToleranciaHz);
                }
            }
            else
            {
                acc.Modos.Add(Vacio(nombreModo, FuentesMedicion.Externo, "real", TiposReferencia.Historial, EstadosMedicion.NoDisponible, MotivoMotor(modo)));
            }
        }
    }

    // ---------------------------------------------------------------- material sintetico

    private async Task MedirSinteticoAsync(ConfiguracionMedicion cfg, Acumulador acc, List<EntradaManifiesto> manifiesto, int concurrencia, IProgress<ProgresoMedicion>? progreso, CancellationToken ct)
    {
        foreach (ModoOperacion modo in cfg.Modos)
        {
            string nombreModo = NombreModoHistorial(modo);
            EstadoDisponibilidad disp = _generador is null ? EstadoDisponibilidad.No("sin_generador") : _generador.Disponibilidad(modo);
            if (!disp.Disponible)
            {
                foreach (string fuente in new[] { FuentesMedicion.Propio, FuentesMedicion.Externo })
                {
                    acc.Modos.Add(Vacio(nombreModo, fuente, "sintetico", TiposReferencia.Sintetica, EstadosMedicion.NoDisponible, "generador:" + disp.Motivo));
                }

                continue;
            }

            EstadoPropio estadoPropio = EvaluarPropio(modo);
            bool externoDisponible = _motor is not null && _motor.Disponibilidad.Disponible && _motor.ModosSoportados.Contains(modo);

            foreach (int densidad in cfg.Densidades.Distinct().OrderBy(d => d))
            {
                ct.ThrowIfCancellationRequested();
                string carpetaCasos = Path.Combine(cfg.CarpetaTrabajo ?? Path.GetTempPath(), "ra-calidad-" + Guid.NewGuid().ToString("N"));
                try
                {
                    IReadOnlyList<CasoSintetico> casos = await _generador!.GenerarAsync(cfg.Sintetico with { Modo = modo, Densidad = densidad }, carpetaCasos, ct).ConfigureAwait(false);
                    string material = densidad == 1 ? "sintetico" : $"sintetico-d{densidad}";
                    foreach (CasoSintetico caso in casos)
                    {
                        manifiesto.Add(new EntradaManifiesto(caso.IdPeriodo, Path.GetFileName(caso.RutaWav), new FileInfo(caso.RutaWav).Length, Sha256Hex(caso.RutaWav)));
                    }

                    List<MensajeReferencia> verdad = casos.SelectMany(c => c.Senales.Select(s => new MensajeReferencia(c.IdPeriodo, modo, s.Texto, s.FrecuenciaHz, (int)Math.Round(s.SnrDb), s.DeltaTiempo, "sintetico"))).ToList();
                    Dictionary<string, double> snrPorCaso = casos.ToDictionary(c => c.IdPeriodo, c => c.SnrDb);

                    // Externo.
                    if (externoDisponible)
                    {
                        List<MensajeReferencia> obtenidos = new();
                        object bloqueo = new();
                        int hecho = 0;
                        using SemaphoreSlim cupo = new(concurrencia);
                        List<Task> tareas = new();
                        foreach (CasoSintetico caso in casos)
                        {
                            await cupo.WaitAsync(ct).ConfigureAwait(false);
                            CasoSintetico c = caso;
                            tareas.Add(Task.Run(async () =>
                            {
                                try
                                {
                                    ResultadoMotorExterno r = await _motor!.DecodificarAsync(c.RutaWav, modo, cfg.Profundidad, ct).ConfigureAwait(false);
                                    lock (bloqueo)
                                    {
                                        if (r.Fallo)
                                        {
                                            acc.Avisos.Add($"motor_externo_fallo:{c.IdPeriodo}:{r.Motivo}");
                                            acc.FalloExterno(nombreModo);
                                        }
                                        else
                                        {
                                            obtenidos.AddRange(r.Mensajes);
                                            acc.Coste(nombreModo, FuentesMedicion.Externo, r.SegundosDuracion, 0, r.SegundosDuracion);
                                        }

                                        hecho++;
                                    }

                                    progreso?.Report(new ProgresoMedicion("sintetico", hecho, casos.Count, $"{nombreModo}/externo/d{densidad}"));
                                }
                                finally
                                {
                                    cupo.Release();
                                }
                            }, ct));
                        }

                        await Task.WhenAll(tareas).ConfigureAwait(false);
                        acc.AnadirSintetico(nombreModo, FuentesMedicion.Externo, material, densidad, verdad, obtenidos, casos.Count, snrPorCaso, cfg.ToleranciaHz);
                    }
                    else
                    {
                        acc.Modos.Add(Vacio(nombreModo, FuentesMedicion.Externo, material, TiposReferencia.Sintetica, EstadosMedicion.NoDisponible, MotivoMotor(modo)));
                    }

                    // Propio.
                    if (estadoPropio.Capacidad == CapacidadDecodificacion.MensajesCompletos)
                    {
                        List<MensajeReferencia> obtenidos = new();
                        int hecho = 0;
                        foreach (CasoSintetico caso in casos)
                        {
                            ct.ThrowIfCancellationRequested();
                            AudioWav audio = FormatoWav.Leer(caso.RutaWav);
                            obtenidos.AddRange(await DecodificarPropioAsync(modo, audio, caso.IdPeriodo, nombreModo, acc, ct).ConfigureAwait(false));
                            progreso?.Report(new ProgresoMedicion("sintetico", ++hecho, casos.Count, $"{nombreModo}/propio/d{densidad}"));
                        }

                        acc.AnadirSintetico(nombreModo, FuentesMedicion.Propio, material, densidad, verdad, obtenidos, casos.Count, snrPorCaso, cfg.ToleranciaHz);
                    }
                    else
                    {
                        acc.Modos.Add(Vacio(nombreModo, FuentesMedicion.Propio, material, TiposReferencia.Sintetica, EstadoDe(estadoPropio.Capacidad), estadoPropio.Motivo));
                    }
                }
                finally
                {
                    BorrarCarpeta(carpetaCasos);
                }
            }
        }
    }

    // ---------------------------------------------------------------- utilidades

    private sealed record EstadoPropio(CapacidadDecodificacion Capacidad, string? Motivo);

    private EstadoPropio EvaluarPropio(ModoOperacion modo)
    {
        IDecodificadorDigital? decodificador = _registro?.ObtenerPorModo(modo);
        if (decodificador is null)
        {
            return new EstadoPropio(CapacidadDecodificacion.NoDisponible, "sin_decodificador_propio");
        }

        if (decodificador is IDecodificadorAutodescrito autodescrito)
        {
            return new EstadoPropio(autodescrito.Capacidad, autodescrito.MotivoCapacidad);
        }

        return new EstadoPropio(CapacidadDecodificacion.MensajesCompletos, null);
    }

    private string MotivoMotor(ModoOperacion modo)
    {
        if (_motor is null)
        {
            return "motor_externo_no_configurado";
        }

        if (!_motor.Disponibilidad.Disponible)
        {
            return _motor.Disponibilidad.Motivo ?? "motor_externo_no_disponible";
        }

        return "modo_no_soportado_por_el_motor_externo";
    }

    private static string EstadoDe(CapacidadDecodificacion capacidad) => capacidad == CapacidadDecodificacion.SoloSimbolos ? EstadosMedicion.SoloSimbolos : EstadosMedicion.NoDisponible;

    private static ResumenModo Vacio(string modo, string fuente, string material, string tipoReferencia, string estado, string? motivo) =>
        new(modo, fuente, material, tipoReferencia, estado, motivo, 0, 0, 0, 0, 0, 0, 0, 0, null, null, null, null, null, null);

    private async Task<IReadOnlyList<MensajeReferencia>> DecodificarPropioAsync(ModoOperacion modo, AudioWav audio, string idPeriodo, string nombreModo, Acumulador acc, CancellationToken ct)
    {
        IDecodificadorDigital decodificador = _registro!.ObtenerPorModo(modo)!;
        if (audio.TasaHz != decodificador.TasaDeMuestreoRequeridaHz)
        {
            acc.Omitir(idPeriodo + ".wav", "tasa_no_esperada");
            return Array.Empty<MensajeReferencia>();
        }

        DateTimeOffset marca = ParsearPeriodo(idPeriodo);
        List<MensajeReferencia> resultado = new();
        Process proceso = Process.GetCurrentProcess();
        TimeSpan cpuAntes = proceso.TotalProcessorTime;
        Stopwatch reloj = Stopwatch.StartNew();
        double ultimoBloque = 0;
        await decodificador.IniciarAsync(ct).ConfigureAwait(false);
        try
        {
            const int bloque = 6000;
            for (int inicio = 0; inicio < audio.Muestras.Length; inicio += bloque)
            {
                int longitud = Math.Min(bloque, audio.Muestras.Length - inicio);
                double antesBloque = reloj.Elapsed.TotalSeconds;
                IReadOnlyList<MensajeDecodificado> mensajes = await decodificador
                    .ProcesarAudioAsync(new MuestraAudio(audio.Muestras.AsMemory(inicio, longitud), audio.TasaHz, marca), ct)
                    .ConfigureAwait(false);
                ultimoBloque = reloj.Elapsed.TotalSeconds - antesBloque;
                foreach (MensajeDecodificado m in mensajes)
                {
                    resultado.Add(new MensajeReferencia(idPeriodo, modo, m.Texto, m.FrecuenciaAudioHz, m.Snr, m.DeltaTiempo, "propio"));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "El decodificador propio fallo en el periodo {Periodo}.", idPeriodo);
            acc.Avisos.Add($"decodificador_propio_fallo:{idPeriodo}");
        }
        finally
        {
            await decodificador.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
        }

        reloj.Stop();
        proceso.Refresh();
        acc.Coste(nombreModo, FuentesMedicion.Propio, (proceso.TotalProcessorTime - cpuAntes).TotalSeconds, proceso.PeakWorkingSet64 / 1048576.0, ultimoBloque);
        return resultado;
    }

    /// <summary>Alimenta un decodificador propio con un audio completo en bloques de medio segundo y devuelve sus mensajes.</summary>
    /// <param name="decodificador">Decodificador (el llamador garantiza que entrega mensajes completos y que la tasa coincide).</param>
    /// <param name="modo">Modo.</param>
    /// <param name="audio">Audio.</param>
    /// <param name="idPeriodo">Periodo asignado a los mensajes.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Mensajes decodificados.</returns>
    public static async Task<IReadOnlyList<MensajeReferencia>> DecodificarAudioPropioAsync(IDecodificadorDigital decodificador, ModoOperacion modo, AudioWav audio, string idPeriodo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(decodificador);
        ArgumentNullException.ThrowIfNull(audio);
        DateTimeOffset marca = ParsearPeriodo(idPeriodo);
        List<MensajeReferencia> resultado = new();
        await decodificador.IniciarAsync(ct).ConfigureAwait(false);
        try
        {
            const int bloque = 6000;
            for (int inicio = 0; inicio < audio.Muestras.Length; inicio += bloque)
            {
                int longitud = Math.Min(bloque, audio.Muestras.Length - inicio);
                IReadOnlyList<MensajeDecodificado> mensajes = await decodificador
                    .ProcesarAudioAsync(new MuestraAudio(audio.Muestras.AsMemory(inicio, longitud), audio.TasaHz, marca), ct)
                    .ConfigureAwait(false);
                foreach (MensajeDecodificado m in mensajes)
                {
                    resultado.Add(new MensajeReferencia(idPeriodo, modo, m.Texto, m.FrecuenciaAudioHz, m.Snr, m.DeltaTiempo, "propio"));
                }
            }
        }
        finally
        {
            await decodificador.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
        }

        return resultado;
    }

    /// <summary>Convierte un periodo <c>YYMMDD_HHMMSS</c> en fecha UTC (o la fecha minima si no es valido).</summary>
    /// <param name="idPeriodo">Periodo.</param>
    /// <returns>Fecha UTC.</returns>
    public static DateTimeOffset ParsearPeriodo(string idPeriodo)
    {
        if (idPeriodo is { Length: 13 } && DateTime.TryParseExact(idPeriodo, "yyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime fecha))
        {
            return new DateTimeOffset(fecha, TimeSpan.Zero);
        }

        return DateTimeOffset.MinValue;
    }

    private static string Sha256Hex(string ruta)
    {
        using FileStream flujo = File.OpenRead(ruta);
        return Convert.ToHexString(SHA256.HashData(flujo));
    }

    private static void BorrarCarpeta(string carpeta)
    {
        try
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, true);
            }
        }
        catch (IOException)
        {
            // Carpeta temporal propia: si no se puede borrar ahora se reintenta al cerrar el sistema; no invalida la medicion.
        }
    }

    // ---------------------------------------------------------------- acumulador

    private sealed class Acumulador
    {
        private readonly Dictionary<string, List<(double Cpu, double Memoria, double Retardo)>> _costes = new();
        private readonly Dictionary<string, int> _fallosExterno = new();

        /// <summary>Resumen de resultados por modo.</summary>
        public List<ResumenModo> Modos { get; } = new();

        /// <summary>Curvas de rendimiento por modo.</summary>
        public List<CurvaModo> Curvas { get; } = new();

        /// <summary>Detalle de resultados por periodo.</summary>
        public List<DetallePeriodo> Periodos { get; } = new();

        /// <summary>Material omitido y motivo.</summary>
        public List<MaterialOmitido> Omitidos { get; } = new();

        /// <summary>Avisos generados durante la medicion.</summary>
        public List<string> Avisos { get; } = new();

        /// <summary>Registra un material omitido de la medicion junto con el motivo.</summary>
        public void Omitir(string nombre, string motivo)
        {
            if (!Omitidos.Any(o => o.Nombre == nombre && o.Motivo == motivo))
            {
                Omitidos.Add(new MaterialOmitido(nombre, motivo));
            }
        }

        /// <summary>Acumula el coste de ejecucion (CPU, memoria y retardo) de un modo y fuente.</summary>
        public void Coste(string modo, string fuente, double cpu, double memoriaMb, double retardo)
        {
            string clave = modo + "|" + fuente;
            if (!_costes.TryGetValue(clave, out List<(double, double, double)>? lista))
            {
                lista = new List<(double, double, double)>();
                _costes[clave] = lista;
            }

            lista.Add((cpu, memoriaMb, retardo));
        }

        /// <summary>Cuenta un fallo del motor externo para el modo indicado.</summary>
        public void FalloExterno(string modo) => _fallosExterno[modo] = _fallosExterno.GetValueOrDefault(modo) + 1;

        /// <summary>Anade una comparacion contra una referencia al acumulado del modo y fuente.</summary>
        public void AnadirComparacion(string modo, string fuente, string material, string tipoReferencia, IReadOnlyList<MensajeReferencia> referencia, IReadOnlyList<MensajeReferencia> obtenidos, int periodos, int tolerancia)
        {
            ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(referencia, obtenidos, tolerancia);
            Modos.Add(ResumirComparacion(modo, fuente, material, tipoReferencia, periodos, referencia.Count, obtenidos.Count, r));
            AnadirDetalle(modo, fuente, tipoReferencia, r);
        }

        /// <summary>Anade el resultado de una prueba sintetica con la densidad indicada.</summary>
        public void AnadirSintetico(string modo, string fuente, string material, int densidad, IReadOnlyList<MensajeReferencia> verdad, IReadOnlyList<MensajeReferencia> obtenidos, int periodos, IReadOnlyDictionary<string, double> snrPorCaso, int tolerancia)
        {
            ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(verdad, obtenidos, tolerancia);
            Modos.Add(ResumirComparacion(modo, fuente, material, TiposReferencia.Sintetica, periodos, verdad.Count, obtenidos.Count, r));
            AnadirDetalle(modo, fuente, TiposReferencia.Sintetica, r);

            HashSet<MensajeReferencia> acertadas = r.Coincidencias.Select(p => p.Referencia).ToHashSet();
            List<IntentoSensibilidad> intentos = verdad.Select(v => new IntentoSensibilidad(snrPorCaso.TryGetValue(v.IdPeriodo, out double snr) ? snr : v.Snr, acertadas.Contains(v))).ToList();
            CurvaSensibilidad curva = CalculadorSensibilidad.Calcular(intentos);
            Curvas.Add(new CurvaModo(modo, fuente, densidad, curva.Puntos, curva.Umbral50, curva.Umbral90));
        }

        private void AnadirDetalle(string modo, string fuente, string tipoReferencia, ResultadoEmparejado r)
        {
            IEnumerable<string> periodos = r.Perdidos.Select(m => m.IdPeriodo).Concat(r.Extras.Select(m => m.IdPeriodo)).Distinct().OrderBy(p => p, StringComparer.Ordinal);
            foreach (string periodo in periodos)
            {
                List<string> perdidos = r.Perdidos.Where(m => m.IdPeriodo == periodo).Select(FormatoLinea).OrderBy(x => x, StringComparer.Ordinal).ToList();
                List<string> extras = r.Extras.Where(m => m.IdPeriodo == periodo).Select(FormatoLinea).OrderBy(x => x, StringComparer.Ordinal).ToList();
                Periodos.Add(new DetallePeriodo(modo, fuente, tipoReferencia, periodo, perdidos, extras));
            }
        }

        private static ResumenModo ResumirComparacion(string modo, string fuente, string material, string tipoReferencia, int periodos, int totalReferencia, int totalObtenidos, ResultadoEmparejado r)
        {
            int plausibles = r.Extras.Count(e => ClasificadorExtras.EsPlausible(e.Texto));
            double? recuperacion = totalReferencia == 0 ? null : Math.Round((double)r.Coincidencias.Count / totalReferencia, 4);
            double? pcExtras = totalObtenidos == 0 ? null : Math.Round((double)r.Extras.Count / totalObtenidos, 4);
            List<double> dSnr = r.Coincidencias.Select(p => (double)(p.Obtenido.Snr - p.Referencia.Snr)).ToList();
            double? snrMedio = dSnr.Count == 0 ? null : Math.Round(dSnr.Average(), 3);
            double? snrDesv = dSnr.Count < 2 ? null : Math.Round(Math.Sqrt(dSnr.Sum(x => Math.Pow(x - dSnr.Average(), 2)) / (dSnr.Count - 1)), 3);
            double? dt = r.Coincidencias.Count == 0 ? null : Math.Round(r.Coincidencias.Average(p => Math.Abs(p.Obtenido.DeltaTiempo - p.Referencia.DeltaTiempo)), 3);
            double? df = r.Coincidencias.Count == 0 ? null : Math.Round(r.Coincidencias.Average(p => (double)Math.Abs(p.Obtenido.FrecuenciaHz - p.Referencia.FrecuenciaHz)), 3);
            return new ResumenModo(modo, fuente, material, tipoReferencia, EstadosMedicion.Medido, null, periodos, totalReferencia, totalObtenidos,
                r.Coincidencias.Count, r.Perdidos.Count, r.Extras.Count, plausibles, r.Extras.Count - plausibles, recuperacion, pcExtras, snrMedio, snrDesv, dt, df);
        }

        /// <summary>Construye el informe de calidad final con todo lo acumulado.</summary>
        public InformeCalidad Construir(ConfiguracionMedicion cfg, IReadOnlyList<EntradaManifiesto> manifiesto, IMotorDecodificacionExterno? motor, TimeProvider reloj, int concurrencia)
        {
            List<string> avisos = Avisos.Distinct().OrderBy(a => a, StringComparer.Ordinal).ToList();
            foreach (KeyValuePair<string, int> fallo in _fallosExterno.OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                avisos.Add($"motor_externo_fallos:{fallo.Key}:{fallo.Value}");
            }

            string huella = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                string.Join('\n', manifiesto.OrderBy(m => m.IdPeriodo, StringComparer.Ordinal).ThenBy(m => m.Nombre, StringComparer.Ordinal).Select(m => m.IdPeriodo + ":" + m.Sha256)))));

            string parametros = string.Create(CultureInfo.InvariantCulture,
                $"modos={string.Join(',', cfg.Modos)}; profundidad={cfg.Profundidad}; maxPeriodosReales={cfg.MaximoPeriodosReales}; toleranciaHz={cfg.ToleranciaHz}; densidades={string.Join(',', cfg.Densidades)}; snr={cfg.Sintetico.SnrMinimo}..{cfg.Sintetico.SnrMaximo}/{cfg.Sintetico.Paso}; casosPorNivel={cfg.Sintetico.CasosPorNivel}; semilla={cfg.Sintetico.Semilla}; referenciaViva={cfg.ReferenciaViva}");

            List<CosteModo> costes = _costes.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c =>
            {
                string[] partes = c.Key.Split('|');
                return new CosteModo(partes[0], partes[1], c.Value.Count, Math.Round(c.Value.Average(x => x.Cpu), 3), Math.Round(c.Value.Max(x => x.Cpu), 3), Math.Round(c.Value.Max(x => x.Memoria), 1), Math.Round(c.Value.Average(x => x.Retardo), 3), concurrencia);
            }).ToList();

            string material = (string.IsNullOrWhiteSpace(cfg.CarpetaWavReal) ? string.Empty : "real") + (cfg.UsarSintetico ? (string.IsNullOrWhiteSpace(cfg.CarpetaWavReal) ? "sintetico" : "+sintetico") : string.Empty);
            DateTimeOffset ahora = reloj.GetUtcNow();
            EntornoInforme entorno = new(
                ahora.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessorCount} CPU"),
                System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                motor?.VersionDetectada,
                parametros,
                huella,
                concurrencia);

            return new InformeCalidad(
                InformeCalidad.EsquemaActual,
                "informe-calidad-" + ahora.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture),
                cfg.Titulo,
                material.Length == 0 ? "ninguno" : material,
                Modos.OrderBy(m => m.Modo, StringComparer.Ordinal).ThenBy(m => m.Material, StringComparer.Ordinal).ThenBy(m => m.TipoReferencia, StringComparer.Ordinal).ThenBy(m => m.Fuente, StringComparer.Ordinal).ToList(),
                Curvas.OrderBy(c => c.Modo, StringComparer.Ordinal).ThenBy(c => c.Densidad).ThenBy(c => c.Fuente, StringComparer.Ordinal).ToList(),
                Periodos.OrderBy(p => p.Modo, StringComparer.Ordinal).ThenBy(p => p.TipoReferencia, StringComparer.Ordinal).ThenBy(p => p.Fuente, StringComparer.Ordinal).ThenBy(p => p.IdPeriodo, StringComparer.Ordinal).ToList(),
                Omitidos.OrderBy(o => o.Nombre, StringComparer.Ordinal).ThenBy(o => o.Motivo, StringComparer.Ordinal).ToList(),
                avisos,
                entorno,
                costes);
        }
    }
}
