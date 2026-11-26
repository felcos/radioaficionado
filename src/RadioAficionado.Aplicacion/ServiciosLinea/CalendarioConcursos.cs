using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.Contests;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Enlaza el nombre de un concurso del calendario con un tipo soportado por el modo concurso.</summary>
public static class MapeadorConcursos
{
    /// <summary>Busca el tipo soportado.</summary>
    /// <param name="nombre">Nombre del concurso.</param>
    /// <returns>Tipo o nulo si el modo concurso no lo soporta.</returns>
    public static TipoContest? Mapear(string? nombre)
    {
        string n = (nombre ?? string.Empty).ToUpperInvariant();
        if (n.Contains("CQ WW") && n.Contains("RTTY"))
        {
            return TipoContest.CqWwRtty;
        }

        if (n.Contains("CQ WW"))
        {
            return TipoContest.CqWw;
        }

        if (n.Contains("CQ WPX") && !n.Contains("RTTY") && !n.Contains("VHF"))
        {
            return TipoContest.CqWpx;
        }

        if (n.Contains("ARRL INTERNATIONAL DX") || n.Contains("ARRL DX"))
        {
            return TipoContest.ArrlDx;
        }

        if (n.Contains("FIELD DAY") && n.Contains("ARRL"))
        {
            return TipoContest.ArrlFieldDay;
        }

        if (n.Contains("IARU HF"))
        {
            return TipoContest.IaruHf;
        }

        if (n.Contains("WAE"))
        {
            return TipoContest.WaeEurope;
        }

        if (n.Contains("ALL ASIAN"))
        {
            return TipoContest.AllAsian;
        }

        if (n.Contains("JIDX"))
        {
            return TipoContest.Jidx;
        }

        if (n.Contains("SWEEPSTAKES"))
        {
            return TipoContest.ArrlSweepstakes;
        }

        if (n.Contains("ARRL 10"))
        {
            return TipoContest.Arrl10m;
        }

        if (n.Contains("ARRL 160"))
        {
            return TipoContest.Arrl160m;
        }

        if (n.Contains("OCEANIA"))
        {
            return TipoContest.OceaniaDx;
        }

        return null;
    }
}

/// <summary>Genera ficheros de calendario universal (iCalendar) con horas en UTC.</summary>
public static class GeneradorIcalendario
{
    /// <summary>Genera el fichero.</summary>
    /// <param name="concursos">Concursos a exportar.</param>
    /// <param name="ahora">Hora de generacion (DTSTAMP).</param>
    /// <returns>Texto con saltos CRLF.</returns>
    public static string Generar(IEnumerable<EntradaCalendarioConcurso> concursos, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(concursos);
        StringBuilder sb = new();
        Linea(sb, "BEGIN:VCALENDAR");
        Linea(sb, "VERSION:2.0");
        Linea(sb, "PRODID:-//RadioAficionado//Servicios en linea//ES");
        Linea(sb, "CALSCALE:GREGORIAN");
        Linea(sb, "METHOD:PUBLISH");
        foreach (EntradaCalendarioConcurso c in concursos)
        {
            Linea(sb, "BEGIN:VEVENT");
            Linea(sb, "UID:" + Limpiar(c.Id) + "@radioaficionado.local");
            Linea(sb, "DTSTAMP:" + Fecha(ahora));
            Linea(sb, "DTSTART:" + Fecha(c.InicioUtc));
            Linea(sb, "DTEND:" + Fecha(c.FinUtc));
            Linea(sb, "SUMMARY:" + Escapar(c.Nombre));
            string detalle = (c.Bandas.Count > 0 ? "Bandas: " + string.Join(", ", c.Bandas) + ". " : string.Empty)
                + (c.Modos.Count > 0 ? "Modos: " + string.Join(", ", c.Modos) + ". " : string.Empty)
                + "Fuente: " + c.Fuente + ".";
            Linea(sb, "DESCRIPTION:" + Escapar(detalle));
            if (!string.IsNullOrWhiteSpace(c.UrlReglas))
            {
                Linea(sb, "URL:" + Limpiar(c.UrlReglas));
            }

            Linea(sb, "END:VEVENT");
        }

        Linea(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    private static string Fecha(DateTimeOffset t) => t.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Limpiar(string s) => s.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);

    private static string Escapar(string s) => Limpiar(s).Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal);

    private static void Linea(StringBuilder sb, string texto)
    {
        // Plegado a 75 octetos (RFC 5545): las continuaciones empiezan con un espacio.
        byte[] bytes = Encoding.UTF8.GetBytes(texto);
        if (bytes.Length <= 75)
        {
            sb.Append(texto).Append("\r\n");
            return;
        }

        StringBuilder actual = new();
        int octetos = 0;
        bool primera = true;
        foreach (Rune r in texto.EnumerateRunes())
        {
            int n = r.Utf8SequenceLength;
            int limite = primera ? 75 : 74;
            if (octetos + n > limite)
            {
                sb.Append(primera ? string.Empty : " ").Append(actual).Append("\r\n");
                actual.Clear();
                octetos = 0;
                primera = false;
            }

            actual.Append(r.ToString());
            octetos += n;
        }

        if (actual.Length > 0)
        {
            sb.Append(primera ? string.Empty : " ").Append(actual).Append("\r\n");
        }
    }
}

/// <summary>Filtro del calendario.</summary>
/// <param name="Dias">Horizonte en dias (60 por defecto).</param>
/// <param name="Modo">Modo (CW, SSB, RTTY, DIGI...), nulo = cualquiera.</param>
/// <param name="Banda">Banda (por ejemplo 20m), nulo = cualquiera.</param>
/// <param name="SoloFavoritos">Solo favoritos.</param>
public sealed record FiltroCalendario(int Dias = 60, string? Modo = null, string? Banda = null, bool SoloFavoritos = false);

/// <summary>Estado de la ultima actualizacion del calendario.</summary>
/// <param name="ObtenidoEn">Fecha de la copia usada.</param>
/// <param name="DeCopia">true si se muestra la ultima copia porque la fuente no respondio.</param>
/// <param name="Motivo">Motivo si no se pudo actualizar (clave estable).</param>
/// <param name="Total">Concursos conocidos.</param>
public sealed record EstadoCalendario(DateTimeOffset? ObtenidoEn, bool DeCopia, string? Motivo, int Total);

/// <summary>Recordatorio de un concurso favorito.</summary>
/// <param name="Concurso">Concurso.</param>
/// <param name="Plazo">Plazo alcanzado (horas antes).</param>
public sealed record RecordatorioConcurso(EntradaCalendarioConcurso Concurso, int Plazo);

/// <summary>
/// Calendario de concursos: descarga con cadena de fuentes y ultima copia, filtros, favoritos, recordatorios y exportacion.
/// </summary>
public sealed class ServicioCalendarioConcursos
{
    private readonly IReadOnlyList<IClienteCalendarioConcursos> _fuentes;
    private readonly ICopiaLocal<List<EntradaCalendarioConcurso>> _copia;
    private readonly ICopiaLocal<List<string>> _favoritosCopia;
    private readonly EjecutorFuente _ejecutor;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private readonly HashSet<string> _favoritos = new(StringComparer.Ordinal);
    private readonly HashSet<string> _avisados = new(StringComparer.Ordinal);
    private List<EntradaCalendarioConcurso> _entradas = [];
    private DateTimeOffset? _obtenidoEn;
    private DateTimeOffset _ultimoIntento = DateTimeOffset.MinValue;
    private bool _deCopia;
    private string? _motivo;
    private bool _cargado;

    /// <summary>Crea el servicio.</summary>
    /// <param name="fuentes">Clientes del calendario por orden (principal y alternativa).</param>
    /// <param name="copia">Ultima copia del calendario.</param>
    /// <param name="favoritosCopia">Almacen de favoritos.</param>
    /// <param name="ejecutor">Ejecutor con guardas.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioCalendarioConcursos(IEnumerable<IClienteCalendarioConcursos> fuentes, ICopiaLocal<List<EntradaCalendarioConcurso>> copia, ICopiaLocal<List<string>> favoritosCopia, EjecutorFuente ejecutor, IConfiguracionServiciosLinea configuracion, TimeProvider reloj)
    {
        _fuentes = (fuentes ?? throw new ArgumentNullException(nameof(fuentes))).ToList();
        _copia = copia ?? throw new ArgumentNullException(nameof(copia));
        _favoritosCopia = favoritosCopia ?? throw new ArgumentNullException(nameof(favoritosCopia));
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Carga la copia local y los favoritos (idempotente).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CargarAsync(CancellationToken ct = default)
    {
        if (_cargado)
        {
            return;
        }

        (List<EntradaCalendarioConcurso> Datos, DateTimeOffset GuardadoEn)? c = await _copia.CargarAsync(ct).ConfigureAwait(false);
        (List<string> Datos, DateTimeOffset GuardadoEn)? f = await _favoritosCopia.CargarAsync(ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            if (c is not null)
            {
                _entradas = c.Value.Datos;
                _obtenidoEn = c.Value.GuardadoEn;
                _deCopia = true;
            }

            if (f is not null)
            {
                foreach (string id in f.Value.Datos)
                {
                    _favoritos.Add(id);
                }
            }

            _cargado = true;
        }
    }

    /// <summary>Actualiza el calendario (como minimo cada IntervaloCalendarioHoras salvo que se fuerce).</summary>
    /// <param name="forzar">true para ignorar el intervalo minimo (sigue sujeto al tope diario).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado tras actualizar.</returns>
    public async Task<EstadoCalendario> ActualizarAsync(bool forzar = false, CancellationToken ct = default)
    {
        await CargarAsync(ct).ConfigureAwait(false);
        DateTimeOffset ahora = _reloj.GetUtcNow();
        TimeSpan minimo = TimeSpan.FromHours(_configuracion.Actual.IntervaloCalendarioHoras);
        lock (_bloqueo)
        {
            if (!forzar && ahora - _ultimoIntento < minimo)
            {
                return Estado();
            }

            _ultimoIntento = ahora;
        }

        string? ultimoMotivo = "sin_fuentes";
        foreach (IClienteCalendarioConcursos fuente in _fuentes)
        {
            RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> r = await _ejecutor.EjecutarAsync(FuenteServicioLinea.Calendario, fuente.ObtenerAsync, ct).ConfigureAwait(false);
            if (r.Resultado == ResultadoFuente.Ok && r.Datos is not null)
            {
                List<EntradaCalendarioConcurso> nuevas = r.Datos.Select(e => e with { TipoModoConcurso = e.TipoModoConcurso ?? MapeadorConcursos.Mapear(e.Nombre) }).ToList();
                lock (_bloqueo)
                {
                    _entradas = nuevas;
                    _obtenidoEn = ahora;
                    _deCopia = false;
                    _motivo = null;
                }

                await _copia.GuardarAsync(nuevas, ahora, ct).ConfigureAwait(false);
                return Estado();
            }

            ultimoMotivo = r.Mensaje ?? r.Resultado.ToString();
            if (r.Resultado is ResultadoFuente.NoDisponible or ResultadoFuente.Limitado)
            {
                break;
            }
        }

        lock (_bloqueo)
        {
            _deCopia = true;
            _motivo = ultimoMotivo;
        }

        return Estado();
    }

    /// <summary>Estado actual (fecha de la copia y si es copia).</summary>
    /// <returns>Estado.</returns>
    public EstadoCalendario Estado()
    {
        lock (_bloqueo)
        {
            return new EstadoCalendario(_obtenidoEn, _deCopia, _motivo, _entradas.Count);
        }
    }

    /// <summary>Lista los concursos que cumplen el filtro, ordenados por inicio.</summary>
    /// <param name="filtro">Filtro.</param>
    /// <returns>Concursos que no han terminado y empiezan dentro del horizonte.</returns>
    public IReadOnlyList<EntradaCalendarioConcurso> Listar(FiltroCalendario? filtro = null)
    {
        FiltroCalendario f = filtro ?? new FiltroCalendario();
        DateTimeOffset ahora = _reloj.GetUtcNow();
        DateTimeOffset limite = ahora.AddDays(f.Dias <= 0 ? 60 : f.Dias);
        lock (_bloqueo)
        {
            return _entradas
                .Where(e => e.FinUtc >= ahora && e.InicioUtc <= limite)
                .Where(e => string.IsNullOrWhiteSpace(f.Modo) || e.Modos.Count == 0 || e.Modos.Contains(f.Modo!, StringComparer.OrdinalIgnoreCase))
                .Where(e => string.IsNullOrWhiteSpace(f.Banda) || e.Bandas.Count == 0 || e.Bandas.Contains(f.Banda!, StringComparer.OrdinalIgnoreCase))
                .Where(e => !f.SoloFavoritos || _favoritos.Contains(e.Id))
                .OrderBy(e => e.InicioUtc)
                .ToList();
        }
    }

    /// <summary>Ids de los favoritos.</summary>
    /// <returns>Favoritos.</returns>
    public IReadOnlyCollection<string> Favoritos()
    {
        lock (_bloqueo)
        {
            return _favoritos.ToList();
        }
    }

    /// <summary>Marca o desmarca un favorito y lo guarda.</summary>
    /// <param name="id">Concurso.</param>
    /// <param name="favorito">Nuevo estado.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task MarcarFavoritoAsync(string id, bool favorito, CancellationToken ct = default)
    {
        List<string> lista;
        lock (_bloqueo)
        {
            if (favorito)
            {
                _favoritos.Add(id);
            }
            else
            {
                _favoritos.Remove(id);
            }

            lista = _favoritos.ToList();
        }

        await _favoritosCopia.GuardarAsync(lista, _reloj.GetUtcNow(), ct).ConfigureAwait(false);
    }

    /// <summary>Recordatorios pendientes: favoritos que empiezan dentro de un plazo (24 h y 1 h por defecto), una sola vez por plazo.</summary>
    /// <returns>Recordatorios a lanzar ahora.</returns>
    public IReadOnlyList<RecordatorioConcurso> ObtenerRecordatorios()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        List<int> plazos = _configuracion.Actual.RecordatoriosHoras.OrderBy(p => p).ToList();
        List<RecordatorioConcurso> salida = [];
        lock (_bloqueo)
        {
            foreach (EntradaCalendarioConcurso e in _entradas.Where(x => _favoritos.Contains(x.Id) && x.InicioUtc > ahora))
            {
                TimeSpan falta = e.InicioUtc - ahora;
                List<int> aplicables = plazos.Where(p => falta <= TimeSpan.FromHours(p)).ToList();
                if (aplicables.Count == 0)
                {
                    continue;
                }

                int menor = aplicables[0];
                string clave = e.Id + "|" + menor.ToString(CultureInfo.InvariantCulture);
                if (_avisados.Contains(clave))
                {
                    continue;
                }

                foreach (int p in aplicables)
                {
                    _avisados.Add(e.Id + "|" + p.ToString(CultureInfo.InvariantCulture));
                }

                salida.Add(new RecordatorioConcurso(e, menor));
            }
        }

        return salida;
    }

    /// <summary>Exporta a iCalendar los concursos indicados (todos los visibles si no se indica ninguno).</summary>
    /// <param name="ids">Ids seleccionados (nulo = los del filtro).</param>
    /// <param name="filtro">Filtro si no hay ids.</param>
    /// <returns>Texto iCalendar en UTC.</returns>
    public string Exportar(IReadOnlyCollection<string>? ids = null, FiltroCalendario? filtro = null)
    {
        IReadOnlyList<EntradaCalendarioConcurso> origen = Listar(filtro);
        IEnumerable<EntradaCalendarioConcurso> seleccion = ids is { Count: > 0 } ? origen.Where(e => ids.Contains(e.Id)) : origen;
        return GeneradorIcalendario.Generar(seleccion, _reloj.GetUtcNow());
    }
}
