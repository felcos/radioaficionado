using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Rig.Hamlib;
using RadioAficionado.Nativo.Rig.Puertos;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Pruebas;

namespace RadioAficionado.PruebasHardware.Entorno;

/// <summary>Estado de un elemento del entorno.</summary>
public enum EstadoElemento
{
    /// <summary>Presente y utilizable.</summary>
    Presente = 0,

    /// <summary>Ausente: se indica como instalarlo.</summary>
    Ausente = 1,

    /// <summary>No se puede comprobar en este equipo: no se da por bueno.</summary>
    NoVerificable = 2,

    /// <summary>Simulado: nunca cuenta como presente.</summary>
    Simulado = 3
}

/// <summary>Un elemento del entorno comprobado.</summary>
/// <param name="Id">Identificador (HW-ENT-01...) o INFO-nn para datos sin prueba.</param>
/// <param name="Nombre">Nombre legible.</param>
/// <param name="Estado">Estado.</param>
/// <param name="Detalle">Que se encontro.</param>
/// <param name="ComoInstalar">Para que sirve y como instalarlo en este sistema (si falta o no se pudo verificar).</param>
public sealed record ElementoEntorno(string Id, string Nombre, EstadoElemento Estado, string Detalle, string? ComoInstalar);

/// <summary>Verificador del entorno de pruebas (semaforo con instrucciones).</summary>
public interface IVerificadorEntorno
{
    /// <summary>Comprueba el entorno (en menos de 10 s).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Elementos comprobados.</returns>
    Task<IReadOnlyList<ElementoEntorno>> VerificarAsync(CancellationToken ct);
}

/// <summary>Lo que el verificador sabe mirar en el equipo (se sustituye en las pruebas).</summary>
public interface ISondasEntorno
{
    /// <summary>Hamlib encontrado o null.</summary>
    /// <returns>Instalacion o null.</returns>
    InstalacionHamlib? Hamlib();

    /// <summary>Puertos serie detectados.</summary>
    /// <returns>Etiquetas de los puertos.</returns>
    IReadOnlyList<string> PuertosSerie();

    /// <summary>True si la libreria SoapySDR se puede cargar.</summary>
    /// <returns>True si esta.</returns>
    bool SoapyDisponible();

    /// <summary>Receptores SDR detectados.</summary>
    /// <returns>Nombres.</returns>
    IReadOnlyList<string> DispositivosSdr();

    /// <summary>Ruta de adb o null.</summary>
    /// <returns>Ruta.</returns>
    string? RutaAdb();

    /// <summary>Ruta del emulador de Android o null.</summary>
    /// <returns>Ruta.</returns>
    string? RutaEmulador();

    /// <summary>True si la virtualizacion esta activa, false si no, null si no se puede saber.</summary>
    /// <returns>Estado o null.</returns>
    bool? Virtualizacion();
}

/// <summary>Busca ejecutables en el PATH y en carpetas conocidas.</summary>
public static class BuscadorEjecutables
{
    /// <summary>Busca un ejecutable.</summary>
    /// <param name="nombre">Nombre sin extension.</param>
    /// <param name="leerEntorno">Lector de variables de entorno.</param>
    /// <param name="existe">Comprobador de existencia de archivos.</param>
    /// <param name="windows">True si el sistema es Windows (extensiones .exe, .cmd, .bat).</param>
    /// <param name="carpetasExtra">Carpetas adicionales donde buscar.</param>
    /// <returns>Ruta completa o null.</returns>
    public static string? Buscar(string nombre, Func<string, string?> leerEntorno, Func<string, bool> existe, bool windows, IEnumerable<string>? carpetasExtra = null)
    {
        string[] extensiones = windows ? new[] { ".exe", ".cmd", ".bat", string.Empty } : new[] { string.Empty };
        List<string> carpetas = new();
        if (carpetasExtra is not null)
        {
            carpetas.AddRange(carpetasExtra);
        }

        string? path = leerEntorno("PATH");
        if (!string.IsNullOrWhiteSpace(path))
        {
            carpetas.AddRange(path.Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        foreach (string carpeta in carpetas)
        {
            foreach (string extension in extensiones)
            {
                string ruta = Path.Combine(carpeta, nombre + extension);
                if (existe(ruta))
                {
                    return ruta;
                }
            }
        }

        return null;
    }
}

/// <summary>Sondas reales del equipo: Hamlib, puertos, SoapySDR, Android SDK y virtualizacion.</summary>
public sealed class SondasEntornoSistema : ISondasEntorno
{
    private readonly Func<string, string?> _leerEntorno;

    /// <summary>Crea las sondas.</summary>
    /// <param name="leerEntorno">Lector de variables de entorno (por defecto el del sistema).</param>
    public SondasEntornoSistema(Func<string, string?>? leerEntorno = null)
    {
        _leerEntorno = leerEntorno ?? (n => Environment.GetEnvironmentVariable(n));
    }

    /// <inheritdoc />
    public InstalacionHamlib? Hamlib() => new LocalizadorHamlib().Localizar();

    /// <inheritdoc />
    public IReadOnlyList<string> PuertosSerie()
    {
        try
        {
            return new EnumeradorPuertosSistema().Listar().Select(p => p.Etiqueta).ToList();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    /// <inheritdoc />
    public bool SoapyDisponible() => SoapySdrNativo.EstaDisponible();

    /// <inheritdoc />
    public IReadOnlyList<string> DispositivosSdr()
    {
        try
        {
            using ReceptorSoapySdr receptor = new(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ReceptorSoapySdr>.Instance,
                new ConfiguracionSdr(100_000_000, 2_400_000, 200_000, 20));
            return receptor.ObtenerDispositivosDisponibles().Select(d => d.Nombre).ToList();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    /// <inheritdoc />
    public string? RutaAdb() => BuscarAndroid("platform-tools", "adb");

    /// <inheritdoc />
    public string? RutaEmulador() => BuscarAndroid("emulator", "emulator");

    /// <inheritdoc />
    public bool? Virtualizacion()
    {
        if (OperatingSystem.IsLinux())
        {
            return File.Exists("/dev/kvm");
        }

        return null;
    }

    private string? BuscarAndroid(string subcarpeta, string ejecutable)
    {
        List<string> carpetas = new();
        foreach (string variable in new[] { "ANDROID_HOME", "ANDROID_SDK_ROOT" })
        {
            string? valor = _leerEntorno(variable);
            if (!string.IsNullOrWhiteSpace(valor))
            {
                carpetas.Add(Path.Combine(valor, subcarpeta));
            }
        }

        string inicio = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string? local = _leerEntorno("LOCALAPPDATA");
            if (!string.IsNullOrWhiteSpace(local))
            {
                carpetas.Add(Path.Combine(local, "Android", "Sdk", subcarpeta));
            }

            carpetas.Add(Path.Combine(@"C:\Program Files (x86)\Android\android-sdk", subcarpeta));
        }
        else if (OperatingSystem.IsMacOS())
        {
            carpetas.Add(Path.Combine(inicio, "Library", "Android", "sdk", subcarpeta));
        }
        else
        {
            carpetas.Add(Path.Combine(inicio, "Android", "Sdk", subcarpeta));
        }

        return BuscadorEjecutables.Buscar(ejecutable, _leerEntorno, File.Exists, OperatingSystem.IsWindows(), carpetas);
    }
}

/// <summary>
/// Verificador real del entorno: comprueba cada elemento en paralelo con un tope de 10 s y, para cada uno que falta o no se puede
/// verificar, explica que es, para que sirve y como instalarlo en el sistema actual.
/// </summary>
public sealed class VerificadorEntorno : IVerificadorEntorno
{
    /// <summary>Tiempo maximo de la verificacion completa.</summary>
    public static readonly TimeSpan TiempoMaximo = TimeSpan.FromSeconds(10);

    private readonly ISondasEntorno _sondas;
    private readonly Traductor _traductor;
    private readonly string _familia;
    private readonly TimeSpan _tiempoMaximo;

    /// <summary>Crea el verificador.</summary>
    /// <param name="sondas">Sondas del equipo.</param>
    /// <param name="traductor">Traductor.</param>
    /// <param name="familia">windows, linux o macos (null = el sistema actual).</param>
    /// <param name="tiempoMaximo">Tope de tiempo (10 s por defecto).</param>
    public VerificadorEntorno(ISondasEntorno sondas, Traductor traductor, string? familia = null, TimeSpan? tiempoMaximo = null)
    {
        _sondas = sondas ?? throw new ArgumentNullException(nameof(sondas));
        _traductor = traductor ?? throw new ArgumentNullException(nameof(traductor));
        _familia = familia ?? InfoSistema.Familia();
        _tiempoMaximo = tiempoMaximo ?? TiempoMaximo;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ElementoEntorno>> VerificarAsync(CancellationToken ct)
    {
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(_tiempoMaximo);

        Task<ElementoEntorno>[] tareas =
        {
            Sonda("HW-ENT-01", "Hamlib", ElementoHamlib, limite.Token),
            Sonda("HW-ENT-02", "serie", ElementoPuertos, limite.Token),
            Sonda("HW-ENT-03", "sdr", ElementoSdr, limite.Token),
            Sonda("HW-ENT-04", "adb", ElementoAndroid, limite.Token),
            Sonda("HW-ENT-05", "virt", ElementoVirtualizacion, limite.Token)
        };

        ElementoEntorno[] resultado = await Task.WhenAll(tareas).ConfigureAwait(false);
        List<ElementoEntorno> lista = new()
        {
            new ElementoEntorno("INFO-01", "ra-pruebas", EstadoElemento.Presente, InfoSistema.VersionApp(), null),
            new ElementoEntorno("INFO-02", "Sistema", EstadoElemento.Presente, InfoSistema.Sistema(), null)
        };
        lista.AddRange(resultado);
        return lista;
    }

    private async Task<ElementoEntorno> Sonda(string id, string clave, Func<ElementoEntorno> comprobar, CancellationToken ct)
    {
        Task<ElementoEntorno> trabajo = Task.Run(comprobar, CancellationToken.None);
        Task espera = Task.Delay(Timeout.Infinite, ct);
        Task terminada = await Task.WhenAny(trabajo, espera).ConfigureAwait(false);
        if (terminada == trabajo)
        {
            try
            {
                return await trabajo.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return Crear(id, clave, EstadoElemento.NoVerificable, ex.Message);
            }
        }

        return Crear(id, clave, EstadoElemento.NoVerificable, _traductor.T("ent.tiempo_agotado"));
    }

    private ElementoEntorno Crear(string id, string clave, EstadoElemento estado, string detalle)
    {
        string nombre = _traductor.T("ent.nombre." + clave);
        string? instalar = estado is EstadoElemento.Ausente or EstadoElemento.NoVerificable
            ? _traductor.T("inst." + clave + "." + _familia)
            : null;
        return new ElementoEntorno(id, nombre, estado, detalle, instalar);
    }

    private ElementoEntorno ElementoHamlib()
    {
        InstalacionHamlib? h = _sondas.Hamlib();
        return h is null
            ? Crear("HW-ENT-01", "Hamlib", EstadoElemento.Ausente, _traductor.T("ent.no_encontrado"))
            : Crear("HW-ENT-01", "Hamlib", EstadoElemento.Presente, _traductor.T("ent.hamlib_ok", Path.GetFileName(h.RutaRigctld), h.Origen));
    }

    private ElementoEntorno ElementoPuertos()
    {
        IReadOnlyList<string> p = _sondas.PuertosSerie();
        return p.Count == 0
            ? Crear("HW-ENT-02", "serie", EstadoElemento.Ausente, _traductor.T("ent.sin_puertos"))
            : Crear("HW-ENT-02", "serie", EstadoElemento.Presente, _traductor.T("ent.puertos_ok", p.Count, string.Join(", ", p.Take(5))));
    }

    private ElementoEntorno ElementoSdr()
    {
        if (!_sondas.SoapyDisponible())
        {
            return Crear("HW-ENT-03", "sdr", EstadoElemento.Ausente, _traductor.T("ent.soapy_ausente"));
        }

        IReadOnlyList<string> d = _sondas.DispositivosSdr();
        return d.Count == 0
            ? Crear("HW-ENT-03", "sdr", EstadoElemento.Ausente, _traductor.T("ent.soapy_sin_dispositivos"))
            : Crear("HW-ENT-03", "sdr", EstadoElemento.Presente, _traductor.T("ent.sdr_ok", d.Count, string.Join(", ", d)));
    }

    private ElementoEntorno ElementoAndroid()
    {
        string? adb = _sondas.RutaAdb();
        string? emulador = _sondas.RutaEmulador();
        if (adb is null)
        {
            return Crear("HW-ENT-04", "adb", EstadoElemento.Ausente, _traductor.T("ent.adb_ausente"));
        }

        return emulador is null
            ? Crear("HW-ENT-04", "adb", EstadoElemento.Ausente, _traductor.T("ent.emulador_ausente"))
            : Crear("HW-ENT-04", "adb", EstadoElemento.Presente, _traductor.T("ent.android_ok"));
    }

    private ElementoEntorno ElementoVirtualizacion()
    {
        bool? v = _sondas.Virtualizacion();
        return v switch
        {
            true => Crear("HW-ENT-05", "virt", EstadoElemento.Presente, _traductor.T("ent.virt_ok")),
            false => Crear("HW-ENT-05", "virt", EstadoElemento.Ausente, _traductor.T("ent.virt_no")),
            _ => Crear("HW-ENT-05", "virt", EstadoElemento.NoVerificable, _traductor.T("ent.virt_nv"))
        };
    }
}

/// <summary>Verificador simulado: todo aparece como "simulado" y nada cuenta como presente.</summary>
public sealed class VerificadorEntornoSimulado : IVerificadorEntorno
{
    private readonly Traductor _traductor;

    /// <summary>Crea el verificador simulado.</summary>
    /// <param name="traductor">Traductor.</param>
    public VerificadorEntornoSimulado(Traductor traductor)
    {
        _traductor = traductor;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ElementoEntorno>> VerificarAsync(CancellationToken ct)
    {
        string detalle = _traductor.T("ent.simulado");
        IReadOnlyList<ElementoEntorno> lista = new List<ElementoEntorno>
        {
            new("INFO-01", "ra-pruebas", EstadoElemento.Presente, InfoSistema.VersionApp(), null),
            new("INFO-02", "Sistema", EstadoElemento.Presente, InfoSistema.Sistema(), null),
            new("HW-ENT-01", _traductor.T("ent.nombre.Hamlib"), EstadoElemento.Simulado, detalle, null),
            new("HW-ENT-02", _traductor.T("ent.nombre.serie"), EstadoElemento.Simulado, detalle, null),
            new("HW-ENT-03", _traductor.T("ent.nombre.sdr"), EstadoElemento.Simulado, detalle, null),
            new("HW-ENT-04", _traductor.T("ent.nombre.adb"), EstadoElemento.Simulado, detalle, null),
            new("HW-ENT-05", _traductor.T("ent.nombre.virt"), EstadoElemento.Simulado, detalle, null)
        };
        return Task.FromResult(lista);
    }
}
