using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.Activaciones;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Satelites;
using RadioAficionado.Web.Servicios.Demo;

namespace RadioAficionado.Web.Servicios.Paridad;

// ------------------------------------------------------------------------------------------------------------------------------
// Activaciones (POTA / SOTA / WWFF / IOTA)
// ------------------------------------------------------------------------------------------------------------------------------

/// <summary>Activacion lista para mostrar (propia o de demostracion).</summary>
/// <param name="Tipo">Programa.</param>
/// <param name="Referencia">Referencia del lugar (por ejemplo <c>EA-0123</c>).</param>
/// <param name="InicioUtc">Inicio.</param>
/// <param name="FinUtc">Fin (null si sigue en curso).</param>
/// <param name="Estado">Estado.</param>
/// <param name="Localizador">Cuadricula Maidenhead (opcional).</param>
/// <param name="Qsos">Contactos de la activacion.</param>
public sealed record ActivacionWeb(
    TipoActivacion Tipo,
    string Referencia,
    DateTimeOffset InicioUtc,
    DateTimeOffset? FinUtc,
    EstadoActivacion Estado,
    string? Localizador,
    int Qsos)
{
    /// <summary>Contactos minimos para que la activacion sea valida en su programa (0 si el programa no fija un minimo aqui).</summary>
    public int QsosMinimos => Tipo switch
    {
        TipoActivacion.Pota => 10,
        TipoActivacion.Sota => 4,
        _ => 0
    };

    /// <summary>True si alcanza el minimo de contactos del programa (siempre true si no hay minimo).</summary>
    public bool Valida => Qsos >= QsosMinimos;
}

/// <summary>Resultado de pedir las activaciones del visitante.</summary>
/// <param name="Origen">Origen de los datos.</param>
/// <param name="Activaciones">Activaciones (la mas reciente primero).</param>
/// <param name="Indicativo">Indicativo propio o ficticio de la demo.</param>
/// <param name="Error">True si no se pudieron leer las activaciones propias.</param>
public sealed record ResultadoActivacionesWeb(OrigenDatosWeb Origen, IReadOnlyList<ActivacionWeb> Activaciones, string? Indicativo, bool Error)
{
    /// <summary>True si son datos simulados.</summary>
    public bool EsDemo => Origen == OrigenDatosWeb.Demo;
}

/// <summary>Obtiene las activaciones que le corresponden al visitante con la misma regla anonimo = demo; con sesion = propias.</summary>
public interface IServicioActivacionesWeb
{
    /// <summary>Obtiene las activaciones.</summary>
    /// <param name="usuario">Usuario de la peticion.</param>
    /// <param name="forzarDemo">True si un usuario con sesion pide la demostracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Activaciones y su origen.</returns>
    Task<ResultadoActivacionesWeb> ObtenerAsync(ClaimsPrincipal usuario, bool forzarDemo, CancellationToken ct);
}

/// <summary>Implementacion por defecto de <see cref="IServicioActivacionesWeb"/>.</summary>
public sealed class ServicioActivacionesWeb(
    IServicioDatosWeb servicioDatos,
    IRepositorioActivaciones repositorio,
    ILogger<ServicioActivacionesWeb> logger,
    TimeProvider? reloj = null) : IServicioActivacionesWeb
{
    private readonly IServicioDatosWeb _servicioDatos = servicioDatos;
    private readonly IRepositorioActivaciones _repositorio = repositorio;
    private readonly ILogger<ServicioActivacionesWeb> _logger = logger;
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    // Programa, referencia, dias atras, duracion en horas, contactos, cuadricula.
    private static readonly (TipoActivacion Tipo, string Ref, int DiasAtras, double Horas, int Qsos, string Loc)[] _demo =
    {
        (TipoActivacion.Pota, "EA-0017", 6, 2.5, 38, "IN80"),
        (TipoActivacion.Sota, "EA2/NV-001", 12, 1.5, 11, "IN93"),
        (TipoActivacion.Pota, "EA-0112", 19, 3.0, 54, "IN71"),
        (TipoActivacion.Sota, "EA1/AV-003", 27, 1.0, 3, "IN60"),
        (TipoActivacion.Wwff, "EAFF-0021", 34, 2.0, 27, "IN82"),
        (TipoActivacion.Pota, "EA-0205", 41, 1.5, 9, "IM99"),
        (TipoActivacion.Sota, "EA3/BA-017", 58, 2.0, 16, "JN11"),
        (TipoActivacion.Pota, "EA-0066", 73, 4.0, 81, "IN90"),
        (TipoActivacion.Iota, "EU-005", 96, 5.0, 112, "IN52"),
        (TipoActivacion.Pota, "EA-0143", 120, 2.0, 22, "IN80")
    };

    /// <inheritdoc />
    public async Task<ResultadoActivacionesWeb> ObtenerAsync(ClaimsPrincipal usuario, bool forzarDemo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        // Un solo lugar decide si el visitante ve la demostracion o sus datos (y de ahi sale el indicativo propio).
        ResultadoDatosWeb datos = await _servicioDatos.ObtenerQsosAsync(usuario, forzarDemo, ct).ConfigureAwait(false);
        if (datos.Origen == OrigenDatosWeb.Demo)
        {
            return new ResultadoActivacionesWeb(OrigenDatosWeb.Demo, GenerarDemo(_reloj.GetUtcNow()), datos.Indicativo, false);
        }

        if (datos.Origen == OrigenDatosWeb.SinIndicativo || string.IsNullOrWhiteSpace(datos.Indicativo))
        {
            return new ResultadoActivacionesWeb(OrigenDatosWeb.SinIndicativo, Array.Empty<ActivacionWeb>(), null, false);
        }

        try
        {
            IReadOnlyList<Activacion> todas = await _repositorio.ObtenerTodasAsync(ct).ConfigureAwait(false);
            List<ActivacionWeb> propias = todas
                .Where(a => string.Equals(a.IndicativoActivador.Valor, datos.Indicativo, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => a.FechaInicio)
                .Select(a => new ActivacionWeb(a.TipoActivacion, a.Referencia, a.FechaInicio, a.FechaFin, a.EstadoActivacion, a.Localizador?.Valor, a.Qsos.Count))
                .ToList();
            return new ResultadoActivacionesWeb(OrigenDatosWeb.Propios, propias, datos.Indicativo, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "No se pudieron leer las activaciones del usuario.");
            return new ResultadoActivacionesWeb(OrigenDatosWeb.Propios, Array.Empty<ActivacionWeb>(), datos.Indicativo, true);
        }
    }

    /// <summary>Genera las activaciones de demostracion (deterministas respecto al dia de referencia).</summary>
    /// <param name="ahoraUtc">Instante de referencia.</param>
    /// <returns>Activaciones simuladas, la mas reciente primero.</returns>
    public static IReadOnlyList<ActivacionWeb> GenerarDemo(DateTimeOffset ahoraUtc)
    {
        DateTimeOffset hoy = new(ahoraUtc.UtcDateTime.Date, TimeSpan.Zero);
        return _demo
            .Select(d =>
            {
                DateTimeOffset inicio = hoy.AddDays(-d.DiasAtras).AddHours(9);
                return new ActivacionWeb(d.Tipo, d.Ref, inicio, inicio.AddHours(d.Horas), EstadoActivacion.Completada, d.Loc, d.Qsos);
            })
            .OrderByDescending(a => a.InicioUtc)
            .ToList();
    }
}

// ------------------------------------------------------------------------------------------------------------------------------
// Satelites: pases previstos
// ------------------------------------------------------------------------------------------------------------------------------

/// <summary>Pase de un satelite sobre la ubicacion del visitante.</summary>
/// <param name="Satelite">Nombre del satelite.</param>
/// <param name="Norad">Numero NORAD.</param>
/// <param name="AosUtc">Salida del satelite por el horizonte.</param>
/// <param name="LosUtc">Puesta del satelite.</param>
/// <param name="ElevacionMaxima">Elevacion maxima en grados.</param>
/// <param name="AzimutAos">Azimut de salida.</param>
/// <param name="AzimutLos">Azimut de puesta.</param>
public sealed record PaseWeb(string Satelite, int Norad, DateTime AosUtc, DateTime LosUtc, double ElevacionMaxima, double AzimutAos, double AzimutLos)
{
    /// <summary>Duracion en minutos.</summary>
    public double DuracionMinutos => Math.Round((LosUtc - AosUtc).TotalMinutes, 1);

    /// <summary>Punto cardinal de salida (N, NE, E...).</summary>
    public string RumboAos => RosaDeVientos.Texto(AzimutAos);

    /// <summary>Punto cardinal de puesta.</summary>
    public string RumboLos => RosaDeVientos.Texto(AzimutLos);

    /// <summary>True si la elevacion maxima es de 45 grados o mas.</summary>
    public bool EsAlto => ElevacionMaxima >= 45.0;
}

/// <summary>Estado de la prediccion de pases.</summary>
public enum EstadoSatelitesWeb
{
    /// <summary>Hay pases previstos.</summary>
    Correcto,

    /// <summary>Con sesion pero sin localizador valido en el perfil.</summary>
    SinLocalizador,

    /// <summary>No se pudo calcular (sin elementos orbitales disponibles).</summary>
    Error,

    /// <summary>El calculo funciono pero no hay pases en el periodo.</summary>
    SinPases
}

/// <summary>Resultado de la prediccion de pases del visitante.</summary>
/// <param name="Origen">Origen de la ubicacion.</param>
/// <param name="Estado">Estado del calculo.</param>
/// <param name="Pases">Pases previstos ordenados por hora.</param>
/// <param name="Localizador">Localizador del observador.</param>
/// <param name="Latitud">Latitud del observador.</param>
/// <param name="Longitud">Longitud del observador.</param>
/// <param name="Horas">Horas de prediccion.</param>
public sealed record ResultadoSatelitesWeb(
    OrigenDatosWeb Origen,
    EstadoSatelitesWeb Estado,
    IReadOnlyList<PaseWeb> Pases,
    string? Localizador,
    double? Latitud,
    double? Longitud,
    int Horas)
{
    /// <summary>True si la ubicacion es la de demostracion.</summary>
    public bool EsDemo => Origen == OrigenDatosWeb.Demo;
}

/// <summary>Calcula los pases previstos con la ubicacion del perfil (con sesion) o la de demostracion (sin sesion).</summary>
public interface IServicioSatelitesWeb
{
    /// <summary>Calcula los pases de las proximas horas.</summary>
    /// <param name="usuario">Usuario de la peticion.</param>
    /// <param name="forzarDemo">True si un usuario con sesion pide la demostracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Pases y su estado.</returns>
    Task<ResultadoSatelitesWeb> ObtenerPasesAsync(ClaimsPrincipal usuario, bool forzarDemo, CancellationToken ct);
}

/// <summary>Implementacion por defecto de <see cref="IServicioSatelitesWeb"/> sobre <see cref="IServicioSatelites"/>.</summary>
public sealed class ServicioSatelitesWeb(
    IServicioSatelites satelites,
    UserManager<UsuarioRadio> gestorUsuarios,
    ILogger<ServicioSatelitesWeb> logger,
    TimeProvider? reloj = null) : IServicioSatelitesWeb
{
    /// <summary>Localizador de la ubicacion de demostracion (centro de la peninsula iberica).</summary>
    public const string LocalizadorDemo = "IN80";

    /// <summary>Horas de prediccion.</summary>
    public const int HorasPrediccion = 24;

    /// <summary>Maximo de satelites calculados (la pagina no debe tardar).</summary>
    public const int MaximoSatelites = 12;

    /// <summary>Maximo de pases mostrados.</summary>
    public const int MaximoPases = 40;

    private readonly IServicioSatelites _satelites = satelites;
    private readonly UserManager<UsuarioRadio> _gestorUsuarios = gestorUsuarios;
    private readonly ILogger<ServicioSatelitesWeb> _logger = logger;
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<ResultadoSatelitesWeb> ObtenerPasesAsync(ClaimsPrincipal usuario, bool forzarDemo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        bool demo = usuario.Identity?.IsAuthenticated != true || forzarDemo;
        OrigenDatosWeb origen = demo ? OrigenDatosWeb.Demo : OrigenDatosWeb.Propios;
        string? texto = LocalizadorDemo;
        if (!demo)
        {
            UsuarioRadio? perfil = await _gestorUsuarios.GetUserAsync(usuario).ConfigureAwait(false);
            texto = perfil?.Localizador;
        }

        Localizador? localizador = Parsear(texto);
        if (localizador is null)
        {
            return new ResultadoSatelitesWeb(origen, EstadoSatelitesWeb.SinLocalizador, Array.Empty<PaseWeb>(), null, null, null, HorasPrediccion);
        }

        Coordenadas observador = localizador.Value.ObtenerCoordenadas();
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        DateTime hasta = ahora.AddHours(HorasPrediccion);
        List<PaseWeb> pases = new();
        int calculados = 0;
        int fallidos = 0;

        foreach (SateliteAmateur satelite in CatalogoSatelites.ObtenerTodos().Where(s => s.Activo && s.Transponders.Count > 0).Take(MaximoSatelites))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                IReadOnlyList<PasoSatelite> pasos = await _satelites.PredecirPasosAsync(satelite.NumeroNorad, observador, ahora, hasta, ct).ConfigureAwait(false);
                calculados++;
                pases.AddRange(pasos.Select(p => new PaseWeb(satelite.Nombre, satelite.NumeroNorad, p.Aos, p.Los, Math.Round(p.ElevacionMaxima, 1), p.AzimutAos, p.AzimutLos)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallidos++;
                _logger.LogWarning(ex, "No se pudo predecir el paso del satelite {Norad}.", satelite.NumeroNorad);
            }
        }

        if (calculados == 0 && fallidos > 0)
        {
            return new ResultadoSatelitesWeb(origen, EstadoSatelitesWeb.Error, Array.Empty<PaseWeb>(), localizador.Value.Valor, observador.Latitud, observador.Longitud, HorasPrediccion);
        }

        List<PaseWeb> ordenados = pases.OrderBy(p => p.AosUtc).Take(MaximoPases).ToList();
        EstadoSatelitesWeb estado = ordenados.Count == 0 ? EstadoSatelitesWeb.SinPases : EstadoSatelitesWeb.Correcto;
        return new ResultadoSatelitesWeb(origen, estado, ordenados, localizador.Value.Valor, observador.Latitud, observador.Longitud, HorasPrediccion);
    }

    private static Localizador? Parsear(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        try
        {
            return new Localizador(texto.Trim());
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

// ------------------------------------------------------------------------------------------------------------------------------
// Roster (lista de llamadas con necesidades)
// ------------------------------------------------------------------------------------------------------------------------------

/// <summary>Lo que aporta una estacion a la coleccion del visitante.</summary>
public enum NecesidadRosterWeb
{
    /// <summary>Entidad DXCC aun no trabajada.</summary>
    NuevaEntidad,

    /// <summary>Entidad ya trabajada pero no en esta banda.</summary>
    NuevaBanda,

    /// <summary>Entidad y banda ya trabajadas.</summary>
    Trabajada,

    /// <summary>No se pudo determinar la entidad.</summary>
    Desconocida
}

/// <summary>Como llego la estacion al roster.</summary>
public enum OrigenEntradaRosterWeb
{
    /// <summary>Senal decodificada en la banda simulada.</summary>
    Senal,

    /// <summary>Spot del DX Cluster simulado.</summary>
    Spot
}

/// <summary>Estacion del roster.</summary>
/// <param name="Indicativo">Indicativo oido.</param>
/// <param name="Entidad">Nombre canonico de la entidad (null si no se pudo resolver).</param>
/// <param name="Continente">Continente de la entidad.</param>
/// <param name="Localizador">Cuadricula (opcional).</param>
/// <param name="Snr">Relacion senal/ruido en dB (null si no aplica).</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Origen">Origen de la entrada: senal decodificada o spot.</param>
/// <param name="Necesidad">Necesidad respecto a la coleccion del visitante.</param>
public sealed record EntradaRosterWeb(
    string Indicativo,
    string? Entidad,
    string? Continente,
    string? Localizador,
    int? Snr,
    string Banda,
    string Modo,
    OrigenEntradaRosterWeb Origen,
    NecesidadRosterWeb Necesidad);

/// <summary>Resultado del roster.</summary>
/// <param name="Origen">Origen de los datos.</param>
/// <param name="Entradas">Estaciones (las que aportan algo primero).</param>
/// <param name="Escenario">Escenario simulado usado (vacio si no es demo).</param>
public sealed record ResultadoRosterWeb(OrigenDatosWeb Origen, IReadOnlyList<EntradaRosterWeb> Entradas, string Escenario)
{
    /// <summary>True si es la estacion simulada.</summary>
    public bool EsDemo => Origen == OrigenDatosWeb.Demo;
}

/// <summary>Construye el roster de demostracion con las necesidades respecto a los contactos del visitante.</summary>
public interface IServicioRosterWeb
{
    /// <summary>Obtiene el roster.</summary>
    /// <param name="usuario">Usuario de la peticion.</param>
    /// <param name="forzarDemo">True si un usuario con sesion pide la demostracion.</param>
    /// <param name="escenario">Escenario simulado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Roster y su origen.</returns>
    Task<ResultadoRosterWeb> ObtenerAsync(ClaimsPrincipal usuario, bool forzarDemo, string? escenario, CancellationToken ct);
}

/// <summary>Implementacion por defecto de <see cref="IServicioRosterWeb"/>.</summary>
public sealed class ServicioRosterWeb(
    IServicioDatosWeb servicioDatos,
    IProveedorDatosDemoWeb proveedorDemo,
    TimeProvider? reloj = null) : IServicioRosterWeb
{
    private const int PeriodosRecientes = 8;

    private readonly IServicioDatosWeb _servicioDatos = servicioDatos;
    private readonly IProveedorDatosDemoWeb _proveedorDemo = proveedorDemo;
    private readonly TimeProvider _reloj = reloj ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<ResultadoRosterWeb> ObtenerAsync(ClaimsPrincipal usuario, bool forzarDemo, string? escenario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        ResultadoDatosWeb datos = await _servicioDatos.ObtenerQsosAsync(usuario, forzarDemo, ct).ConfigureAwait(false);
        if (datos.Origen != OrigenDatosWeb.Demo)
        {
            // La Web no oye ninguna radio: con sesion no hay roster en vivo y no se sustituye por la demostracion.
            return new ResultadoRosterWeb(datos.Origen, Array.Empty<EntradaRosterWeb>(), string.Empty);
        }

        InstantaneaOperacionDemoWeb instantanea = _proveedorDemo.ObtenerInstantanea(escenario, _reloj.GetUtcNow(), PeriodosRecientes);
        return new ResultadoRosterWeb(OrigenDatosWeb.Demo, Construir(instantanea, datos.Qsos), instantanea.Escenario.Id);
    }

    /// <summary>Construye el roster de una instantanea simulada con las necesidades respecto a unos contactos.</summary>
    /// <param name="instantanea">Instantanea simulada.</param>
    /// <param name="qsos">Contactos del visitante (para calcular necesidades).</param>
    /// <returns>Entradas, las que aportan una entidad nueva primero.</returns>
    public static IReadOnlyList<EntradaRosterWeb> Construir(InstantaneaOperacionDemoWeb instantanea, IReadOnlyList<Qso> qsos)
    {
        ArgumentNullException.ThrowIfNull(instantanea);
        ArgumentNullException.ThrowIfNull(qsos);

        Dictionary<int, HashSet<string>> trabajado = new();
        foreach (Qso qso in qsos)
        {
            EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorIndicativo(qso.IndicativoContacto);
            if (entidad is null)
            {
                continue;
            }

            if (!trabajado.TryGetValue(entidad.Numero, out HashSet<string>? bandas))
            {
                bandas = new HashSet<string>(StringComparer.Ordinal);
                trabajado[entidad.Numero] = bandas;
            }

            bandas.Add(qso.Frecuencia.ObtenerBanda()?.ToString() ?? string.Empty);
        }

        Dictionary<string, EntradaRosterWeb> porIndicativo = new(StringComparer.OrdinalIgnoreCase);
        string bandaEscenario = instantanea.Escenario.Banda;
        string bandaClave = Frecuencia.DesdeHz(instantanea.FrecuenciaHz).ObtenerBanda()?.ToString() ?? string.Empty;

        foreach (PeriodoOperacionDemoWeb periodo in instantanea.Periodos)
        {
            foreach (SenalDemo senal in periodo.Senales)
            {
                porIndicativo[senal.Indicativo] = Crear(senal.Indicativo, senal.Localizador, senal.SnrDb, bandaEscenario, bandaClave, instantanea.Escenario.Modo, OrigenEntradaRosterWeb.Senal, trabajado);
            }
        }

        foreach (SpotDemoWeb spot in instantanea.Spots)
        {
            BandaRadio? banda = Frecuencia.DesdeKHz(spot.FrecuenciaKhz).ObtenerBanda();
            porIndicativo[spot.Dx] = Crear(spot.Dx, null, spot.Snr, banda?.ObtenerNombre() ?? string.Empty, banda?.ToString() ?? string.Empty, spot.Modo, OrigenEntradaRosterWeb.Spot, trabajado);
        }

        return porIndicativo.Values
            .OrderBy(e => e.Necesidad)
            .ThenByDescending(e => e.Snr ?? int.MinValue)
            .ThenBy(e => e.Indicativo, StringComparer.Ordinal)
            .ToList();
    }

    private static EntradaRosterWeb Crear(
        string indicativo,
        string? localizador,
        int? snr,
        string bandaTexto,
        string bandaClave,
        string modo,
        OrigenEntradaRosterWeb origen,
        Dictionary<int, HashSet<string>> trabajado)
    {
        EntidadDxcc? entidad = null;
        try
        {
            entidad = CatalogoDxcc.ObtenerPorIndicativo(new Indicativo(indicativo));
        }
        catch (ArgumentException)
        {
            // Indicativo con formato no reconocido: queda como "desconocida".
        }

        NecesidadRosterWeb necesidad;
        if (entidad is null)
        {
            necesidad = NecesidadRosterWeb.Desconocida;
        }
        else if (!trabajado.TryGetValue(entidad.Numero, out HashSet<string>? bandas))
        {
            necesidad = NecesidadRosterWeb.NuevaEntidad;
        }
        else
        {
            necesidad = bandas.Contains(bandaClave) ? NecesidadRosterWeb.Trabajada : NecesidadRosterWeb.NuevaBanda;
        }

        return new EntradaRosterWeb(indicativo, entidad?.Nombre, entidad?.Continente, localizador, snr, bandaTexto, modo, origen, necesidad);
    }
}
