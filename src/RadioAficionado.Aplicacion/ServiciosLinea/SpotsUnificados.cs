using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Lo que el usuario ya ha trabajado, para calcular las necesidades de cada spot.</summary>
public interface IContextoNecesidades
{
    /// <summary>true si la entidad DXCC esta trabajada.</summary>
    /// <param name="numero">Numero de entidad.</param>
    bool EntidadTrabajada(int numero);

    /// <summary>true si la entidad esta trabajada en esa banda.</summary>
    /// <param name="numero">Numero de entidad.</param>
    /// <param name="banda">Banda (por ejemplo 20m).</param>
    bool EntidadTrabajadaEnBanda(int numero, string banda);

    /// <summary>true si el parque esta trabajado.</summary>
    /// <param name="referencia">Referencia.</param>
    bool ParqueTrabajado(string referencia);

    /// <summary>true si la cumbre esta trabajada.</summary>
    /// <param name="referencia">Referencia.</param>
    bool CumbreTrabajada(string referencia);

    /// <summary>true si la isla esta trabajada.</summary>
    /// <param name="referencia">Referencia.</param>
    bool IslaTrabajada(string referencia);

    /// <summary>true si el prefijo WPX esta trabajado.</summary>
    /// <param name="prefijo">Prefijo.</param>
    bool PrefijoTrabajado(string prefijo);
}

/// <summary>Contexto construido a partir de los contactos del usuario.</summary>
public sealed class ContextoNecesidadesDesdeContactos : IContextoNecesidades
{
    private readonly HashSet<int> _entidades = [];
    private readonly HashSet<string> _entidadBanda = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _parques = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _cumbres = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _islas = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _prefijos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Construye el contexto.</summary>
    /// <param name="contactos">Contactos del usuario.</param>
    public ContextoNecesidadesDesdeContactos(IEnumerable<ContactoPremio> contactos)
    {
        ArgumentNullException.ThrowIfNull(contactos);
        foreach (ContactoPremio c in contactos)
        {
            EntidadDxcc? e = BuscarEntidad(c.Indicativo);
            if (e is not null)
            {
                _entidades.Add(e.Numero);
                if (!string.IsNullOrWhiteSpace(c.Banda))
                {
                    _entidadBanda.Add(e.Numero.ToString(CultureInfo.InvariantCulture) + "|" + c.Banda);
                }
            }

            string? p = ExtractorPrefijoWpx.Extraer(c.Indicativo);
            if (p is not null)
            {
                _prefijos.Add(p);
            }

            if (c.Referencias.TryGetValue(TipoReferenciaPremio.Pota, out string? pota))
            {
                _parques.Add(pota);
            }

            if (c.Referencias.TryGetValue(TipoReferenciaPremio.Sota, out string? sota))
            {
                _cumbres.Add(sota);
            }

            if (c.Referencias.TryGetValue(TipoReferenciaPremio.Iota, out string? iota))
            {
                _islas.Add(iota);
            }
        }
    }

    internal static EntidadDxcc? BuscarEntidad(string indicativo)
    {
        try
        {
            return CatalogoDxcc.ObtenerPorIndicativo(new Indicativo(indicativo));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public bool EntidadTrabajada(int numero) => _entidades.Contains(numero);

    /// <inheritdoc />
    public bool EntidadTrabajadaEnBanda(int numero, string banda) => _entidadBanda.Contains(numero.ToString(CultureInfo.InvariantCulture) + "|" + banda);

    /// <inheritdoc />
    public bool ParqueTrabajado(string referencia) => _parques.Contains(referencia);

    /// <inheritdoc />
    public bool CumbreTrabajada(string referencia) => _cumbres.Contains(referencia);

    /// <inheritdoc />
    public bool IslaTrabajada(string referencia) => _islas.Contains(referencia);

    /// <inheritdoc />
    public bool PrefijoTrabajado(string prefijo) => _prefijos.Contains(prefijo);
}

/// <summary>Contexto sin nada trabajado (todo es nuevo).</summary>
public sealed class ContextoNecesidadesVacio : IContextoNecesidades
{
    /// <inheritdoc />
    public bool EntidadTrabajada(int numero) => false;

    /// <inheritdoc />
    public bool EntidadTrabajadaEnBanda(int numero, string banda) => false;

    /// <inheritdoc />
    public bool ParqueTrabajado(string referencia) => false;

    /// <inheritdoc />
    public bool CumbreTrabajada(string referencia) => false;

    /// <inheritdoc />
    public bool IslaTrabajada(string referencia) => false;

    /// <inheritdoc />
    public bool PrefijoTrabajado(string prefijo) => false;
}

/// <summary>Calculos de distancia y rumbo desde la cuadricula propia (no mueve ningun rotor).</summary>
public static class GeodesiaSpots
{
    /// <summary>Distancia en km y rumbo inicial en grados entre dos puntos.</summary>
    /// <param name="origen">Punto propio.</param>
    /// <param name="destino">Punto del spot.</param>
    /// <returns>Distancia y rumbo (0 a 360).</returns>
    public static (double DistanciaKm, double RumboGrados) Calcular(Coordenadas origen, Coordenadas destino)
    {
        double f1 = origen.Latitud * Math.PI / 180;
        double f2 = destino.Latitud * Math.PI / 180;
        double dl = (destino.Longitud - origen.Longitud) * Math.PI / 180;
        double df = f2 - f1;
        double a = Math.Pow(Math.Sin(df / 2), 2) + (Math.Cos(f1) * Math.Cos(f2) * Math.Pow(Math.Sin(dl / 2), 2));
        double distancia = 6371.0 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        double y = Math.Sin(dl) * Math.Cos(f2);
        double x = (Math.Cos(f1) * Math.Sin(f2)) - (Math.Sin(f1) * Math.Cos(f2) * Math.Cos(dl));
        double rumbo = ((Math.Atan2(y, x) * 180 / Math.PI) + 360) % 360;
        return (distancia, rumbo);
    }
}

/// <summary>Filtro de la lista unificada de spots.</summary>
/// <param name="Origenes">Origenes admitidos (nulo = todos).</param>
/// <param name="Banda">Banda (por ejemplo 20m).</param>
/// <param name="Modo">Modo.</param>
/// <param name="DistanciaMaximaKm">Distancia maxima (nulo o 0 = sin limite).</param>
/// <param name="SoloNuevos">Solo spots con alguna necesidad.</param>
/// <param name="Texto">Texto que debe contener el indicativo o la referencia.</param>
public sealed record FiltroSpots(IReadOnlyCollection<OrigenSpot>? Origenes = null, string? Banda = null, string? Modo = null, double? DistanciaMaximaKm = null, bool SoloNuevos = false, string? Texto = null);

/// <summary>Estado de la lista de spots.</summary>
/// <param name="ActualizadoEn">Ultima actualizacion correcta de POTA y SOTA.</param>
/// <param name="DeCopia">true si se muestra la ultima copia.</param>
/// <param name="Motivo">Motivo si no se pudo actualizar.</param>
/// <param name="Total">Entradas.</param>
public sealed record EstadoSpots(DateTimeOffset? ActualizadoEn, bool DeCopia, string? Motivo, int Total);

/// <summary>
/// Lista unificada de spots del cluster, POTA y SOTA: sin duplicados (mismo indicativo en menos de 10 minutos y 1 kHz),
/// origen visible, hasta 500 entradas, necesidades del usuario, distancia y rumbo, y ultima copia sin conexion.
/// </summary>
public sealed class ServicioSpotsUnificados
{
    /// <summary>Maximo de entradas conservadas.</summary>
    public const int Maximo = 500;

    /// <summary>Ventana de deduplicacion.</summary>
    public static readonly TimeSpan VentanaDuplicado = TimeSpan.FromMinutes(10);

    /// <summary>Tolerancia de frecuencia para considerar el mismo spot (1 kHz).</summary>
    public const long ToleranciaHz = 1000;

    private sealed class Entrada
    {
        /// <summary>Indicativo de la estacion.</summary>
        public string Indicativo = string.Empty;
        /// <summary>Frecuencia en hercios.</summary>
        public long FrecuenciaHz;
        /// <summary>Modo de operacion.</summary>
        public string Modo = string.Empty;
        /// <summary>Hora del spot.</summary>
        public DateTimeOffset Hora;
        /// <summary>Origenes que han reportado el spot.</summary>
        public HashSet<OrigenSpot> Origenes = [];
        /// <summary>Referencia (por ejemplo de activacion), si existe.</summary>
        public string? Referencia;
        /// <summary>Nombre del operador, si existe.</summary>
        public string? Nombre;
        /// <summary>Comentario del spot, si existe.</summary>
        public string? Comentario;
        /// <summary>Localizador, si existe.</summary>
        public string? Localizador;
    }

    private static readonly Regex _patronIota = new(@"\b(AF|AN|AS|EU|NA|OC|SA)-\d{3}\b",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly IReadOnlyList<IFuenteSpotsActivaciones> _fuentes;
    private readonly EjecutorFuente _ejecutor;
    private readonly ICopiaLocal<List<SpotUnificado>> _copia;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private readonly List<Entrada> _entradas = [];
    private IContextoNecesidades _contexto = new ContextoNecesidadesVacio();
    private Localizador? _propio;
    private DateTimeOffset? _actualizadoEn;
    private bool _deCopia;
    private string? _motivo;
    private bool _copiaCargada;

    /// <summary>Se dispara por cada spot nuevo o actualizado (para evaluar alertas).</summary>
    public event EventHandler<SpotUnificado>? SpotRecibido;

    /// <summary>Crea el servicio.</summary>
    /// <param name="fuentes">Fuentes de POTA y SOTA.</param>
    /// <param name="ejecutor">Ejecutor con guardas por fuente.</param>
    /// <param name="copia">Ultima copia en disco.</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioSpotsUnificados(IEnumerable<IFuenteSpotsActivaciones> fuentes, EjecutorFuente ejecutor, ICopiaLocal<List<SpotUnificado>> copia, TimeProvider reloj)
    {
        _fuentes = (fuentes ?? throw new ArgumentNullException(nameof(fuentes))).ToList();
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _copia = copia ?? throw new ArgumentNullException(nameof(copia));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Establece lo que el usuario ya ha trabajado.</summary>
    /// <param name="contexto">Contexto.</param>
    public void EstablecerContexto(IContextoNecesidades contexto)
    {
        lock (_bloqueo)
        {
            _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        }
    }

    /// <summary>Establece la cuadricula propia (null para quitarla).</summary>
    /// <param name="cuadricula">Cuadricula Maidenhead.</param>
    public void EstablecerCuadriculaPropia(string? cuadricula)
    {
        lock (_bloqueo)
        {
            try
            {
                _propio = string.IsNullOrWhiteSpace(cuadricula) ? null : new Localizador(cuadricula);
            }
            catch (ArgumentException)
            {
                _propio = null;
            }
        }
    }

    /// <summary>Incorpora un spot del DX cluster.</summary>
    /// <param name="dx">Indicativo DX.</param>
    /// <param name="frecuenciaHz">Frecuencia.</param>
    /// <param name="comentario">Comentario.</param>
    /// <param name="hora">Hora UTC.</param>
    public void IngestarCluster(string dx, long frecuenciaHz, string? comentario, DateTimeOffset hora)
    {
        if (string.IsNullOrWhiteSpace(dx))
        {
            return;
        }

        Incorporar(dx.Trim().ToUpperInvariant(), frecuenciaHz, InferirModo(comentario), hora, OrigenSpot.Cluster, null, null, comentario, null);
    }

    /// <summary>Incorpora spots de activaciones.</summary>
    /// <param name="spots">Spots de POTA o SOTA.</param>
    public void IngestarActivaciones(IEnumerable<SpotActivacion> spots)
    {
        ArgumentNullException.ThrowIfNull(spots);
        foreach (SpotActivacion s in spots)
        {
            if (string.IsNullOrWhiteSpace(s.Activador))
            {
                continue;
            }

            Incorporar(s.Activador.Trim().ToUpperInvariant(), s.FrecuenciaHz, s.Modo ?? string.Empty, s.Hora, s.Programa, s.Referencia, s.Nombre, s.Comentario, s.Localizador);
        }
    }

    private void Incorporar(string indicativo, long hz, string modo, DateTimeOffset hora, OrigenSpot origen, string? referencia, string? nombre, string? comentario, string? localizador)
    {
        SpotUnificado resultado;
        lock (_bloqueo)
        {
            Entrada? e = _entradas.FirstOrDefault(x => x.Indicativo == indicativo && Math.Abs(x.FrecuenciaHz - hz) <= ToleranciaHz && (hora - x.Hora).Duration() <= VentanaDuplicado);
            if (e is null)
            {
                e = new Entrada { Indicativo = indicativo, FrecuenciaHz = hz, Modo = modo, Hora = hora };
                _entradas.Add(e);
            }

            e.Origenes.Add(origen);
            if (hora > e.Hora)
            {
                e.Hora = hora;
                e.FrecuenciaHz = hz;
            }

            if (!string.IsNullOrWhiteSpace(modo))
            {
                e.Modo = modo;
            }

            e.Referencia ??= string.IsNullOrWhiteSpace(referencia) ? null : referencia;
            e.Nombre ??= string.IsNullOrWhiteSpace(nombre) ? null : nombre;
            e.Localizador ??= string.IsNullOrWhiteSpace(localizador) ? null : localizador;
            if (!string.IsNullOrWhiteSpace(comentario))
            {
                e.Comentario = comentario;
            }

            if (_entradas.Count > Maximo)
            {
                foreach (Entrada viejo in _entradas.OrderBy(x => x.Hora).Take(_entradas.Count - Maximo).ToList())
                {
                    _entradas.Remove(viejo);
                }
            }

            resultado = Convertir(e);
        }

        SpotRecibido?.Invoke(this, resultado);
    }

    private SpotUnificado Convertir(Entrada e)
    {
        string? banda = NombresBanda.DeFrecuencia(e.FrecuenciaHz);
        List<NecesidadSpot> necesidades = [];
        EntidadDxcc? entidad = ContextoNecesidadesDesdeContactos.BuscarEntidad(e.Indicativo);
        if (entidad is { Eliminada: false })
        {
            if (!_contexto.EntidadTrabajada(entidad.Numero))
            {
                necesidades.Add(NecesidadSpot.EntidadNueva);
            }
            else if (banda is not null && !_contexto.EntidadTrabajadaEnBanda(entidad.Numero, banda))
            {
                necesidades.Add(NecesidadSpot.BandaNueva);
            }
        }

        if (e.Referencia is not null)
        {
            if (e.Origenes.Contains(OrigenSpot.Pota) && !_contexto.ParqueTrabajado(e.Referencia))
            {
                necesidades.Add(NecesidadSpot.ParqueNuevo);
            }

            if (e.Origenes.Contains(OrigenSpot.Sota) && !_contexto.CumbreTrabajada(e.Referencia))
            {
                necesidades.Add(NecesidadSpot.CumbreNueva);
            }
        }

        string? prefijo = ExtractorPrefijoWpx.Extraer(e.Indicativo);
        if (prefijo is not null && !_contexto.PrefijoTrabajado(prefijo))
        {
            necesidades.Add(NecesidadSpot.PrefijoNuevo);
        }

        Match iota = _patronIota.Match(e.Comentario ?? string.Empty);
        if (iota.Success && !_contexto.IslaTrabajada(iota.Value.ToUpperInvariant()))
        {
            necesidades.Add(NecesidadSpot.IslaNueva);
        }

        double? distancia = null;
        double? rumbo = null;
        if (_propio is not null)
        {
            Coordenadas? destino = DestinoCoordenadas(e, entidad);
            if (destino is not null)
            {
                (double d, double r) = GeodesiaSpots.Calcular(_propio.Value.ObtenerCoordenadas(), destino.Value);
                distancia = Math.Round(d, 0);
                rumbo = Math.Round(r, 0);
            }
        }

        return new SpotUnificado(e.Indicativo, e.FrecuenciaHz, e.Modo, e.Hora, e.Origenes.OrderBy(o => o).ToList(), e.Referencia, e.Nombre, e.Comentario, e.Localizador, distancia, rumbo, necesidades, banda);
    }

    private static Coordenadas? DestinoCoordenadas(Entrada e, EntidadDxcc? entidad)
    {
        if (!string.IsNullOrWhiteSpace(e.Localizador))
        {
            try
            {
                return new Localizador(e.Localizador).ObtenerCoordenadas();
            }
            catch (ArgumentException)
            {
                // cuadricula invalida: se usa la entidad
            }
        }

        return entidad is null ? null : new Coordenadas(entidad.Latitud, entidad.Longitud);
    }

    /// <summary>Lista los spots que cumplen el filtro, el mas reciente primero.</summary>
    /// <param name="filtro">Filtro.</param>
    /// <returns>Spots.</returns>
    public IReadOnlyList<SpotUnificado> Listar(FiltroSpots? filtro = null)
    {
        FiltroSpots f = filtro ?? new FiltroSpots();
        List<SpotUnificado> todos;
        lock (_bloqueo)
        {
            todos = _entradas.Select(Convertir).ToList();
        }

        IEnumerable<SpotUnificado> q = todos;
        if (f.Origenes is { Count: > 0 })
        {
            q = q.Where(s => s.Origenes.Any(o => f.Origenes.Contains(o)));
        }

        if (!string.IsNullOrWhiteSpace(f.Banda))
        {
            q = q.Where(s => string.Equals(s.Banda, f.Banda, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(f.Modo))
        {
            q = q.Where(s => string.Equals(s.Modo, f.Modo, StringComparison.OrdinalIgnoreCase));
        }

        if (f.DistanciaMaximaKm is > 0)
        {
            q = q.Where(s => s.DistanciaKm is null || s.DistanciaKm <= f.DistanciaMaximaKm);
        }

        if (f.SoloNuevos)
        {
            q = q.Where(s => s.Necesidades.Count > 0);
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            q = q.Where(s => s.Indicativo.Contains(f.Texto, StringComparison.OrdinalIgnoreCase) || (s.Referencia?.Contains(f.Texto, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return q.OrderByDescending(s => s.Hora).ToList();
    }

    /// <summary>Estado de la lista.</summary>
    /// <returns>Estado.</returns>
    public EstadoSpots Estado()
    {
        lock (_bloqueo)
        {
            return new EstadoSpots(_actualizadoEn, _deCopia, _motivo, _entradas.Count);
        }
    }

    /// <summary>Descarga POTA y SOTA (cada una con sus guardas). Si ninguna responde, conserva y muestra la ultima copia con su hora.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado tras actualizar.</returns>
    public async Task<EstadoSpots> ActualizarAsync(CancellationToken ct = default)
    {
        if (!_copiaCargada)
        {
            await CargarCopiaAsync(ct).ConfigureAwait(false);
        }

        int correctas = 0;
        string? motivo = null;
        foreach (IFuenteSpotsActivaciones fuente in _fuentes)
        {
            FuenteServicioLinea f = fuente.Programa == OrigenSpot.Pota ? FuenteServicioLinea.Pota : FuenteServicioLinea.Sota;
            RespuestaFuente<IReadOnlyList<SpotActivacion>> r = await _ejecutor.EjecutarAsync(f, fuente.ObtenerAsync, ct).ConfigureAwait(false);
            if (r.Resultado == ResultadoFuente.Ok && r.Datos is not null)
            {
                IngestarActivaciones(r.Datos);
                correctas++;
            }
            else if (r.Resultado != ResultadoFuente.NoDisponible)
            {
                motivo = r.Mensaje ?? r.Resultado.ToString();
            }
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        List<SpotUnificado> instantanea;
        lock (_bloqueo)
        {
            if (correctas > 0)
            {
                _actualizadoEn = ahora;
                _deCopia = false;
                _motivo = null;
            }
            else
            {
                _deCopia = _actualizadoEn is not null;
                _motivo = motivo;
            }

            instantanea = _entradas.Select(Convertir).ToList();
        }

        if (correctas > 0)
        {
            await _copia.GuardarAsync(instantanea, ahora, ct).ConfigureAwait(false);
        }

        return Estado();
    }

    /// <summary>Carga la ultima copia en disco para mostrarla sin conexion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CargarCopiaAsync(CancellationToken ct = default)
    {
        _copiaCargada = true;
        (List<SpotUnificado> Datos, DateTimeOffset GuardadoEn)? c = await _copia.CargarAsync(ct).ConfigureAwait(false);
        if (c is null)
        {
            return;
        }

        lock (_bloqueo)
        {
            if (_entradas.Count == 0)
            {
                foreach (SpotUnificado s in c.Value.Datos)
                {
                    _entradas.Add(new Entrada
                    {
                        Indicativo = s.Indicativo,
                        FrecuenciaHz = s.FrecuenciaHz,
                        Modo = s.Modo,
                        Hora = s.Hora,
                        Origenes = [.. s.Origenes],
                        Referencia = s.Referencia,
                        Nombre = s.Nombre,
                        Comentario = s.Comentario,
                        Localizador = s.Localizador
                    });
                }

                _actualizadoEn = c.Value.GuardadoEn;
                _deCopia = true;
            }
        }
    }

    /// <summary>Elimina los spots mas antiguos que la edad indicada.</summary>
    /// <param name="edad">Edad maxima.</param>
    /// <returns>Entradas eliminadas.</returns>
    public int Purgar(TimeSpan edad)
    {
        DateTimeOffset limite = _reloj.GetUtcNow() - edad;
        lock (_bloqueo)
        {
            return _entradas.RemoveAll(e => e.Hora < limite);
        }
    }

    private static string InferirModo(string? comentario)
    {
        if (string.IsNullOrWhiteSpace(comentario))
        {
            return string.Empty;
        }

        string u = comentario.ToUpperInvariant();
        foreach (string modo in new[] { "FT8", "FT4", "CW", "SSB", "RTTY", "PSK", "JT65", "JS8", "FM", "AM" })
        {
            if (u.Contains(modo, StringComparison.Ordinal))
            {
                return modo;
            }
        }

        return u.Contains("LSB", StringComparison.Ordinal) || u.Contains("USB", StringComparison.Ordinal) ? "SSB" : string.Empty;
    }
}

/// <summary>Exporta los spots a CSV (con proteccion frente a formulas de hoja de calculo).</summary>
public static class ExportadorSpotsCsv
{
    /// <summary>Columnas del fichero.</summary>
    public static readonly IReadOnlyList<string> Columnas = ["hora_utc", "indicativo", "frecuencia_khz", "banda", "modo", "origen", "referencia", "nombre", "distancia_km", "rumbo", "necesidades"];

    /// <summary>Genera el CSV.</summary>
    /// <param name="spots">Spots a exportar.</param>
    /// <returns>Texto CSV con cabecera.</returns>
    public static string Generar(IEnumerable<SpotUnificado> spots)
    {
        ArgumentNullException.ThrowIfNull(spots);
        StringBuilder sb = new();
        sb.Append(string.Join(',', Columnas)).Append("\r\n");
        foreach (SpotUnificado s in spots)
        {
            string[] campos =
            [
                s.Hora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                s.Indicativo,
                (s.FrecuenciaHz / 1000.0).ToString("0.###", CultureInfo.InvariantCulture),
                s.Banda ?? string.Empty,
                s.Modo,
                string.Join('+', s.Origenes),
                s.Referencia ?? string.Empty,
                s.Nombre ?? string.Empty,
                s.DistanciaKm?.ToString("0", CultureInfo.InvariantCulture) ?? string.Empty,
                s.RumboGrados?.ToString("0", CultureInfo.InvariantCulture) ?? string.Empty,
                string.Join('+', s.Necesidades)
            ];
            sb.Append(string.Join(',', campos.Select(Escapar))).Append("\r\n");
        }

        return sb.ToString();
    }

    private static string Escapar(string valor)
    {
        string v = valor;
        if (v.Length > 0 && v[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            v = "'" + v;
        }

        return v.Contains(',', StringComparison.Ordinal) || v.Contains('"', StringComparison.Ordinal) || v.Contains('\n', StringComparison.Ordinal) || v.Contains('\r', StringComparison.Ordinal)
            ? "\"" + v.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : v;
    }
}
