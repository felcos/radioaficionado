using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Servicio.Demo;

/// <summary>Estado del modo kiosco.</summary>
/// <param name="Activo">True si la demo automatica esta en bucle.</param>
/// <param name="Pausado">True si alguien toco la pantalla y se muestra la pausa.</param>
/// <param name="Escenario">Escenario en curso.</param>
/// <param name="ContactosCompletados">Contactos virtuales completados desde que arranco el kiosco.</param>
/// <param name="TieneClave">True si la salida esta protegida con clave.</param>
public sealed record EstadoKioscoDto(bool Activo, bool Pausado, string? Escenario, int ContactosCompletados, bool TieneClave);

/// <summary>
/// Modo kiosco: demostracion automatica en bucle (ferias y stands de club). Recorre los escenarios del catalogo, hace contactos virtuales
/// completos sin pedir nada y solo se detiene con la salida del usuario (con clave opcional guardada como huella con sal).
/// </summary>
public sealed class ServicioKiosco : IAsyncDisposable
{
    /// <summary>Segundos que dura cada escenario en el bucle.</summary>
    public const int SegundosPorEscenario = 300;

    private readonly ServicioModoDemo _demo;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioKiosco> _logger;
    private readonly string? _rutaClave;
    private CancellationTokenSource? _cts;
    private Task? _bucle;
    private volatile bool _pausado;
    private volatile string? _escenario;
    private int _contactos;
    private string? _huellaClave;

    /// <summary>Crea el servicio.</summary>
    /// <param name="demo">Orquestador de la demo.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="rutaClave">Fichero donde se guarda la huella de la clave (opcional).</param>
    public ServicioKiosco(ServicioModoDemo demo, TimeProvider reloj, ILogger<ServicioKiosco> logger, string? rutaClave = null)
    {
        _demo = demo;
        _reloj = reloj;
        _logger = logger;
        _rutaClave = rutaClave;
        if (rutaClave is not null && File.Exists(rutaClave))
        {
            _huellaClave = File.ReadAllText(rutaClave).Trim();
        }

        _demo.ContactoRegistrado += (_, _) => Interlocked.Increment(ref _contactos);
    }

    /// <summary>True si el kiosco esta en marcha.</summary>
    public bool Activo => _bucle is not null;

    /// <summary>Estado del kiosco.</summary>
    /// <returns>Estado para la API.</returns>
    public EstadoKioscoDto Estado() => new(Activo, _pausado, _escenario, Volatile.Read(ref _contactos), !string.IsNullOrWhiteSpace(_huellaClave));

    /// <summary>Inicia el bucle del kiosco. Si la demo no estaba activa, la inicia con el primer escenario.</summary>
    /// <param name="clave">Clave de salida opcional (se guarda solo su huella con sal).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    /// <exception cref="ModoDemoException">409 si el kiosco ya esta en marcha.</exception>
    public async Task IniciarAsync(string? clave, CancellationToken ct = default)
    {
        if (Activo)
        {
            throw new ModoDemoException("Demo_Err_KioscoActivo", "El modo kiosco ya esta en marcha.");
        }

        _huellaClave = string.IsNullOrWhiteSpace(clave) ? null : ClaveKiosco.Crear(clave);
        if (_rutaClave is not null)
        {
            if (_huellaClave is null)
            {
                if (File.Exists(_rutaClave))
                {
                    File.Delete(_rutaClave);
                }
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_rutaClave))!);
                await File.WriteAllTextAsync(_rutaClave, _huellaClave, ct).ConfigureAwait(false);
            }
        }

        Interlocked.Exchange(ref _contactos, 0);
        _pausado = false;
        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;
        _bucle = Task.Run(() => BucleAsync(token), token);
        _logger.LogInformation("Modo kiosco iniciado (salida {Proteccion}).", _huellaClave is null ? "libre" : "con clave");
    }

    /// <summary>Alguien toco la pantalla: se muestra la pausa (el kiosco sigue pero sin interaccion nueva) con opcion de continuar o salir.</summary>
    public void Pausar() => _pausado = true;

    /// <summary>Continua tras la pausa.</summary>
    public void Continuar() => _pausado = false;

    /// <summary>Sale del kiosco (y de la demo) si la clave es correcta o no hay clave.</summary>
    /// <param name="clave">Clave escrita.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si salio; false si la clave no coincide.</returns>
    public async Task<bool> SalirAsync(string? clave, CancellationToken ct = default)
    {
        if (!ClaveKiosco.Verificar(clave, _huellaClave))
        {
            return false;
        }

        await DetenerAsync(ct).ConfigureAwait(false);
        await _demo.SalirAsync(true, ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DetenerAsync(CancellationToken.None).ConfigureAwait(false);

    private async Task DetenerAsync(CancellationToken ct)
    {
        CancellationTokenSource? cts = _cts;
        Task? bucle = _bucle;
        _cts = null;
        _bucle = null;
        _pausado = false;
        if (cts is null)
        {
            return;
        }

        await cts.CancelAsync().ConfigureAwait(false);
        try
        {
            if (bucle is not null)
            {
                await bucle.WaitAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Esperado al salir.
        }

        cts.Dispose();
    }

    private async Task BucleAsync(CancellationToken ct)
    {
        try
        {
            int indice = 0;
            while (!ct.IsCancellationRequested)
            {
                IReadOnlyList<EscenarioDemo> escenarios = CatalogoEscenariosDemo.Todos.Where(e => e.Fallo == FalloRadioDemo.Ninguno).ToList();
                EscenarioDemo escenario = escenarios[indice % escenarios.Count];
                indice++;
                _escenario = escenario.Id;
                if (_demo.Modo == ModoAplicacion.Real)
                {
                    await _demo.IniciarAsync(escenario, null, null, ct).ConfigureAwait(false);
                }

                DateTimeOffset fin = _reloj.GetUtcNow().AddSeconds(SegundosPorEscenario);
                while (_reloj.GetUtcNow() < fin && !ct.IsCancellationRequested)
                {
                    await HacerContactoAsync(ct).ConfigureAwait(false);
                }

                if (_demo.Modo == ModoAplicacion.Demo)
                {
                    await _demo.SalirAsync(true, ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Salida normal.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "El modo kiosco termino con un error.");
        }
    }

    private async Task HacerContactoAsync(CancellationToken ct)
    {
        string miIndicativo = _demo.Estado().Indicativo ?? "N0CALL";
        RespuestaVirtual? r = _demo.Transmitir($"CQ {miIndicativo} AA00");
        for (int paso = 0; paso < 3 && r is not null; paso++)
        {
            await EsperarPeriodoAsync(ct).ConfigureAwait(false);
            string texto = paso switch
            {
                0 => $"{r.Indicativo} {miIndicativo} -05",
                1 => $"{r.Indicativo} {miIndicativo} RR73",
                _ => $"{r.Indicativo} {miIndicativo} 73"
            };
            r = _demo.Transmitir(texto);
        }

        await EsperarPeriodoAsync(ct).ConfigureAwait(false);
    }

    private async Task EsperarPeriodoAsync(CancellationToken ct)
    {
        do
        {
            await Task.Delay(TimeSpan.FromSeconds(ServicioModoDemo.SegundosPeriodo), _reloj, ct).ConfigureAwait(false);
        }
        while (_pausado && !ct.IsCancellationRequested);
    }
}
