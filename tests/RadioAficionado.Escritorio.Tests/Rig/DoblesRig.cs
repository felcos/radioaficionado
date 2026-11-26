using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Escritorio.Rig;

namespace RadioAficionado.Escritorio.Tests.Rig;

/// <summary>Conexion con el hub de prueba: anota las llamadas y responde con manejadores configurables.</summary>
public sealed class ConexionHubFalsa : IConexionHubRig
{
    private readonly Dictionary<string, Func<object?[], object?>> _manejadores = new(StringComparer.Ordinal);

    /// <summary>Llamadas recibidas: metodo y argumentos.</summary>
    public List<(string Metodo, object?[] Argumentos)> Llamadas { get; } = new();

    /// <summary>Si no es null, <see cref="IniciarAsync"/> lanza esta excepcion.</summary>
    public Exception? FalloAlIniciar { get; set; }

    /// <summary>Veces que se inicio la conexion.</summary>
    public int Inicios { get; private set; }

    /// <summary>True si se libero.</summary>
    public bool Liberada { get; private set; }

    /// <inheritdoc />
    public bool Conectada { get; set; }

    /// <inheritdoc />
    public event Action<EstadoRigServicioDto>? EstadoRecibido;

    /// <inheritdoc />
    public event Action<bool, string>? RadioCambiado;

    /// <inheritdoc />
    public event Action<bool>? HubCambiado;

    /// <summary>Configura la respuesta de un metodo (puede lanzar).</summary>
    /// <param name="metodo">Nombre del metodo del hub.</param>
    /// <param name="manejador">Funcion que recibe los argumentos y devuelve el resultado.</param>
    public void Responder(string metodo, Func<object?[], object?> manejador) => _manejadores[metodo] = manejador;

    /// <summary>Simula que llega un estado del radio.</summary>
    /// <param name="dto">Estado.</param>
    public void EmitirEstado(EstadoRigServicioDto dto) => EstadoRecibido?.Invoke(dto);

    /// <summary>Simula que el Servicio informa de un cambio de conexion del radio.</summary>
    /// <param name="conectado">Estado.</param>
    /// <param name="detalle">Detalle.</param>
    public void EmitirRadio(bool conectado, string detalle) => RadioCambiado?.Invoke(conectado, detalle);

    /// <summary>Simula que se pierde o recupera la conexion con el hub.</summary>
    /// <param name="establecida">True si se recupera.</param>
    public void EmitirHub(bool establecida) => HubCambiado?.Invoke(establecida);

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default)
    {
        Inicios++;
        if (FalloAlIniciar is not null)
        {
            throw FalloAlIniciar;
        }

        Conectada = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default)
    {
        Conectada = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task InvocarAsync(string metodo, object?[] argumentos, CancellationToken ct = default)
    {
        Ejecutar(metodo, argumentos);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<T> InvocarAsync<T>(string metodo, object?[] argumentos, CancellationToken ct = default)
    {
        object? resultado = Ejecutar(metodo, argumentos);
        return Task.FromResult((T)resultado!);
    }

    private object? Ejecutar(string metodo, object?[] argumentos)
    {
        Llamadas.Add((metodo, argumentos));
        return _manejadores.TryGetValue(metodo, out Func<object?[], object?>? manejador) ? manejador(argumentos) : null;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Liberada = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Localizador de prueba con resultado fijo.</summary>
public sealed class LocalizadorFalso : ILocalizadorServicioLocal
{
    /// <summary>Resultado que devuelve.</summary>
    public ResultadoLocalizacionServicio Resultado { get; set; } = new(true, false, "servicio_ok", "ok");

    /// <summary>Veces que se llamo.</summary>
    public int Llamadas { get; private set; }

    /// <inheritdoc />
    public OpcionesServicioLocal Opciones { get; } = new("http://localhost:5200", null, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(10));

    /// <inheritdoc />
    public Task<ResultadoLocalizacionServicio> AsegurarAsync(CancellationToken ct = default)
    {
        Llamadas++;
        return Task.FromResult(Resultado);
    }
}

/// <summary>Perfiles de prueba.</summary>
public static class PerfilesDePrueba
{
    /// <summary>Perfil aprobado de un FT-891.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Perfil.</returns>
    public static PerfilRadio Aprobado(string nombre = "HF") => new()
    {
        Nombre = nombre,
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        Estado = EstadoAprobacionPerfil.Aprobado
    };

    /// <summary>Perfil pendiente de aprobacion.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Perfil.</returns>
    public static PerfilRadio Pendiente(string nombre = "Desde la web") => Aprobado(nombre) with { Estado = EstadoAprobacionPerfil.Pendiente };
}
