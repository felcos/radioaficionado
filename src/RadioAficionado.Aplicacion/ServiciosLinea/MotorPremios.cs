using System.Globalization;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>
/// Motor de premios declarativo: cuenta elementos distintos (islas, prefijos, entidades y zonas, parques, cumbres) segun
/// definiciones versionadas, distinguiendo trabajado de confirmado. Un contacto solo enviado no cuenta como confirmado.
/// </summary>
public sealed class MotorPremios : IMotorPremios
{
    private readonly IReadOnlyList<DefinicionPremio> _definiciones;
    private readonly IReadOnlyCollection<string> _universoIota;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el motor.</summary>
    /// <param name="definiciones">Definiciones de premio.</param>
    /// <param name="reloj">Reloj (ano actual por defecto de los premios anuales).</param>
    /// <param name="universoIota">Referencias IOTA conocidas (para calcular faltantes y total; vacio si no hay catalogo).</param>
    public MotorPremios(IEnumerable<DefinicionPremio> definiciones, TimeProvider reloj, IReadOnlyCollection<string>? universoIota = null)
    {
        _definiciones = (definiciones ?? throw new ArgumentNullException(nameof(definiciones))).ToList();
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _universoIota = universoIota ?? [];
    }

    /// <inheritdoc />
    public IReadOnlyList<DefinicionPremio> Definiciones => _definiciones;

    /// <inheritdoc />
    public IReadOnlyList<ProgresoPremio> Calcular(IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio = null)
    {
        return _definiciones.Select(d => CalcularDefinicion(d, contactos, confirmados, anio)).ToList();
    }

    /// <inheritdoc />
    public ProgresoPremio? Calcular(string id, IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio = null)
    {
        DefinicionPremio? d = _definiciones.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        return d is null ? null : CalcularDefinicion(d, contactos, confirmados, anio);
    }

    private ProgresoPremio CalcularDefinicion(DefinicionPremio d, IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio)
    {
        ArgumentNullException.ThrowIfNull(contactos);
        ArgumentNullException.ThrowIfNull(confirmados);
        int? anioAplicado = d.AnioNatural ? anio ?? _reloj.GetUtcNow().Year : null;
        HashSet<string> trabajados = new(StringComparer.Ordinal);
        HashSet<string> conf = new(StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> porBanda = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<string>> porModo = new(StringComparer.OrdinalIgnoreCase);

        foreach (ContactoPremio c in contactos)
        {
            if (anioAplicado is not null && c.FechaUtc.UtcDateTime.Year != anioAplicado)
            {
                continue;
            }

            bool esConfirmado = confirmados.Contains(c.QsoId);
            foreach (string elemento in Elementos(d.Elemento, c))
            {
                trabajados.Add(elemento);
                if (esConfirmado)
                {
                    conf.Add(elemento);
                }

                if (!string.IsNullOrWhiteSpace(c.Banda))
                {
                    Anotar(porBanda, c.Banda!, elemento);
                }

                if (!string.IsNullOrWhiteSpace(c.Modo))
                {
                    Anotar(porModo, c.Modo, elemento);
                }
            }
        }

        (int? total, List<string> faltantes) = Universo(d.Elemento, trabajados);
        List<UmbralAlcanzado> umbrales = d.Umbrales.OrderBy(u => u).Select(u => new UmbralAlcanzado(u, trabajados.Count >= u, conf.Count >= u)).ToList();
        return new ProgresoPremio(
            d.Id,
            d.Nombre,
            d.Version,
            d.Verificada,
            d.UrlReglas,
            trabajados.Count,
            conf.Count,
            total,
            trabajados.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            conf.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            faltantes,
            umbrales,
            porBanda.ToDictionary(k => k.Key, v => v.Value.Count, StringComparer.OrdinalIgnoreCase),
            porModo.ToDictionary(k => k.Key, v => v.Value.Count, StringComparer.OrdinalIgnoreCase),
            anioAplicado);
    }

    private static void Anotar(Dictionary<string, HashSet<string>> mapa, string clave, string elemento)
    {
        if (!mapa.TryGetValue(clave, out HashSet<string>? set))
        {
            set = new HashSet<string>(StringComparer.Ordinal);
            mapa[clave] = set;
        }

        set.Add(elemento);
    }

    private static IEnumerable<string> Elementos(string tipo, ContactoPremio c)
    {
        switch (tipo.ToLowerInvariant())
        {
            case "iota":
                if (c.Referencias.TryGetValue(TipoReferenciaPremio.Iota, out string? iota))
                {
                    yield return iota;
                }

                break;
            case "pota":
                if (c.Referencias.TryGetValue(TipoReferenciaPremio.Pota, out string? pota))
                {
                    yield return pota;
                }

                break;
            case "sota":
                if (c.Referencias.TryGetValue(TipoReferenciaPremio.Sota, out string? sota))
                {
                    yield return sota;
                }

                break;
            case "wpx":
                string? prefijo = ExtractorPrefijoWpx.Extraer(c.Indicativo);
                if (prefijo is not null)
                {
                    yield return prefijo;
                }

                break;
            case "marathon":
                EntidadDxcc? e = ContextoNecesidadesDesdeContactos.BuscarEntidad(c.Indicativo);
                if (e is { Eliminada: false })
                {
                    yield return "E:" + e.Numero.ToString(CultureInfo.InvariantCulture);
                }

                int? zona = null;
                if (c.Referencias.TryGetValue(TipoReferenciaPremio.ZonaCq, out string? z) && int.TryParse(z, NumberStyles.None, CultureInfo.InvariantCulture, out int zr))
                {
                    zona = zr;
                }

                zona ??= e?.ZonaCq;
                if (zona is >= 1 and <= 40)
                {
                    yield return "Z:" + zona.Value.ToString(CultureInfo.InvariantCulture);
                }

                break;
        }
    }

    private (int? Total, List<string> Faltantes) Universo(string tipo, HashSet<string> trabajados)
    {
        switch (tipo.ToLowerInvariant())
        {
            case "marathon":
                List<string> universo = Enumerable.Range(1, 40).Select(z => "Z:" + z.ToString(CultureInfo.InvariantCulture))
                    .Concat(CatalogoDxcc.ObtenerActivas().Select(e => "E:" + e.Numero.ToString(CultureInfo.InvariantCulture))).ToList();
                return (universo.Count, universo.Where(x => !trabajados.Contains(x)).ToList());
            case "iota" when _universoIota.Count > 0:
                return (_universoIota.Count, _universoIota.Where(x => !trabajados.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList());
            default:
                return (null, []);
        }
    }
}
