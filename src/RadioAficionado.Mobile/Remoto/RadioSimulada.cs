using System.Globalization;
using System.Text.Json;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>
/// Radio simulada del modo demostracion: estado, espectro y decodificaciones sinteticos, con PTT que se suelta sin latido (2 s) y a
/// los 180 s, igual que la radio real. No contacta con ningun servidor ni transmite nada.
/// </summary>
public sealed class RadioSimulada : IClienteRelay, IDisposable
{
    private static readonly string[] _indicativos = { "EA4ABC", "DL1XYZ", "W1AW", "JA1ZZZ", "F6FGH", "G3ABC", "I2PQR", "PY2XX", "VK3AB", "EA7DEF" };
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly TimeProvider _reloj;
    private readonly Random _azar;
    private readonly object _candado = new();
    private ITimer? _temporizador;
    private int _contador;
    private DateTime _ultimoLatidoUtc;
    private DateTime _inicioPttUtc;
    private bool _espectroActivo;
    private int _lineasPorSegundo = 5;
    private bool _decodificacionesActivas;
    private EstadoRigRemotoDto _estado = new(14_074_000, "14.074.000", "FT8", "20 m", 5, false, 'A', 50, false, true, 1.2, 0.2);
    private Guid _perfilActivo = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>Segundos sin latido tras los que la radio simulada suelta el PTT.</summary>
    public const int SegundosSinLatido = 2;

    /// <summary>Limite de transmision continua.</summary>
    public const int LimiteSegundos = 180;

    /// <summary>Crea la radio simulada.</summary>
    /// <param name="reloj">Reloj (temporizadores).</param>
    /// <param name="semilla">Semilla del generador de datos.</param>
    public RadioSimulada(TimeProvider reloj, int semilla = 42)
    {
        _reloj = reloj;
        _azar = new Random(semilla);
    }

    /// <inheritdoc />
    public EstadoConexionRelay Estado { get; private set; } = EstadoConexionRelay.Desconectado;

    /// <inheritdoc />
    public bool ServicioDisponible => Estado == EstadoConexionRelay.Conectado;

    /// <inheritdoc />
    public bool EsDemo => true;

    /// <inheritdoc />
    public EstadoRigRemotoDto? UltimoEstadoRig => _estado;

    /// <inheritdoc />
    public DateTime? UltimaActualizacionUtc { get; private set; }

    /// <inheritdoc />
    public VersionProtocoloRelay? VersionServidor { get; } = new(
        VersionProtocoloRelay.Actual, "1.0.0", new[] { "espectro", "decodificaciones", "latido-ptt", "satelites", "perfiles" }, string.Empty);

    /// <inheritdoc />
    public event Action<EstadoConexionRelay>? EstadoCambiado;

    /// <inheritdoc />
    public event Action<EstadoRigRemotoDto>? EstadoRigRecibido;

    /// <inheritdoc />
    public event Action<bool>? ServicioConectadoCambiado;

    /// <inheritdoc />
    public event Action<LineaEspectroRemotaDto>? LineaEspectroRecibida;

    /// <inheritdoc />
    public event Action<MensajeDecodificadoRemotoDto>? MensajeRecibido;

#pragma warning disable CS0067 // La demostracion no simula satelites ni cortes de red, pero cumple el contrato.
    /// <inheritdoc />
    public event Action<EstadoSeguimientoRemotoDto>? SeguimientoRecibido;

    /// <inheritdoc />
    public event Action? ConexionPerdida;
#pragma warning restore CS0067

    /// <inheritdoc />
    public bool Soporta(string funcion) => VersionServidor!.Funciones.Contains(funcion, StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public Task ConectarAsync(CancellationToken ct = default)
    {
        Estado = EstadoConexionRelay.Conectado;
        EstadoCambiado?.Invoke(Estado);
        ServicioConectadoCambiado?.Invoke(true);
        Publicar(_estado);
        _temporizador ??= _reloj.CreateTimer(_ => Latir(), null, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ReintentarAsync(CancellationToken ct = default) => ConectarAsync(ct);

    /// <inheritdoc />
    public Task DesconectarAsync()
    {
        _temporizador?.Dispose();
        _temporizador = null;
        Estado = EstadoConexionRelay.Desconectado;
        EstadoCambiado?.Invoke(Estado);
        return Task.CompletedTask;
    }

    private void Publicar(EstadoRigRemotoDto estado)
    {
        _estado = estado;
        UltimaActualizacionUtc = _reloj.GetUtcNow().UtcDateTime;
        EstadoRigRecibido?.Invoke(estado);
    }

    /// <summary>Avanza la simulacion un paso de 250 ms: libera el PTT si falta el latido o se supera el limite y genera datos.</summary>
    public void Latir()
    {
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        bool liberar = false;
        lock (_candado)
        {
            _contador++;
            if (_estado.Transmitiendo)
            {
                bool sinLatido = (ahora - _ultimoLatidoUtc).TotalSeconds > SegundosSinLatido;
                bool limite = (ahora - _inicioPttUtc).TotalSeconds >= LimiteSegundos;
                liberar = sinLatido || limite;
            }
        }

        if (liberar)
        {
            Publicar(_estado with { Transmitiendo = false });
        }

        if (_espectroActivo && _contador % Math.Max(1, 4 / Math.Max(1, _lineasPorSegundo)) == 0)
        {
            LineaEspectroRecibida?.Invoke(GenerarLinea());
        }

        if (_decodificacionesActivas && _contador % 16 == 0)
        {
            MensajeRecibido?.Invoke(GenerarMensaje(ahora));
        }

        if (_contador % 8 == 0)
        {
            double ruido = _azar.NextDouble();
            Publicar(_estado with { NivelSenal = 3 + (int)(ruido * 6), Swr = _estado.Transmitiendo ? 1.3 + (ruido * 0.4) : 1.2, Alc = _estado.Transmitiendo ? 0.3 : 0.0 });
        }
    }

    /// <summary>Genera una linea de espectro sintetica con ruido y algunas senales.</summary>
    /// <returns>Linea de 1024 bins.</returns>
    public LineaEspectroRemotaDto GenerarLinea()
    {
        byte[] bins = new byte[1024];
        for (int i = 0; i < bins.Length; i++)
        {
            bins[i] = (byte)(20 + _azar.Next(0, 25));
        }

        foreach (int centro in new[] { 120, 330, 560, 790 })
        {
            for (int d = -6; d <= 6; d++)
            {
                int indice = centro + d;
                bins[indice] = (byte)Math.Min(255, bins[indice] + (200 - (Math.Abs(d) * 25)));
            }
        }

        return new LineaEspectroRemotaDto(bins, 3.0, _estado.FrecuenciaHz);
    }

    private MensajeDecodificadoRemotoDto GenerarMensaje(DateTime ahora)
    {
        string emisor = _indicativos[_azar.Next(_indicativos.Length)];
        string destino = _indicativos[_azar.Next(_indicativos.Length)];
        bool cq = _azar.Next(3) == 0;
        string texto = cq ? $"CQ {emisor} IN80" : $"{destino} {emisor} -{_azar.Next(1, 20):00}";
        return new MensajeDecodificadoRemotoDto(ahora, 500 + _azar.Next(2500), -_azar.Next(1, 24), 0.1, _estado.Modo, texto, emisor, cq ? null : destino, null, null, "texto");
    }

    /// <inheritdoc />
    public Task<RespuestaRemotoRig> EnviarComandoAsync(TipoComandoRig tipo, IReadOnlyDictionary<string, string>? payload = null, CancellationToken ct = default)
    {
        Guid id = Guid.NewGuid();
        string Valor() => payload is not null && payload.TryGetValue("valor", out string? v) ? v : string.Empty;
        RespuestaRemotoRig respuesta;
        switch (tipo)
        {
            case TipoComandoRig.ObtenerEstado:
                Publicar(_estado);
                respuesta = RespuestaRemotoRig.Exito(id);
                break;
            case TipoComandoRig.CambiarFrecuencia:
            case TipoComandoRig.CambiarBanda:
                if (long.TryParse(Valor(), NumberStyles.None, CultureInfo.InvariantCulture, out long hz) && hz is >= AnalizadorFrecuencia.MinimaHz and <= AnalizadorFrecuencia.MaximaHz)
                {
                    Publicar(_estado with { FrecuenciaHz = hz, FrecuenciaDisplay = AnalizadorFrecuencia.Formatear(hz), Banda = AnalizadorFrecuencia.Banda(hz) });
                    respuesta = RespuestaRemotoRig.Exito(id);
                }
                else
                {
                    respuesta = RespuestaRemotoRig.ErrorConCodigo(id, 400, "Frecuencia no valida", "peticion_invalida");
                }

                break;
            case TipoComandoRig.CambiarModo:
                Publicar(_estado with { Modo = Valor().ToUpperInvariant() });
                respuesta = RespuestaRemotoRig.Exito(id);
                break;
            case TipoComandoRig.CambiarVfo:
                Publicar(_estado with { VfoActivo = Valor().Length > 0 ? char.ToUpperInvariant(Valor()[0]) : 'A' });
                respuesta = RespuestaRemotoRig.Exito(id);
                break;
            case TipoComandoRig.CambiarSplit:
                Publicar(_estado with { SplitActivo = bool.TryParse(Valor(), out bool s) && s });
                respuesta = RespuestaRemotoRig.Exito(id);
                break;
            case TipoComandoRig.CambiarPotencia:
                if (double.TryParse(Valor(), NumberStyles.Float, CultureInfo.InvariantCulture, out double w) && w is >= 0 and <= 100)
                {
                    Publicar(_estado with { PotenciaVatios = w });
                    respuesta = RespuestaRemotoRig.Exito(id);
                }
                else
                {
                    respuesta = RespuestaRemotoRig.ErrorConCodigo(id, 400, "Potencia no valida", "peticion_invalida");
                }

                break;
            case TipoComandoRig.CambiarPtt:
                respuesta = CambiarPtt(id, bool.TryParse(Valor(), out bool activar) && activar);
                break;
            case TipoComandoRig.LatidoPtt:
                RegistrarLatido();
                respuesta = RespuestaRemotoRig.Exito(id);
                break;
            case TipoComandoRig.ListarPerfiles:
                respuesta = RespuestaRemotoRig.Exito(id, new Dictionary<string, string> { ["json"] = ListaPerfiles() });
                break;
            case TipoComandoRig.ActivarPerfil:
                respuesta = ActivarPerfil(id, payload);
                break;
            default:
                respuesta = RespuestaRemotoRig.ErrorConCodigo(id, 400, "Comando no soportado en la demostración", "comando_no_soportado");
                break;
        }

        return Task.FromResult(respuesta);
    }

    private RespuestaRemotoRig CambiarPtt(Guid id, bool activar)
    {
        if (activar)
        {
            lock (_candado)
            {
                _inicioPttUtc = _reloj.GetUtcNow().UtcDateTime;
                _ultimoLatidoUtc = _inicioPttUtc;
            }

            Publicar(_estado with { Transmitiendo = true });
        }
        else
        {
            Publicar(_estado with { Transmitiendo = false });
        }

        return RespuestaRemotoRig.Exito(id, new Dictionary<string, string> { ["titular"] = "demo", ["limiteSegundos"] = LimiteSegundos.ToString(CultureInfo.InvariantCulture) });
    }

    private string ListaPerfiles()
    {
        object datos = new
        {
            perfiles = new[]
            {
                new { id = Guid.Parse("11111111-1111-1111-1111-111111111111"), nombre = "IC-7300 (demo)", descripcionModelo = "Icom IC-7300", estado = "Aprobado", esActivable = true },
                new { id = Guid.Parse("22222222-2222-2222-2222-222222222222"), nombre = "FT-991A (demo)", descripcionModelo = "Yaesu FT-991A", estado = "Aprobado", esActivable = true },
                new { id = Guid.Parse("33333333-3333-3333-3333-333333333333"), nombre = "Perfil nuevo (pendiente)", descripcionModelo = "Kenwood TS-590", estado = "Pendiente", esActivable = false }
            },
            activoId = _perfilActivo
        };
        return JsonSerializer.Serialize(datos, _json);
    }

    private RespuestaRemotoRig ActivarPerfil(Guid id, IReadOnlyDictionary<string, string>? payload)
    {
        if (payload is null || !payload.TryGetValue("perfilId", out string? texto) || !Guid.TryParse(texto, out Guid perfil))
        {
            return RespuestaRemotoRig.ErrorConCodigo(id, 400, "Perfil no valido", "peticion_invalida");
        }

        if (perfil == Guid.Parse("33333333-3333-3333-3333-333333333333"))
        {
            return RespuestaRemotoRig.ErrorConCodigo(id, 409, "El perfil está pendiente de aprobación en el PC de casa.", "perfil_pendiente");
        }

        _perfilActivo = perfil;
        return RespuestaRemotoRig.Exito(id);
    }

    /// <inheritdoc />
    public void EnviarLatidoPtt() => RegistrarLatido();

    private void RegistrarLatido()
    {
        lock (_candado)
        {
            _ultimoLatidoUtc = _reloj.GetUtcNow().UtcDateTime;
        }
    }

    /// <inheritdoc />
    public Task SuscribirEspectroAsync(bool activa, int lineasPorSegundo)
    {
        _espectroActivo = activa;
        _lineasPorSegundo = Math.Clamp(lineasPorSegundo, 1, 10);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SuscribirDecodificacionesAsync(bool activa)
    {
        _decodificacionesActivas = activa;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose() => _temporizador?.Dispose();
}

/// <summary>
/// Cliente que delega en la radio real o en la simulada segun el modo, y reemite sus eventos para que los paneles no tengan que
/// volver a suscribirse al cambiar de modo.
/// </summary>
public sealed class ConmutadorRelay : IClienteRelay
{
    private IClienteRelay _actual;
    private readonly IClienteRelay _real;
    private readonly IClienteRelay _demo;

    /// <summary>Crea el conmutador en modo real.</summary>
    /// <param name="real">Cliente del servidor.</param>
    /// <param name="demo">Radio simulada.</param>
    public ConmutadorRelay(IClienteRelay real, IClienteRelay demo)
    {
        _real = real;
        _demo = demo;
        _actual = real;
        foreach (IClienteRelay c in new IClienteRelay[] { real, demo })
        {
            IClienteRelay origen = c;
            c.EstadoCambiado += e => { if (ReferenceEquals(_actual, origen)) { EstadoCambiado?.Invoke(e); } };
            c.EstadoRigRecibido += e => { if (ReferenceEquals(_actual, origen)) { EstadoRigRecibido?.Invoke(e); } };
            c.ServicioConectadoCambiado += e => { if (ReferenceEquals(_actual, origen)) { ServicioConectadoCambiado?.Invoke(e); } };
            c.LineaEspectroRecibida += e => { if (ReferenceEquals(_actual, origen)) { LineaEspectroRecibida?.Invoke(e); } };
            c.MensajeRecibido += e => { if (ReferenceEquals(_actual, origen)) { MensajeRecibido?.Invoke(e); } };
            c.SeguimientoRecibido += e => { if (ReferenceEquals(_actual, origen)) { SeguimientoRecibido?.Invoke(e); } };
            c.ConexionPerdida += () => { if (ReferenceEquals(_actual, origen)) { ConexionPerdida?.Invoke(); } };
        }
    }

    /// <summary>Cambia a la radio simulada o a la real.</summary>
    /// <param name="demo">true para la demostracion.</param>
    /// <returns>Tarea.</returns>
    public async Task UsarDemoAsync(bool demo)
    {
        IClienteRelay anterior = _actual;
        _actual = demo ? _demo : _real;
        if (!ReferenceEquals(anterior, _actual))
        {
            await anterior.DesconectarAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public EstadoConexionRelay Estado => _actual.Estado;

    /// <inheritdoc />
    public bool ServicioDisponible => _actual.ServicioDisponible;

    /// <inheritdoc />
    public bool EsDemo => _actual.EsDemo;

    /// <inheritdoc />
    public EstadoRigRemotoDto? UltimoEstadoRig => _actual.UltimoEstadoRig;

    /// <inheritdoc />
    public DateTime? UltimaActualizacionUtc => _actual.UltimaActualizacionUtc;

    /// <inheritdoc />
    public VersionProtocoloRelay? VersionServidor => _actual.VersionServidor;

    /// <inheritdoc />
    public event Action<EstadoConexionRelay>? EstadoCambiado;

    /// <inheritdoc />
    public event Action<EstadoRigRemotoDto>? EstadoRigRecibido;

    /// <inheritdoc />
    public event Action<bool>? ServicioConectadoCambiado;

    /// <inheritdoc />
    public event Action<LineaEspectroRemotaDto>? LineaEspectroRecibida;

    /// <inheritdoc />
    public event Action<MensajeDecodificadoRemotoDto>? MensajeRecibido;

    /// <inheritdoc />
    public event Action<EstadoSeguimientoRemotoDto>? SeguimientoRecibido;

    /// <inheritdoc />
    public event Action? ConexionPerdida;

    /// <inheritdoc />
    public bool Soporta(string funcion) => _actual.Soporta(funcion);

    /// <inheritdoc />
    public Task ConectarAsync(CancellationToken ct = default) => _actual.ConectarAsync(ct);

    /// <inheritdoc />
    public Task ReintentarAsync(CancellationToken ct = default) => _actual.ReintentarAsync(ct);

    /// <inheritdoc />
    public Task DesconectarAsync() => _actual.DesconectarAsync();

    /// <inheritdoc />
    public Task<RespuestaRemotoRig> EnviarComandoAsync(TipoComandoRig tipo, IReadOnlyDictionary<string, string>? payload = null, CancellationToken ct = default)
        => _actual.EnviarComandoAsync(tipo, payload, ct);

    /// <inheritdoc />
    public void EnviarLatidoPtt() => _actual.EnviarLatidoPtt();

    /// <inheritdoc />
    public Task SuscribirEspectroAsync(bool activa, int lineasPorSegundo) => _actual.SuscribirEspectroAsync(activa, lineasPorSegundo);

    /// <inheritdoc />
    public Task SuscribirDecodificacionesAsync(bool activa) => _actual.SuscribirDecodificacionesAsync(activa);
}
