using System.Net;
using System.Net.Sockets;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig.Dobles;

/// <summary>
/// Proveedor de salida de Hamlib con respuestas fijas (sin lanzar ningun proceso).
/// </summary>
public sealed class ProveedorSalidaHamlibFalso : IProveedorSalidaHamlib
{
    /// <summary>Si es false, el motor se considera no instalado.</summary>
    public bool EstaDisponible { get; set; } = true;

    /// <summary>Texto que devuelve <c>rigctl -l</c>.</summary>
    public string Listado { get; set; } = CapturasHamlib.ListadoModelos;

    /// <summary>Excepcion que se lanza al listar (si no es null).</summary>
    public Exception? ErrorAlListar { get; set; }

    /// <summary>Version que devuelve el motor.</summary>
    public string? Version { get; set; } = "rigctl Hamlib 4.6.1 2025-01-21";

    /// <summary>Veces que se pidio el listado.</summary>
    public int LlamadasListado { get; private set; }

    /// <summary>Veces que se pidieron capacidades.</summary>
    public int LlamadasCapacidades { get; private set; }

    /// <inheritdoc />
    public bool Disponible => EstaDisponible;

    /// <inheritdoc />
    public Task<string> ListarModelosAsync(CancellationToken ct = default)
    {
        LlamadasListado++;
        if (ErrorAlListar is not null)
        {
            throw ErrorAlListar;
        }

        return Task.FromResult(Listado);
    }

    /// <inheritdoc />
    public Task<string> VolcarCapacidadesAsync(int idHamlib, CancellationToken ct = default)
    {
        LlamadasCapacidades++;
        return Task.FromResult(CapturasHamlib.Capacidades(idHamlib));
    }

    /// <inheritdoc />
    public Task<string?> ObtenerVersionAsync(CancellationToken ct = default) => Task.FromResult(Version);
}

/// <summary>
/// Localizador que devuelve siempre la misma instalacion (o ninguna).
/// </summary>
public sealed class LocalizadorHamlibFalso : ILocalizadorHamlib
{
    private readonly InstalacionHamlib? _instalacion;

    /// <summary>Crea el localizador.</summary>
    /// <param name="instalado">True para simular una instalacion encontrada.</param>
    public LocalizadorHamlibFalso(bool instalado)
    {
        _instalacion = instalado ? new InstalacionHamlib("C:\\falso\\rigctld.exe", "C:\\falso\\rigctl.exe", "doble de prueba") : null;
    }

    /// <inheritdoc />
    public InstalacionHamlib? Localizar() => _instalacion;
}

/// <summary>
/// Proceso de motor simulado: si "arranca", abre un puerto TCP de loopback (el de la opcion -t) como haria rigctld.
/// </summary>
public sealed class ProcesoMotorFalso : IProcesoMotor
{
    private readonly TaskCompletionSource _salida = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TcpListener? _escucha;
    private readonly List<string> _lineas = new();

    /// <summary>Argumentos con los que se lanzo.</summary>
    public IReadOnlyList<string> Argumentos { get; }

    /// <summary>Puerto TCP en el que escucha (0 si no arranco).</summary>
    public int Puerto { get; }

    /// <summary>True si se pidio matarlo.</summary>
    public bool FueMatado { get; private set; }

    /// <summary>Crea el proceso simulado.</summary>
    /// <param name="argumentos">Argumentos.</param>
    /// <param name="arranca">True para escuchar en el puerto; false para terminar de inmediato.</param>
    /// <param name="textoSalida">Linea que "escribe" el proceso al fallar.</param>
    /// <param name="lineaAlArrancar">Linea que escribe un proceso que SI arranca (para simular un motor que escucha pero no pudo abrir el radio).</param>
    public ProcesoMotorFalso(IReadOnlyList<string> argumentos, bool arranca, string? textoSalida = null, string? lineaAlArrancar = null)
    {
        Argumentos = argumentos;
        int indice = argumentos.ToList().IndexOf("-t");
        Puerto = indice >= 0 ? int.Parse(argumentos[indice + 1]) : 0;

        if (arranca && Puerto > 0)
        {
            _escucha = new TcpListener(IPAddress.Loopback, Puerto);
            _escucha.Start();
            if (!string.IsNullOrWhiteSpace(lineaAlArrancar))
            {
                _lineas.Add(lineaAlArrancar);
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(textoSalida))
            {
                _lineas.Add(textoSalida);
            }

            _salida.TrySetResult();
        }
    }

    /// <inheritdoc />
    public int Id => 0;

    /// <inheritdoc />
    public bool HaSalido => _salida.Task.IsCompleted;

    /// <inheritdoc />
    public IReadOnlyList<string> UltimasLineas => _lineas;

    /// <summary>Simula que el proceso termina por su cuenta (cae).</summary>
    public void Caer()
    {
        _escucha?.Stop();
        _escucha = null;
        _salida.TrySetResult();
    }

    /// <inheritdoc />
    public Task EsperarSalidaAsync(CancellationToken ct) => _salida.Task.WaitAsync(ct);

    /// <inheritdoc />
    public void Matar()
    {
        FueMatado = true;
        Caer();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Caer();
    }
}

/// <summary>
/// Fabrica de procesos simulados: el comportamiento de cada arranque lo decide una funcion segun el numero de intento.
/// </summary>
public sealed class FabricaProcesoFalsa : IFabricaProcesoMotor
{
    private readonly Func<int, bool> _arranca;
    private readonly string? _textoFallo;

    /// <summary>Linea que escriben los procesos que arrancan (por defecto ninguna).</summary>
    public string? LineaAlArrancar { get; set; }

    /// <summary>Procesos creados, en orden.</summary>
    public List<ProcesoMotorFalso> Procesos { get; } = new();

    /// <summary>Rutas de ejecutable con las que se lanzo.</summary>
    public List<string> Rutas { get; } = new();

    /// <summary>Crea la fabrica.</summary>
    /// <param name="arranca">Recibe el numero de intento (1, 2...) y dice si ese proceso arranca.</param>
    /// <param name="textoFallo">Texto que escribe un proceso que falla.</param>
    public FabricaProcesoFalsa(Func<int, bool> arranca, string? textoFallo = null)
    {
        _arranca = arranca;
        _textoFallo = textoFallo;
    }

    /// <inheritdoc />
    public IProcesoMotor Iniciar(string rutaEjecutable, IReadOnlyList<string> argumentos)
    {
        Rutas.Add(rutaEjecutable);
        ProcesoMotorFalso proceso = new(argumentos, _arranca(Procesos.Count + 1), _textoFallo, LineaAlArrancar);
        Procesos.Add(proceso);
        return proceso;
    }
}
