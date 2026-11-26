using System.Collections.Concurrent;
using System.Globalization;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>Plan de recepcion preparado: parametros y linea de argumentos, todavia sin lanzar nada.</summary>
/// <param name="Satelite">Nombre del satelite.</param>
/// <param name="PerfilId">Perfil (APT, LRPT, HRPT).</param>
/// <param name="Pipeline">Cadena de proceso de SatDump.</param>
/// <param name="FrecuenciaHz">Frecuencia de recepcion.</param>
/// <param name="TasaMuestreoHz">Tasa de muestreo del SDR.</param>
/// <param name="GananciaDb">Ganancia del SDR.</param>
/// <param name="DuracionSegundos">Duracion de la recepcion.</param>
/// <param name="CarpetaSalida">Carpeta donde SatDump deja los productos.</param>
/// <param name="Argumentos">Lista de argumentos para el ejecutable (sin shell).</param>
public sealed record PlanRecepcion(string Satelite, string PerfilId, string Pipeline, long FrecuenciaHz, long TasaMuestreoHz, int GananciaDb,
    int DuracionSegundos, string CarpetaSalida, IReadOnlyList<string> Argumentos);

/// <summary>Estado de una recepcion lanzada.</summary>
public enum EstadoRecepcion
{
    /// <summary>En curso.</summary>
    EnCurso,

    /// <summary>Termino bien.</summary>
    Terminada,

    /// <summary>Termino con error o por tiempo.</summary>
    Error,

    /// <summary>La cancelo el usuario.</summary>
    Cancelada,
}

/// <summary>Sesion de recepcion con su salida y las imagenes que genero.</summary>
public sealed class SesionRecepcion
{
    /// <summary>Identificador.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Plan lanzado.</summary>
    public PlanRecepcion Plan { get; init; } = null!;

    /// <summary>Estado actual.</summary>
    public EstadoRecepcion Estado { get; set; } = EstadoRecepcion.EnCurso;

    /// <summary>Estado final del proceso externo.</summary>
    public EstadoHerramienta? ResultadoProceso { get; set; }

    /// <summary>Salida del proceso (acotada), para mostrarla si hubo error.</summary>
    public string Salida { get; set; } = string.Empty;

    /// <summary>Imagenes generadas, como rutas relativas a la carpeta de salida.</summary>
    public IReadOnlyList<string> Imagenes { get; set; } = Array.Empty<string>();

    /// <summary>Inicio.</summary>
    public DateTimeOffset Inicio { get; init; }

    /// <summary>Fin, si termino.</summary>
    public DateTimeOffset? Fin { get; set; }

    internal CancellationTokenSource Cancelacion { get; } = new();

    internal Task? Tarea { get; set; }
}

/// <summary>Estado de la integracion con SatDump para la pantalla.</summary>
/// <param name="Configurado">Hay ruta indicada.</param>
/// <param name="Existe">El fichero de la ruta existe.</param>
/// <param name="LicenciaAceptada">El usuario acepto la licencia.</param>
/// <param name="CircuitoAbierto">Desactivada por fallos seguidos.</param>
/// <param name="Ruta">Ruta indicada.</param>
/// <param name="EnCurso">Hay una recepcion en curso.</param>
public sealed record EstadoSatDump(bool Configurado, bool Existe, bool LicenciaAceptada, bool CircuitoAbierto, string? Ruta, bool EnCurso);

/// <summary>
/// Integracion opcional con SatDump como proceso externo: prepara los parametros de recepcion de un paso, lo lanza en segundo plano
/// con tiempo maximo, y lista las imagenes que genera. No incluye ni enlaza SatDump (GPL-3.0): lo instala el usuario y acepta su licencia.
/// La linea de comandos usada no esta verificada contra la version instalada (ver PENDIENTES.md).
/// </summary>
public sealed class ServicioSatDump
{
    /// <summary>Identificador de la herramienta para el interruptor de circuito.</summary>
    public const string IdHerramienta = "satdump";

    /// <summary>Texto de licencia mostrado al activar la herramienta.</summary>
    public const string LicenciaTexto = "SatDump se distribuye bajo GPL-3.0 (segun su repositorio publico; comprobar la version instalada). RadioAficionado no lo incluye ni lo enlaza: lo ejecuta como programa aparte que instalas tu.";

    private static readonly string[] ExtensionesImagen = { ".png", ".jpg", ".jpeg" };
    private readonly IEjecutorHerramientaExterna _ejecutor;
    private readonly RepositorioAjustesHerramientas _ajustes;
    private readonly string _carpetaBase;
    private readonly TimeProvider _reloj;
    private readonly ConcurrentDictionary<string, SesionRecepcion> _sesiones = new(StringComparer.Ordinal);

    /// <summary>Crea el servicio.</summary>
    /// <param name="ejecutor">Ejecutor de herramientas externas.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="carpetaBase">Carpeta de datos de la aplicacion.</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ServicioSatDump(IEjecutorHerramientaExterna ejecutor, RepositorioAjustesHerramientas ajustes, string carpetaBase, TimeProvider? reloj = null)
    {
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _carpetaBase = carpetaBase ?? throw new ArgumentNullException(nameof(carpetaBase));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Carpeta raiz donde se guardan las salidas de las recepciones.</summary>
    public string CarpetaSalidas => Path.Combine(_ajustes.Actual.CarpetaSalidaSatDump is { Length: > 0 } c ? c : _carpetaBase, "satdump");

    /// <summary>Estado de la integracion.</summary>
    /// <returns>Estado para la pantalla.</returns>
    public EstadoSatDump Estado()
    {
        AjustesHerramientasExternas a = _ajustes.Actual;
        bool configurado = !string.IsNullOrWhiteSpace(a.RutaSatDump);
        bool existe = configurado && Path.IsPathFullyQualified(a.RutaSatDump!) && File.Exists(a.RutaSatDump);
        return new EstadoSatDump(configurado, existe, a.LicenciaSatDumpAceptada, _ejecutor.CircuitoAbierto(IdHerramienta), a.RutaSatDump,
            _sesiones.Values.Any(s => s.Estado == EstadoRecepcion.EnCurso));
    }

    /// <summary>Guarda la ruta de SatDump y si se acepto la licencia.</summary>
    /// <param name="ruta">Ruta absoluta (vacia para desactivar).</param>
    /// <param name="licenciaAceptada">True si el usuario acepta la licencia mostrada.</param>
    /// <returns>Codigo de error (<c>Sat_Err_RutaInvalida</c>) o null si se guardo.</returns>
    public string? Configurar(string? ruta, bool licenciaAceptada)
    {
        AjustesHerramientasExternas a = _ajustes.Actual;
        if (string.IsNullOrWhiteSpace(ruta))
        {
            a.RutaSatDump = null;
            a.LicenciaSatDumpAceptada = false;
            _ajustes.Guardar(a);
            return null;
        }

        if (!Path.IsPathFullyQualified(ruta) || ruta.Contains('\0', StringComparison.Ordinal) || !EjecutorHerramientaExterna.NombreEjecutableEsperado(IdHerramienta, ruta.Trim()))
        {
            return "Sat_Err_RutaInvalida";
        }

        a.RutaSatDump = ruta.Trim();
        a.LicenciaSatDumpAceptada = licenciaAceptada;
        _ajustes.Guardar(a);
        _ejecutor.Reactivar(IdHerramienta);
        return null;
    }

    /// <summary>Prepara el plan de recepcion para un satelite y un paso, sin lanzar nada.</summary>
    /// <param name="satelite">Nombre del satelite (<c>NOAA 19</c>).</param>
    /// <param name="perfilId">Perfil o null para el del satelite.</param>
    /// <param name="aos">Inicio del paso (UTC) o null.</param>
    /// <param name="los">Fin del paso (UTC) o null.</param>
    /// <returns>El plan o un codigo de error (<c>Sat_Err_SateliteDesconocido</c>, <c>Sat_Err_PerfilDesconocido</c>).</returns>
    public (PlanRecepcion? Plan, string? Error) Preparar(string satelite, string? perfilId, DateTimeOffset? aos, DateTimeOffset? los)
    {
        SateliteMeteorologico? sat = CatalogoRecepcionSatelites.BuscarSatelite(satelite ?? string.Empty);
        string idPerfil = string.IsNullOrWhiteSpace(perfilId) ? sat?.PerfilId ?? string.Empty : perfilId.Trim();
        PerfilRecepcionSatelite? perfil = CatalogoRecepcionSatelites.BuscarPerfil(idPerfil);
        if (perfil is null)
        {
            return (null, sat is null ? "Sat_Err_SateliteDesconocido" : "Sat_Err_PerfilDesconocido");
        }

        AjustesHerramientasExternas a = _ajustes.Actual;
        long frecuencia = sat?.FrecuenciaHz ?? perfil.FrecuenciaHz;
        int ganancia = a.GananciaSatDump ?? perfil.GananciaDb;
        int duracion = 600;
        if (aos.HasValue && los.HasValue && los > aos)
        {
            DateTimeOffset desde = aos.Value > _reloj.GetUtcNow() ? aos.Value : _reloj.GetUtcNow();
            duracion = (int)Math.Clamp(Math.Ceiling((los.Value - desde).TotalSeconds) + 30, 60, 1800);
        }

        string nombreCarpeta = _reloj.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Sanear(satelite ?? "satelite");
        string salida = Path.Combine(CarpetaSalidas, nombreCarpeta);
        string[] argumentos =
        {
            "live", perfil.Pipeline, salida,
            "--source", string.IsNullOrWhiteSpace(a.FuenteSatDump) ? "rtlsdr" : a.FuenteSatDump,
            "--samplerate", perfil.TasaMuestreoHz.ToString(CultureInfo.InvariantCulture),
            "--frequency", frecuencia.ToString(CultureInfo.InvariantCulture),
            "--gain", ganancia.ToString(CultureInfo.InvariantCulture),
            "--timeout", duracion.ToString(CultureInfo.InvariantCulture),
        };
        return (new PlanRecepcion(sat?.Nombre ?? satelite ?? string.Empty, perfil.Id, perfil.Pipeline, frecuencia, perfil.TasaMuestreoHz, ganancia, duracion, salida, argumentos), null);
    }

    /// <summary>Lanza una recepcion en segundo plano.</summary>
    /// <param name="plan">Plan preparado.</param>
    /// <returns>Sesion o un codigo de error (<c>Sat_Err_NoConfigurada</c>, <c>Sat_Err_LicenciaPendiente</c>, <c>Sat_Err_NoEncontrada</c>, <c>Sat_Err_CircuitoAbierto</c>, <c>Sat_Err_EnCurso</c>).</returns>
    public (SesionRecepcion? Sesion, string? Error) Lanzar(PlanRecepcion plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        EstadoSatDump estado = Estado();
        if (!estado.Configurado)
        {
            return (null, "Sat_Err_NoConfigurada");
        }

        if (!estado.LicenciaAceptada)
        {
            return (null, "Sat_Err_LicenciaPendiente");
        }

        if (!estado.Existe)
        {
            return (null, "Sat_Err_NoEncontrada");
        }

        if (estado.CircuitoAbierto)
        {
            return (null, "Sat_Err_CircuitoAbierto");
        }

        if (estado.EnCurso)
        {
            return (null, "Sat_Err_EnCurso");
        }

        SesionRecepcion sesion = new() { Id = Guid.NewGuid().ToString("N"), Plan = plan, Inicio = _reloj.GetUtcNow() };
        _sesiones[sesion.Id] = sesion;
        string ruta = estado.Ruta!;
        sesion.Tarea = Task.Run(() => EjecutarSesionAsync(sesion, ruta));
        return (sesion, null);
    }

    /// <summary>Espera a que termine una sesion (para pruebas y para cerrar limpiamente).</summary>
    /// <param name="id">Identificador de la sesion.</param>
    /// <returns>Tarea que termina cuando la sesion acaba.</returns>
    public Task EsperarAsync(string id)
    {
        return _sesiones.TryGetValue(id, out SesionRecepcion? s) && s.Tarea is not null ? s.Tarea : Task.CompletedTask;
    }

    /// <summary>Busca una sesion.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>La sesion o null.</returns>
    public SesionRecepcion? Obtener(string id) => _sesiones.TryGetValue(id, out SesionRecepcion? s) ? s : null;

    /// <summary>Lista las sesiones, de la mas reciente a la mas antigua.</summary>
    /// <returns>Sesiones de esta ejecucion de la aplicacion.</returns>
    public IReadOnlyList<SesionRecepcion> Listar() => _sesiones.Values.OrderByDescending(s => s.Inicio).ToList().AsReadOnly();

    /// <summary>Cancela una recepcion en curso.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>True si estaba en curso.</returns>
    public bool Cancelar(string id)
    {
        if (_sesiones.TryGetValue(id, out SesionRecepcion? s) && s.Estado == EstadoRecepcion.EnCurso)
        {
            s.Cancelacion.Cancel();
            return true;
        }

        return false;
    }

    /// <summary>Devuelve la ruta completa de una imagen de una sesion si es valida (dentro de su carpeta y con extension de imagen).</summary>
    /// <param name="id">Identificador de la sesion.</param>
    /// <param name="relativa">Ruta relativa pedida.</param>
    /// <returns>Ruta completa o null si no es valida (incluye intentos de salir de la carpeta).</returns>
    public string? RutaImagen(string id, string relativa)
    {
        if (!_sesiones.TryGetValue(id, out SesionRecepcion? s) || string.IsNullOrWhiteSpace(relativa))
        {
            return null;
        }

        string raiz = Path.GetFullPath(s.Plan.CarpetaSalida);
        string completa = Path.GetFullPath(Path.Combine(raiz, relativa));
        string prefijo = raiz.EndsWith(Path.DirectorySeparatorChar) ? raiz : raiz + Path.DirectorySeparatorChar;
        bool dentro = completa.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase);
        bool extension = ExtensionesImagen.Contains(Path.GetExtension(completa), StringComparer.OrdinalIgnoreCase);
        return dentro && extension && File.Exists(completa) ? completa : null;
    }

    /// <summary>Borra las salidas de recepciones mas antiguas que el limite configurado (solo carpetas creadas por esta funcion).</summary>
    /// <returns>Cuantas carpetas se borraron.</returns>
    public int LimpiarSalidasAntiguas()
    {
        int dias = _ajustes.Actual.DiasConservarSalidas;
        string raiz = CarpetaSalidas;
        if (dias <= 0 || !Directory.Exists(raiz))
        {
            return 0;
        }

        DateTime limite = _reloj.GetUtcNow().UtcDateTime.AddDays(-dias);
        HashSet<string> activas = _sesiones.Values.Where(s => s.Estado == EstadoRecepcion.EnCurso).Select(s => Path.GetFullPath(s.Plan.CarpetaSalida)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int borradas = 0;
        foreach (string carpeta in Directory.EnumerateDirectories(raiz))
        {
            string nombre = Path.GetFileName(carpeta);
            bool nuestra = nombre.Length > 16 && nombre[8] == '-' && nombre.Take(8).All(char.IsAsciiDigit);
            if (nuestra && !activas.Contains(Path.GetFullPath(carpeta)) && Directory.GetLastWriteTimeUtc(carpeta) < limite)
            {
                Directory.Delete(carpeta, true);
                borradas++;
            }
        }

        return borradas;
    }

    private async Task EjecutarSesionAsync(SesionRecepcion sesion, string ruta)
    {
        try
        {
            Directory.CreateDirectory(sesion.Plan.CarpetaSalida);
            SolicitudHerramientaExterna solicitud = new(ruta, sesion.Plan.Argumentos, sesion.Plan.CarpetaSalida, TimeSpan.FromSeconds(sesion.Plan.DuracionSegundos + 120));
            ResultadoHerramientaExterna r = await _ejecutor.EjecutarAsync(IdHerramienta, solicitud, sesion.Cancelacion.Token).ConfigureAwait(false);
            sesion.ResultadoProceso = r.Estado;
            sesion.Salida = string.IsNullOrWhiteSpace(r.SalidaError) ? r.Salida : r.Salida + "\n" + r.SalidaError;
            sesion.Imagenes = ListarImagenes(sesion.Plan.CarpetaSalida);
            sesion.Estado = r.Estado switch
            {
                EstadoHerramienta.Correcto => EstadoRecepcion.Terminada,
                EstadoHerramienta.Cancelado => EstadoRecepcion.Cancelada,
                _ => EstadoRecepcion.Error,
            };
        }
        catch (OperationCanceledException)
        {
            sesion.Estado = EstadoRecepcion.Cancelada;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            sesion.Salida = ex.Message;
            sesion.Estado = EstadoRecepcion.Error;
        }
        finally
        {
            sesion.Fin = _reloj.GetUtcNow();
        }
    }

    private static IReadOnlyList<string> ListarImagenes(string carpeta)
    {
        if (!Directory.Exists(carpeta))
        {
            return Array.Empty<string>();
        }

        return Directory.EnumerateFiles(carpeta, "*", SearchOption.AllDirectories)
            .Where(f => ExtensionesImagen.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(carpeta, f).Replace('\\', '/'))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Take(200)
            .ToList()
            .AsReadOnly();
    }

    private static string Sanear(string texto)
    {
        string limpio = new(texto.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());
        return limpio.Length == 0 ? "satelite" : limpio[..Math.Min(limpio.Length, 32)];
    }
}
