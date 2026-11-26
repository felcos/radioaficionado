using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Nativo.Rotador;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Satelites;

namespace RadioAficionado.Servicio.Tests.Satelites;

/// <summary>Reloj controlable.</summary>
internal sealed class RelojSeg : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojSeg(DateTime utc)
    {
        _ahora = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    }

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Fijar(DateTime utc)
    {
        _ahora = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    }
}

/// <summary>Fuente orbital con trayectoria guionizada: un paso de 10 minutos de 200 a 40 grados de azimut con elevacion maxima de 60.</summary>
internal sealed class FuenteOrbitalFalsa : IFuenteElementosOrbitales
{
    public FuenteOrbitalFalsa(DateTime aos, double azInicial = 200.0, double azFinal = 40.0)
    {
        Aos = aos;
        Los = aos.AddMinutes(10);
        AzInicial = azInicial;
        AzFinal = azFinal;
    }

    public DateTime Aos { get; }

    public DateTime Los { get; }

    public double AzInicial { get; }

    public double AzFinal { get; }

    public NivelAntiguedadTle Nivel { get; set; } = NivelAntiguedadTle.Reciente;

    public bool Falla { get; set; }

    public bool Bloquea { get; set; }

    public int Calculos { get; private set; }

    public EstadoDopplerSatelite Estado(DateTime t)
    {
        double x = Math.Clamp((t - Aos).TotalSeconds / (Los - Aos).TotalSeconds, 0.0, 1.0);
        double el = 60.0 * 4.0 * x * (1.0 - x);
        if (t < Aos || t > Los)
        {
            el = -5.0;
        }

        double az = AzInicial + (AzFinal - AzInicial) * x;
        az = ((az % 360.0) + 360.0) % 360.0;
        double rr = -6.0 + 12.0 * x;
        return new EstadoDopplerSatelite(new PosicionSatelite(0, 0, 400, az, el, 1000.0 + 500.0 * Math.Abs(x - 0.5), el > 0), rr, t);
    }

    public async Task<EstadoDopplerSatelite> CalcularEstadoAsync(int norad, Coordenadas observador, DateTime momento, CancellationToken ct = default)
    {
        Calculos++;
        if (Bloquea)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        if (Falla)
        {
            throw new InvalidOperationException("fallo del calculo (prueba)");
        }

        return Estado(momento);
    }

    public Task<IReadOnlyList<PasoSatelite>> PredecirPasosAsync(int norad, Coordenadas observador, DateTime desde, DateTime hasta, double elevacionMinima, CancellationToken ct = default)
    {
        SateliteAmateur sat = new(norad, "SAT", "SAT-X", Array.Empty<TransponderSatelite>(), true);
        IReadOnlyList<PasoSatelite> pasos = new List<PasoSatelite> { new(sat, Aos, Los, 60.0, AzInicial, AzFinal) };
        return Task.FromResult(pasos);
    }

    public Task<InfoElementosOrbitales> ObtenerInfoAsync(int norad, CancellationToken ct = default)
    {
        double? dias = Nivel switch
        {
            NivelAntiguedadTle.Desconocido => null,
            NivelAntiguedadTle.Reciente => 1.0,
            NivelAntiguedadTle.Antiguo => 10.0,
            _ => 45.0
        };
        return Task.FromResult(new InfoElementosOrbitales(norad, null, null, dias, Nivel));
    }

    public Task<ResultadoActualizacionTle> ActualizarAsync(bool forzar, CancellationToken ct = default)
        => Task.FromResult(new ResultadoActualizacionTle(true, 1, 0, "cache", null, null));

    public Task<ResultadoActualizacionTle> ImportarAsync(string texto, CancellationToken ct = default)
        => Task.FromResult(new ResultadoActualizacionTle(true, 1, 0, "archivo", null, null));
}

/// <summary>Repositorio de ajustes en memoria.</summary>
internal sealed class AjustesEnMemoria : IRepositorioAjustesSeguimiento
{
    public ConfiguracionSeguimiento Actual { get; set; } = new();

    public event EventHandler? Cambiado;

    public Task<IReadOnlyList<string>> GuardarAsync(ConfiguracionSeguimiento ajustes, CancellationToken ct = default)
    {
        IReadOnlyList<string> errores = ajustes.Validar();
        if (errores.Count == 0)
        {
            Actual = ajustes;
            Cambiado?.Invoke(this, EventArgs.Empty);
        }

        return Task.FromResult(errores);
    }
}

/// <summary>Registro de resumenes en memoria.</summary>
internal sealed class RegistroEnMemoria : IRegistroPasosSeguidos
{
    public List<ResumenPasoSeguido> Resumenes { get; } = new();

    public Task RegistrarAsync(ResumenPasoSeguido resumen, CancellationToken ct = default)
    {
        Resumenes.Add(resumen);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ResumenPasoSeguido>> ListarAsync(int maximo, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<ResumenPasoSeguido>>(Resumenes.AsEnumerable().Reverse().Take(maximo).ToList());
}

/// <summary>Radio falso que registra las llamadas y puede fallar o emitir cambios del mando.</summary>
internal sealed class RigFalso : IControlRig
{
    public bool Conectado { get; set; } = true;

    public bool FallaFrecuencia { get; set; }

    public List<string> Llamadas { get; } = new();

    public Frecuencia FrecuenciaA { get; set; } = Frecuencia.DesdeMHz(14.074);

    public Frecuencia? FrecuenciaB { get; set; }

    public ModoOperacion Modo { get; set; } = ModoOperacion.FT8;

    public char VfoActivo { get; set; } = 'A';

    public bool Split { get; set; }

    public bool EstaConectado => Conectado;

    public string? ModeloRadio => "Falso";

    public event EventHandler<EstadoRig>? EstadoCambiado;

    public void GirarMando(long hz)
    {
        EstadoCambiado?.Invoke(this, new EstadoRig { Frecuencia = Frecuencia.DesdeHz(hz), VfoActivo = 'A' });
    }

    public Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default) => Task.CompletedTask;

    public Task DesconectarAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
        => Task.FromResult(new EstadoRig { Frecuencia = FrecuenciaA, Modo = Modo, VfoActivo = VfoActivo, SplitActivo = Split, FrecuenciaVfoB = FrecuenciaB });

    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        if (FallaFrecuencia)
        {
            throw new IOException("el radio no responde (prueba)");
        }

        Llamadas.Add("A:" + frecuencia.Hz);
        FrecuenciaA = frecuencia;
        return Task.CompletedTask;
    }

    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default)
    {
        Llamadas.Add($"modo:{modo}/{subModo}@{VfoActivo}");
        Modo = modo;
        return Task.CompletedTask;
    }

    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default) => Task.CompletedTask;

    public Task CambiarPttAsync(bool activar, CancellationToken ct = default)
    {
        Llamadas.Add("ptt:" + activar);
        return Task.CompletedTask;
    }

    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default)
    {
        Llamadas.Add("vfo:" + vfo);
        VfoActivo = vfo;
        return Task.CompletedTask;
    }

    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default)
    {
        Llamadas.Add("split:" + activar);
        Split = activar;
        return Task.CompletedTask;
    }

    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        if (FallaFrecuencia)
        {
            throw new IOException("el radio no responde (prueba)");
        }

        Llamadas.Add("B:" + frecuencia.Hz);
        FrecuenciaB = frecuencia;
        return Task.CompletedTask;
    }

    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) => Task.CompletedTask;

    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public IEnumerable<long> EnviadasA => Llamadas.Where(l => l.StartsWith("A:", StringComparison.Ordinal)).Select(l => long.Parse(l[2..]));

    public IEnumerable<long> EnviadasB => Llamadas.Where(l => l.StartsWith("B:", StringComparison.Ordinal)).Select(l => long.Parse(l[2..]));
}

/// <summary>Rotor falso: registra movimientos y paradas; puede fallar, tardar o no responder.</summary>
internal sealed class RotorControlFalso : IControlRotadorExtendido
{
    public List<ObjetivoRotor> Movimientos { get; } = new();

    public int Paradas { get; private set; }

    public int ParadasConfirmadas { get; private set; }

    public bool FallaMovimiento { get; set; }

    public TimeSpan RetardoParada { get; set; } = TimeSpan.Zero;

    public bool ParadaNoResponde { get; set; }

    public ObjetivoRotor Posicion { get; set; } = new(180.0, 0.0);

    public bool EstaConectado => true;

    public bool SoportaElevacion => true;

    public event EventHandler<PosicionRotador>? PosicionCambiada
    {
        add { }
        remove { }
    }

    public Task ConectarAsync(string host = "localhost", int puerto = 4533, CancellationToken ct = default) => Task.CompletedTask;

    public Task DesconectarAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<PosicionRotador> ObtenerPosicionAsync(CancellationToken ct = default)
        => Task.FromResult(new PosicionRotador(Posicion.Azimut % 360.0, Math.Min(90.0, Posicion.Elevacion)));

    public Task MoverAsync(PosicionRotador posicion, CancellationToken ct = default) => MoverAObjetivoAsync(new ObjetivoRotor(posicion.Azimut, posicion.Elevacion), ct);

    public async Task DetenerAsync(CancellationToken ct = default)
    {
        if (ParadaNoResponde)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        if (RetardoParada > TimeSpan.Zero)
        {
            await Task.Delay(RetardoParada, ct);
        }

        Paradas++;
    }

    public Task EstacionarAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task MoverAObjetivoAsync(ObjetivoRotor objetivo, CancellationToken ct = default)
    {
        if (FallaMovimiento)
        {
            throw new IOException("el rotor no responde (prueba)");
        }

        Movimientos.Add(objetivo);
        Posicion = objetivo;
        return Task.CompletedTask;
    }

    public Task<ObjetivoRotor> ObtenerObjetivoActualAsync(CancellationToken ct = default) => Task.FromResult(Posicion);

    public async Task<bool> DetenerConfirmadoAsync(CancellationToken ct = default)
    {
        await DetenerAsync(ct);
        ParadasConfirmadas++;
        return true;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Conexion de rotor falsa.</summary>
internal sealed class ConexionRotorFalsa : IConexionRotor
{
    public ConexionRotorFalsa(RotorControlFalso? control)
    {
        ControlFalso = control;
    }

    public RotorControlFalso? ControlFalso { get; }

    public EstadoMotorRotor Resultado { get; set; } = EstadoMotorRotor.Activo;

    public int Conexiones { get; private set; }

    public int Desconexiones { get; private set; }

    public EstadoEquipoSeguimiento Estado => Resultado == EstadoMotorRotor.Activo ? EstadoEquipoSeguimiento.Correcto
        : Resultado == EstadoMotorRotor.NoDisponible ? EstadoEquipoSeguimiento.NoDisponible : EstadoEquipoSeguimiento.Fallo;

    public IControlRotadorExtendido? Control => Resultado == EstadoMotorRotor.Activo ? ControlFalso : null;

    public Task<ResultadoMotorRotor> ConectarAsync(PerfilRotor perfil, CancellationToken ct = default)
    {
        Conexiones++;
        return Task.FromResult(new ResultadoMotorRotor(Resultado, Resultado == EstadoMotorRotor.Activo ? "ok" : "rotctld_no_encontrado"));
    }

    public Task DesconectarAsync(CancellationToken ct = default)
    {
        Desconexiones++;
        return Task.CompletedTask;
    }
}

/// <summary>Coordinador de PTT falso: registra las liberaciones.</summary>
internal sealed class CoordinadorPttFalso : ICoordinadorPtt
{
    public TimeSpan LimiteTransmision => TimeSpan.FromSeconds(180);

    public string? Titular => null;

    public bool Transmitiendo { get; set; }

    public List<(string Cliente, bool Forzar)> Liberaciones { get; } = new();

    public TimeSpan Retardo { get; set; } = TimeSpan.Zero;

    public bool NoResponde { get; set; }

    public event EventHandler<LiberacionPtt>? PttLiberado
    {
        add { }
        remove { }
    }

    public void Vincular(IControlRig? control)
    {
    }

    public Task<RespuestaPtt> ActivarAsync(string clienteId, bool exigirLatido = false, CancellationToken ct = default)
        => Task.FromResult(new RespuestaPtt(ResultadoPtt.Hecho, clienteId, "ok"));

    public async Task<RespuestaPtt> LiberarAsync(string clienteId, bool forzar = false, CancellationToken ct = default)
    {
        if (NoResponde)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        if (Retardo > TimeSpan.Zero)
        {
            await Task.Delay(Retardo, ct);
        }

        Liberaciones.Add((clienteId, forzar));
        return new RespuestaPtt(ResultadoPtt.Hecho, null, "liberado");
    }

    public void RegistrarLatido(string clienteId)
    {
    }

    public Task ClienteDesconectadoAsync(string clienteId, CancellationToken ct = default) => Task.CompletedTask;

    public Task LiberarRemotosAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default) => Task.CompletedTask;

    public bool Bloqueado => false;

    public EstadoArranquePtt EstadoArranque => EstadoArranquePtt.Listo;

    public event EventHandler<AvisoPtt>? AvisoEmitido
    {
        add { }
        remove { }
    }

    public void Configurar(ConfiguracionPtt configuracion, MetodoPttPerfil metodo)
    {
    }

    public Task EstablecerBloqueoAsync(bool bloqueado, string origen, CancellationToken ct = default) => Task.CompletedTask;

    public Task LiberarTodoAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default) => Task.CompletedTask;

    public Task DispositivoDesconectadoAsync(string detalle, CancellationToken ct = default) => Task.CompletedTask;

    public void RegistrarArranque(bool correcto, string detalle)
    {
    }

    public void ConfirmarArranque()
    {
    }
}

/// <summary>Contexto de radio falso.</summary>
internal sealed class ContextoRadioFalso : IContextoRadio
{
    public Guid? PerfilActivo { get; set; } = Guid.NewGuid();

    public bool Conectado { get; set; } = true;

    public event EventHandler? Cambiado;

    public void CambiarPerfil()
    {
        PerfilActivo = Guid.NewGuid();
        Cambiado?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Comprobador de hora falso.</summary>
internal sealed class RelojSistemaFalso : IComprobadorRelojSistema
{
    public ResultadoReloj Resultado { get; set; } = new(true, TimeSpan.Zero, "hora.invalid", null);

    public Task<ResultadoReloj> ComprobarAsync(CancellationToken ct = default) => Task.FromResult(Resultado);
}

/// <summary>Entorno completo del seguimiento con todos los dobles.</summary>
internal sealed class EntornoSeguimiento
{
    public static readonly DateTime Inicio = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    public EntornoSeguimiento(bool conRotor = true, bool configurarRotor = true, double azInicial = 200.0, double azFinal = 40.0)
    {
        Reloj = new RelojSeg(Inicio);
        Fuente = new FuenteOrbitalFalsa(Inicio.AddMinutes(10), azInicial, azFinal);
        Rig = new RigFalso();
        Rotor = new RotorControlFalso();
        ConexionRotor = new ConexionRotorFalsa(conRotor ? Rotor : null);
        Coordinador = new CoordinadorPttFalso();
        Contexto = new ContextoRadioFalso();
        Demo = new RegistroModoDemo();
        Registro = new RegistroEnMemoria();
        Ajustes = new AjustesEnMemoria();
        RelojSistema = new RelojSistemaFalso();

        Ajustes.Actual.Rotor.Activado = conRotor;
        Ajustes.Actual.Rotor.ModeloHamlib = 1;
        Ajustes.Actual.Rotor.ReposoAzimut = 180.0;
        Ajustes.Actual.Rotor.ReposoElevacion = 0.0;
        Ajustes.Actual.Rotor.Limites = new LimitesRotor
        {
            Configurado = configurarRotor,
            AzimutMinimo = 0.0,
            AzimutMaximo = 360.0,
            ElevacionMinima = 0.0,
            ElevacionMaxima = 90.0,
            VelocidadMaximaAzimut = 0.0,
            VelocidadMaximaElevacion = 0.0
        };

        TransponderSatelite lineal = new("Lineal V/U", Frecuencia.DesdeMHz(145.965), Frecuencia.DesdeMHz(435.610), ModoOperacion.SSB, true) { AnchoBandaHz = 60000 };
        TransponderSatelite fm = new("FM Voz", Frecuencia.DesdeMHz(145.850), Frecuencia.DesdeMHz(436.795), ModoOperacion.FM, false) { TonoAccesoHz = 67.0 };
        Satelite = new SateliteAmateur(44909, "RS-44", "RS-44", new[] { lineal, fm }, true);
        Mock<IServicioSatelites> catalogo = new();
        catalogo.Setup(c => c.ObtenerSatelitesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[] { Satelite });
        Catalogo = catalogo.Object;

        Mock<IServicioConfiguracion> config = new();
        config.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new ConfiguracionCompleta
        {
            Estacion = new ConfiguracionEstacion { Localizador = SinUbicacion ? string.Empty : "IN80DK" }
        });
        Configuracion = config.Object;
    }

    public bool SinUbicacion { get; set; }

    public RelojSeg Reloj { get; }

    public FuenteOrbitalFalsa Fuente { get; }

    public RigFalso Rig { get; }

    public RotorControlFalso Rotor { get; }

    public ConexionRotorFalsa ConexionRotor { get; }

    public CoordinadorPttFalso Coordinador { get; }

    public ContextoRadioFalso Contexto { get; }

    public RegistroModoDemo Demo { get; }

    public RegistroEnMemoria Registro { get; }

    public AjustesEnMemoria Ajustes { get; }

    public RelojSistemaFalso RelojSistema { get; }

    public SateliteAmateur Satelite { get; }

    public IServicioSatelites Catalogo { get; }

    public IServicioConfiguracion Configuracion { get; }

    public ServicioSeguimientoSatelite Crear(bool conReloj = false, bool bucle = false)
    {
        return new ServicioSeguimientoSatelite(
            Fuente, Catalogo, Configuracion, Ajustes, Registro, Rig, Coordinador, ConexionRotor, Contexto, Demo,
            conReloj ? RelojSistema : null, null, Reloj, null, bucleAutomatico: bucle);
    }

    public DateTime Aos => Fuente.Aos;

    public DateTime Los => Fuente.Los;
}
