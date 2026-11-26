using System.Text.Json;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;

namespace RadioAficionado.PruebasHardware.Simulacion;

/// <summary>
/// Base de los receptores que emiten bloques IQ al ritmo del reloj de la herramienta (simulado o reproduccion de una captura).
/// La marca de cada bloque sale del reloj de muestras, de modo que las muestras perdidas se detectan contando.
/// </summary>
public abstract class ReceptorEmitidoPorReloj : IReceptorSdr
{
    private readonly IReloj _reloj;
    private readonly DateTimeOffset _origenMuestras;
    private CancellationTokenSource? _cancelacion;
    private Task? _tarea;
    private long _muestrasEmitidas;

    /// <summary>Crea el receptor.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="muestrasPorBloque">Tamano de bloque.</param>
    protected ReceptorEmitidoPorReloj(IReloj reloj, int muestrasPorBloque)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        MuestrasPorBloque = Math.Max(256, muestrasPorBloque);
        _origenMuestras = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        TasaDeMuestreoHz = 2_400_000;
        FrecuenciaCentralHz = 145_000_000;
        AnchoDeBandaHz = 200_000;
        GananciaDb = 20;
    }

    /// <summary>Muestras por bloque emitido.</summary>
    protected int MuestrasPorBloque { get; }

    /// <inheritdoc />
    public bool EstaConectado { get; protected set; }

    /// <inheritdoc />
    public double FrecuenciaCentralHz { get; protected set; }

    /// <inheritdoc />
    public double AnchoDeBandaHz { get; protected set; }

    /// <inheritdoc />
    public double GananciaDb { get; protected set; }

    /// <inheritdoc />
    public double TasaDeMuestreoHz { get; protected set; }

    /// <inheritdoc />
    public string? DispositivoActual { get; protected set; }

    /// <inheritdoc />
    public event EventHandler<MuestrasSdrEventArgs>? MuestrasRecibidas;

    /// <summary>Genera un bloque. Devuelve null para indicar que ese bloque se pierde (la marca avanza igualmente).</summary>
    /// <param name="indice">Indice del bloque.</param>
    /// <returns>Muestras I y Q o null si el bloque se pierde.</returns>
    protected abstract (double[] I, double[] Q)? GenerarBloque(long indice);

    /// <summary>Pone el receptor en marcha tras ajustar sus parametros.</summary>
    protected virtual void AlConectar()
    {
    }

    /// <inheritdoc />
    public Task ConectarAsync(string dispositivo, CancellationToken ct = default)
    {
        DispositivoActual = dispositivo;
        EstaConectado = true;
        _muestrasEmitidas = 0;
        AlConectar();
        _cancelacion = new CancellationTokenSource();
        CancellationToken token = _cancelacion.Token;
        _tarea = Task.Run(() => BucleAsync(token), CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task DesconectarAsync(CancellationToken ct = default)
    {
        EstaConectado = false;
        DispositivoActual = null;
        CancellationTokenSource? cts = Interlocked.Exchange(ref _cancelacion, null);
        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
            if (_tarea is not null)
            {
                try
                {
                    await _tarea.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Parada normal.
                }
            }

            cts.Dispose();
        }
    }

    /// <inheritdoc />
    public Task ConfigurarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default)
    {
        FrecuenciaCentralHz = frecuenciaHz;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ConfigurarGananciaAsync(double gananciaDb, CancellationToken ct = default)
    {
        GananciaDb = gananciaDb;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ConfigurarAnchoDeBandaAsync(double anchoBandaHz, CancellationToken ct = default)
    {
        AnchoDeBandaHz = anchoBandaHz;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public abstract IReadOnlyList<DispositivoSdr> ObtenerDispositivosDisponibles();

    /// <inheritdoc />
    public void Dispose()
    {
        DesconectarAsync().GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }

    private async Task BucleAsync(CancellationToken ct)
    {
        long indice = 0;
        TimeSpan duracionBloque = TimeSpan.FromSeconds(MuestrasPorBloque / TasaDeMuestreoHz);
        TimeSpan origen = _reloj.Transcurrido;
        while (!ct.IsCancellationRequested)
        {
            // Cada bloque vence en un instante fijo del reloj virtual: si la maquina va con retraso se emiten los bloques atrasados
            // seguidos (como el buffer de un receptor real) en lugar de acumular deriva.
            TimeSpan espera = origen + TimeSpan.FromTicks(duracionBloque.Ticks * (indice + 1)) - _reloj.Transcurrido;
            if (espera > TimeSpan.Zero)
            {
                try
                {
                    await _reloj.EsperarAsync(espera, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }

            (double[] I, double[] Q)? bloque = GenerarBloque(indice);
            DateTimeOffset marca = _origenMuestras + TimeSpan.FromSeconds(indice * (double)MuestrasPorBloque / TasaDeMuestreoHz);
            indice++;
            if (bloque is null || !EstaConectado)
            {
                continue;
            }

            _muestrasEmitidas += bloque.Value.I.Length;
            try
            {
                MuestrasRecibidas?.Invoke(this, new MuestrasSdrEventArgs
                {
                    MuestrasI = bloque.Value.I,
                    MuestrasQ = bloque.Value.Q,
                    FrecuenciaCentralHz = FrecuenciaCentralHz,
                    Marca = marca
                });
            }
            catch (Exception)
            {
                // Un suscriptor que falla no detiene el receptor (como con un receptor real).
            }
        }
    }
}

/// <summary>
/// Receptor SDR simulado: una emisora en una frecuencia conocida con un error de reloj (ppm) configurable y perdida opcional de
/// bloques, mas ruido determinista (semilla fija). Sirve para ejecutar el plan HW-SDR sin receptor.
/// </summary>
public sealed class SimuladorSdr : ReceptorEmitidoPorReloj
{
    private readonly double _emisoraHz;
    private readonly double _errorPpm;
    private readonly int _cadaNPerdido;
    private readonly Random _ruido = new(42);
    private double _fase;

    /// <summary>Crea el receptor simulado.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="emisoraHz">Frecuencia real de la emisora simulada.</param>
    /// <param name="errorPpm">Error del reloj del receptor en partes por millon (positivo: la emisora aparece mas arriba).</param>
    /// <param name="cadaNPerdido">Si es mayor que 0, se pierde un bloque de cada N (modela desbordamientos).</param>
    /// <param name="muestrasPorBloque">Tamano de bloque.</param>
    public SimuladorSdr(IReloj reloj, double emisoraHz = 145_500_000, double errorPpm = 0, int cadaNPerdido = 0, int muestrasPorBloque = 32768)
        : base(reloj, muestrasPorBloque)
    {
        _emisoraHz = emisoraHz;
        _errorPpm = errorPpm;
        _cadaNPerdido = cadaNPerdido;
    }

    /// <inheritdoc />
    public override IReadOnlyList<DispositivoSdr> ObtenerDispositivosDisponibles()
        => new List<DispositivoSdr> { new("Receptor simulado", "sim", "SIM0001", new Dictionary<string, string> { ["driver"] = "sim" }) };

    /// <summary>Simula que el receptor se desenchufa en caliente.</summary>
    public void Desenchufar() => EstaConectado = false;

    /// <summary>Asigna la tasa de muestreo antes de conectar.</summary>
    /// <param name="tasaHz">Tasa.</param>
    public void FijarTasa(double tasaHz) => TasaDeMuestreoHz = tasaHz;

    /// <inheritdoc />
    protected override (double[] I, double[] Q)? GenerarBloque(long indice)
    {
        double aparenteHz = _emisoraHz * (1.0 + _errorPpm * 1e-6);
        double desplazamiento = aparenteHz - FrecuenciaCentralHz;
        double incremento = 2.0 * Math.PI * desplazamiento / TasaDeMuestreoHz;
        double amplitud = Math.Min(1.0, 0.1 * Math.Pow(10.0, (GananciaDb - 20.0) / 20.0));

        double[] i = new double[MuestrasPorBloque];
        double[] q = new double[MuestrasPorBloque];
        for (int n = 0; n < MuestrasPorBloque; n++)
        {
            i[n] = (amplitud * Math.Cos(_fase)) + ((_ruido.NextDouble() - 0.5) * 0.002);
            q[n] = (amplitud * Math.Sin(_fase)) + ((_ruido.NextDouble() - 0.5) * 0.002);
            _fase += incremento;
            if (_fase > Math.PI)
            {
                _fase -= 2.0 * Math.PI;
            }
            else if (_fase < -Math.PI)
            {
                _fase += 2.0 * Math.PI;
            }
        }

        if (_cadaNPerdido > 0 && (indice + 1) % _cadaNPerdido == 0)
        {
            return null;
        }

        return (i, q);
    }
}

/// <summary>Datos que acompanan a una captura grabada.</summary>
/// <param name="TasaHz">Tasa de muestreo.</param>
/// <param name="FrecuenciaCentralHz">Frecuencia central.</param>
/// <param name="Muestras">Numero de muestras.</param>
/// <param name="Fecha">Fecha de la captura (ISO).</param>
public sealed record MetadatosCaptura(double TasaHz, double FrecuenciaCentralHz, long Muestras, string Fecha);

/// <summary>Graba una captura IQ en un fichero local (float32 intercalado I,Q) mas un JSON con la tasa y la frecuencia, para repetir la prueba sin receptor.</summary>
public sealed class GrabadorCaptura : IDisposable
{
    private readonly FileStream _flujo;
    private readonly BinaryWriter _escritor;
    private readonly object _bloqueo = new();
    private bool _cerrado;
    private long _muestras;

    /// <summary>Abre el fichero de captura.</summary>
    /// <param name="carpeta">Carpeta de destino (se crea).</param>
    /// <param name="ahora">Instante para el nombre del fichero.</param>
    public GrabadorCaptura(string carpeta, DateTimeOffset ahora)
    {
        Directory.CreateDirectory(carpeta);
        RutaIq = Path.Combine(carpeta, $"captura-{ahora:yyyyMMdd-HHmmss}.iq");
        _flujo = new FileStream(RutaIq, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        _escritor = new BinaryWriter(_flujo);
    }

    /// <summary>Ruta del fichero .iq.</summary>
    public string RutaIq { get; }

    /// <summary>Ruta del fichero de metadatos.</summary>
    public string RutaMetadatos => Path.ChangeExtension(RutaIq, ".json");

    /// <summary>Anade un bloque.</summary>
    /// <param name="bloque">Muestras recibidas.</param>
    public void Agregar(MuestrasSdrEventArgs bloque)
    {
        lock (_bloqueo)
        {
            // Un bloque en vuelo puede llegar justo despues de cerrar la captura: se descarta, no se escribe en un flujo cerrado.
            if (_cerrado)
            {
                return;
            }

            for (int n = 0; n < bloque.MuestrasI.Length; n++)
            {
                _escritor.Write((float)bloque.MuestrasI[n]);
                _escritor.Write((float)bloque.MuestrasQ[n]);
            }

            _muestras += bloque.MuestrasI.Length;
        }
    }

    /// <summary>Cierra el fichero y escribe los metadatos.</summary>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    /// <param name="centroHz">Frecuencia central.</param>
    /// <param name="ahora">Fecha.</param>
    public void Cerrar(double tasaHz, double centroHz, DateTimeOffset ahora)
    {
        lock (_bloqueo)
        {
            _escritor.Flush();
            _cerrado = true;
            File.WriteAllText(RutaMetadatos, JsonSerializer.Serialize(new MetadatosCaptura(tasaHz, centroHz, _muestras, ahora.ToString("O")), OpcionesJson.Legibles));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_bloqueo)
        {
            _cerrado = true;
            _escritor.Dispose();
            _flujo.Dispose();
        }
    }
}

/// <summary>Reproduce una captura grabada como si fuera un receptor (se repite en bucle): permite repetir una prueba sin receptor.</summary>
public sealed class ReceptorGrabado : ReceptorEmitidoPorReloj
{
    private readonly double[] _i;
    private readonly double[] _q;
    private long _posicion;

    /// <summary>Carga una captura grabada.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="rutaIq">Ruta del .iq (junto a un .json con los metadatos).</param>
    /// <param name="muestrasPorBloque">Tamano de bloque.</param>
    public ReceptorGrabado(IReloj reloj, string rutaIq, int muestrasPorBloque = 32768)
        : base(reloj, muestrasPorBloque)
    {
        string rutaMeta = Path.ChangeExtension(rutaIq, ".json");
        MetadatosCaptura meta = JsonSerializer.Deserialize<MetadatosCaptura>(File.ReadAllText(rutaMeta), OpcionesJson.Legibles)
            ?? throw new InvalidDataException("Metadatos de captura vacios.");
        byte[] bytes = File.ReadAllBytes(rutaIq);
        int total = bytes.Length / 8;
        if (total == 0)
        {
            throw new InvalidDataException("La captura no tiene muestras.");
        }

        _i = new double[total];
        _q = new double[total];
        for (int n = 0; n < total; n++)
        {
            _i[n] = BitConverter.ToSingle(bytes, n * 8);
            _q[n] = BitConverter.ToSingle(bytes, (n * 8) + 4);
        }

        TasaDeMuestreoHz = meta.TasaHz;
        FrecuenciaCentralHz = meta.FrecuenciaCentralHz;
    }

    /// <inheritdoc />
    public override IReadOnlyList<DispositivoSdr> ObtenerDispositivosDisponibles()
        => new List<DispositivoSdr> { new("Captura grabada", "grabado", null, new Dictionary<string, string> { ["driver"] = "grabado" }) };

    /// <inheritdoc />
    protected override (double[] I, double[] Q)? GenerarBloque(long indice)
    {
        double[] i = new double[MuestrasPorBloque];
        double[] q = new double[MuestrasPorBloque];
        for (int n = 0; n < MuestrasPorBloque; n++)
        {
            long p = _posicion++ % _i.Length;
            i[n] = _i[p];
            q[n] = _q[p];
        }

        return (i, q);
    }
}
