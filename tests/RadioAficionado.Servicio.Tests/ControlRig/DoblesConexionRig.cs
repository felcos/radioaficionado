using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig.Conexion;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>Gestor de motor de prueba: no lanza ningun proceso.</summary>
public sealed class GestorMotorFalso : IGestorMotorRig
{
    private readonly Action<string> _registro;

    /// <summary>Resultado que devuelve el arranque.</summary>
    public ResultadoArranqueMotor Resultado { get; set; } = ResultadoArranqueMotor.Correcto(4600);

    /// <summary>Perfiles con los que se arranco.</summary>
    public List<PerfilRadio> Arrancados { get; } = new();

    /// <summary>Numero de paradas.</summary>
    public int Paradas { get; private set; }

    /// <inheritdoc />
    public EstadoMotorRig Estado { get; private set; } = EstadoMotorRig.Detenido;

    /// <inheritdoc />
    public int? PuertoTcp { get; private set; }

    /// <inheritdoc />
    public string? UltimoError { get; set; }

    /// <inheritdoc />
    public event EventHandler<EstadoMotorRig>? EstadoCambiado;

    /// <inheritdoc />
    public event EventHandler<int>? MotorReiniciado;

    /// <summary>Crea el doble.</summary>
    /// <param name="registro">Funcion que anota los eventos (orden entre dobles).</param>
    public GestorMotorFalso(Action<string>? registro = null)
    {
        _registro = registro ?? (_ => { });
    }

    /// <inheritdoc />
    public Task<ResultadoArranqueMotor> IniciarAsync(PerfilRadio perfil, CancellationToken ct = default)
    {
        _registro("motor:iniciar:" + perfil.Nombre);
        Arrancados.Add(perfil);

        if (Resultado.Exito)
        {
            Estado = EstadoMotorRig.Funcionando;
            PuertoTcp = Resultado.Puerto;
        }
        else
        {
            UltimoError = Resultado.Motivo;
            Estado = EstadoMotorRig.Detenido;
        }

        return Task.FromResult(Resultado);
    }

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default)
    {
        _registro("motor:detener");
        Paradas++;
        Estado = EstadoMotorRig.Detenido;
        PuertoTcp = null;
        return Task.CompletedTask;
    }

    /// <summary>Simula que el motor se reinicio solo en otro puerto.</summary>
    /// <param name="puerto">Nuevo puerto.</param>
    public void SimularReinicio(int puerto)
    {
        PuertoTcp = puerto;
        MotorReiniciado?.Invoke(this, puerto);
    }

    /// <summary>Simula que el motor fallo repetidamente.</summary>
    /// <param name="error">Motivo.</param>
    public void SimularNoDisponible(string error)
    {
        UltimoError = error;
        Estado = EstadoMotorRig.NoDisponible;
        EstadoCambiado?.Invoke(this, EstadoMotorRig.NoDisponible);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Fabrica de clientes de prueba: crea <see cref="ControlRigFalso"/>.</summary>
public sealed class FabricaClientesRigFalsa : IFabricaClientesRig
{
    private readonly Action<string> _registro;

    /// <summary>Clientes creados: tipo ("rigctld" o "nativo"), perfil y control.</summary>
    public List<(string Tipo, PerfilRadio Perfil, ControlRigFalso Control)> Creados { get; } = new();

    /// <summary>Si es false, ningun perfil se puede controlar con el CAT nativo.</summary>
    public bool NativoPosible { get; set; } = true;

    /// <summary>Gancho para preparar cada control (por ejemplo, inyectar fallos).</summary>
    public Action<string, ControlRigFalso>? Preparar { get; set; }

    /// <summary>Crea el doble.</summary>
    /// <param name="registro">Funcion que anota los eventos (orden entre dobles).</param>
    public FabricaClientesRigFalsa(Action<string>? registro = null)
    {
        _registro = registro ?? (_ => { });
    }

    /// <inheritdoc />
    public IControlRig CrearRigctld(PerfilRadio perfil) => Crear("rigctld", perfil);

    /// <inheritdoc />
    public IControlRig CrearCatNativo(PerfilRadio perfil) => Crear("nativo", perfil);

    /// <inheritdoc />
    public bool PuedeUsarCatNativo(PerfilRadio perfil) => NativoPosible && !string.IsNullOrWhiteSpace(perfil.ModeloNativo);

    private ControlRigFalso Crear(string tipo, PerfilRadio perfil)
    {
        string nombre = perfil.Nombre;
        ControlRigFalso control = new() { Registro = llamada => _registro($"{tipo}:{nombre}:{llamada}") };
        Preparar?.Invoke(tipo, control);
        Creados.Add((tipo, perfil, control));
        _registro($"fabrica:crear:{tipo}:{nombre}");
        return control;
    }
}

/// <summary>Catalogo de prueba con unos pocos modelos y sus capacidades.</summary>
public sealed class CatalogoRadiosFalso : ICatalogoRadios
{
    /// <summary>Catalogo que devuelve.</summary>
    public CatalogoRadios Catalogo { get; set; } = new(
        new List<ModeloCatalogo>
        {
            new(1, "Hamlib", "Dummy", EstabilidadModelo.Estable),
            new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable, ModeloNativo: "YaesuFt891"),
            new(3073, "Icom", "IC-7300", EstabilidadModelo.Estable, ModeloNativo: "IcomIc7300"),
            new(2041, "Kenwood", "TS-890S", EstabilidadModelo.Beta),
            new(0, "Icom", "IC-7400", EstabilidadModelo.Desconocida, ModeloNativo: "IcomIc7400")
        },
        OrigenCatalogo.Motor, "Hamlib 4.6.1 (doble)", null);

    /// <inheritdoc />
    public Task<CatalogoRadios> ObtenerAsync(bool forzarActualizacion = false, CancellationToken ct = default) => Task.FromResult(Catalogo);

    /// <inheritdoc />
    public Task<CapacidadesModelo?> ObtenerCapacidadesAsync(int idHamlib, CancellationToken ct = default)
    {
        CapacidadesModelo? caps = idHamlib switch
        {
            1036 => new CapacidadesModelo(1036, "FT-891", "Yaesu", EstabilidadModelo.Estable, TipoPuertoModelo.Serie, 4800, 38400, 8, ParidadSerie.Ninguna, 2, ControlFlujoSerie.Hardware, true, true, true, true),
            3073 => new CapacidadesModelo(3073, "IC-7300", "Icom", EstabilidadModelo.Estable, TipoPuertoModelo.Serie, 4800, 115200, 8, ParidadSerie.Ninguna, 1, ControlFlujoSerie.Ninguno, true, true, true, true),
            _ => null
        };
        return Task.FromResult(caps);
    }
}

/// <summary>Enumerador de puertos de prueba.</summary>
public sealed class EnumeradorPuertosFalso : IEnumeradorPuertos
{
    /// <summary>Puertos que devuelve.</summary>
    public List<PuertoDisponible> Puertos { get; } = new()
    {
        new PuertoDisponible("COM3", "Silicon Labs CP210x", "Silicon Laboratories", "10C4:EA60"),
        new PuertoDisponible("COM4", string.Empty, string.Empty, string.Empty)
    };

    /// <inheritdoc />
    public Task<IReadOnlyList<PuertoDisponible>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PuertoDisponible>>(Puertos.ToList());
}

/// <summary>Comprobador de puerto de prueba: por defecto todos libres.</summary>
public sealed class ComprobadorPuertoFalso : IComprobadorPuertoSerie
{
    /// <summary>Puertos ocupados y su motivo.</summary>
    public Dictionary<string, string> Ocupados { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Comprobaciones realizadas.</summary>
    public List<string> Comprobados { get; } = new();

    /// <inheritdoc />
    public string? ComprobarLibre(string puerto)
    {
        Comprobados.Add(puerto);
        return Ocupados.TryGetValue(puerto, out string? motivo) ? motivo : null;
    }
}

/// <summary>Conjunto de piezas para construir un <see cref="ServicioConexionRig"/> con dobles y un repositorio en una carpeta temporal.</summary>
public sealed class EntornoConexionRig : IAsyncDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-conexion-" + Guid.NewGuid().ToString("N"));

    /// <summary>Anotaciones ordenadas de todos los dobles.</summary>
    public List<string> Bitacora { get; } = new();

    /// <summary>Gestor de motor de prueba.</summary>
    public GestorMotorFalso Motor { get; }

    /// <summary>Fabrica de clientes de prueba.</summary>
    public FabricaClientesRigFalsa Fabrica { get; }

    /// <summary>Catalogo de prueba.</summary>
    public CatalogoRadiosFalso Catalogo { get; } = new();

    /// <summary>Enumerador de puertos de prueba.</summary>
    public EnumeradorPuertosFalso Puertos { get; } = new();

    /// <summary>Comprobador de puerto de prueba.</summary>
    public ComprobadorPuertoFalso Comprobador { get; } = new();

    /// <summary>Repositorio real en archivo temporal.</summary>
    public RepositorioPerfilesRadioJson Repositorio { get; }

    /// <summary>Servicio bajo prueba.</summary>
    public ServicioConexionRig Servicio { get; }

    /// <summary>Crea el entorno.</summary>
    /// <param name="coordinador">Arbitro de PTT (null para el comportamiento anterior sin arbitro).</param>
    /// <param name="fabricaPtt">Fabrica de controladores de hardware propio (tarjeta o pin); null si el entorno no los admite.</param>
    public EntornoConexionRig(ICoordinadorPtt? coordinador = null, IFabricaControladoresPtt? fabricaPtt = null)
    {
        Motor = new GestorMotorFalso(Anotar);
        Fabrica = new FabricaClientesRigFalsa(Anotar);
        Repositorio = new RepositorioPerfilesRadioJson(Path.Combine(_carpeta, "perfiles-radio.json"));
        Servicio = new ServicioConexionRig(
            new GestorPerfilesRadio(Repositorio),
            Repositorio,
            Catalogo,
            Motor,
            Fabrica,
            Puertos,
            Comprobador,
            new RegistroDiagnosticoCat(),
            logger: null,
            tiempoVerificacion: TimeSpan.FromMilliseconds(400),
            coordinador: coordinador,
            fabricaPtt: fabricaPtt);
    }

    /// <summary>Anota un evento en la bitacora compartida.</summary>
    /// <param name="evento">Texto del evento.</param>
    public void Anotar(string evento)
    {
        lock (Bitacora)
        {
            Bitacora.Add(evento);
        }
    }

    /// <summary>Perfil Hamlib valido de un FT-891 en COM3.</summary>
    /// <param name="nombre">Nombre del perfil.</param>
    /// <returns>Perfil.</returns>
    public static PerfilRadio PerfilHamlib(string nombre = "HF") => new()
    {
        Nombre = nombre,
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        ModeloNativo = "YaesuFt891",
        Puerto = "COM3",
        Baudios = 38400,
        BitsDeParada = 2
    };

    /// <summary>Perfil de CAT nativo valido (control directo).</summary>
    /// <param name="nombre">Nombre del perfil.</param>
    /// <returns>Perfil.</returns>
    public static PerfilRadio PerfilNativo(string nombre = "Respaldo") => new()
    {
        Nombre = nombre,
        Fabricante = "Icom",
        NombreModelo = "IC-7300",
        ModeloNativo = "IcomIc7300",
        TipoConexion = TipoConexionPerfil.CatNativo,
        Puerto = "COM4",
        Baudios = 19200
    };

    /// <summary>Guarda un perfil directamente en el repositorio.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>El perfil guardado.</returns>
    public async Task<PerfilRadio> GuardarAsync(PerfilRadio perfil)
    {
        await Repositorio.GuardarAsync(perfil);
        return perfil;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Servicio.DisposeAsync();
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }
}
