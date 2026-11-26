using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Aplicacion.Interoperabilidad;

/// <summary>Normaliza un indicativo con prefijo o sufijo de portable al indicativo que determina la entidad.</summary>
public static class NormalizadorPortable
{
    private static readonly HashSet<string> _modificadores = new(StringComparer.Ordinal)
    {
        "P", "M", "MM", "AM", "QRP", "QRPP", "A", "B", "LH", "LGT", "R", "T"
    };

    /// <summary>
    /// Devuelve la parte que determina la entidad: en EA8/DL1ABC y DL1ABC/EA8 es EA8; en EA4ABC/P y W1AW/4 es el indicativo base.
    /// </summary>
    /// <param name="indicativo">Indicativo original.</param>
    public static string ParaEntidad(string indicativo)
    {
        string texto = AnalizadorMensajeCq.LimpiarIndicativo(indicativo ?? string.Empty);
        string[] partes = texto.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length <= 1)
        {
            return partes.Length == 1 ? partes[0] : string.Empty;
        }

        List<string> candidatos = partes.Where(p => !_modificadores.Contains(p) && !p.All(char.IsDigit)).ToList();
        if (candidatos.Count == 0)
        {
            return partes[0];
        }

        if (candidatos.Count == 1)
        {
            return candidatos[0];
        }

        string? prefijo = candidatos.FirstOrDefault(p => !AnalizadorMensajeCq.PareceIndicativo(p) && p.Any(char.IsDigit));
        return prefijo ?? candidatos.OrderByDescending(p => p.Length).First();
    }
}

/// <summary>Resolutor basado en el catalogo DXCC interno. Marca "zona no segura" en las entidades que abarcan varias zonas.</summary>
public sealed class ResolutorEntidadesCatalogo : IResolutorEntidades
{
    // Entidades donde la zona CQ varia dentro del pais (el catalogo solo guarda una): no se afirma "zona nueva".
    private static readonly HashSet<string> _multizona = new(StringComparer.OrdinalIgnoreCase)
    {
        "K", "VE", "UA", "UA9", "BY", "VK", "PY", "LU", "XE", "CE", "JA", "VU"
    };

    /// <inheritdoc />
    public string? VersionTabla => null;

    /// <inheritdoc />
    public ResultadoEntidad Resolver(string indicativo)
    {
        string clave = NormalizadorPortable.ParaEntidad(indicativo);
        if (clave.Length < 2)
        {
            return ResultadoEntidad.Desconocida;
        }

        EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorPrefijo(clave);
        if (entidad is null)
        {
            return ResultadoEntidad.Desconocida;
        }

        bool segura = !_multizona.Contains(entidad.Prefijo);
        return new ResultadoEntidad(entidad, entidad.ZonaCq, entidad.ZonaItu, entidad.Continente, segura, "catalogo");
    }
}

/// <summary>Tabla de prefijos cargada desde un fichero estandar (cty.dat u otro de formato equivalente).</summary>
public sealed class TablaPrefijos
{
    private readonly IReadOnlyDictionary<string, ResultadoEntidad> _exactos;
    private readonly IReadOnlyDictionary<string, ResultadoEntidad> _prefijos;
    private readonly int _longitudMaxima;

    /// <summary>Version o fecha de la tabla, tal como se muestra al usuario.</summary>
    public string Version { get; }

    /// <summary>Numero de prefijos y de indicativos exactos.</summary>
    public int TotalEntradas => _exactos.Count + _prefijos.Count;

    /// <summary>Crea la tabla.</summary>
    /// <param name="version">Version de la tabla.</param>
    /// <param name="exactos">Indicativos exactos.</param>
    /// <param name="prefijos">Prefijos.</param>
    public TablaPrefijos(string version, IReadOnlyDictionary<string, ResultadoEntidad> exactos, IReadOnlyDictionary<string, ResultadoEntidad> prefijos)
    {
        Version = version ?? string.Empty;
        _exactos = exactos ?? throw new ArgumentNullException(nameof(exactos));
        _prefijos = prefijos ?? throw new ArgumentNullException(nameof(prefijos));
        _longitudMaxima = prefijos.Count == 0 ? 0 : prefijos.Keys.Max(k => k.Length);
    }

    /// <summary>Busca el indicativo: primero exacto, despues el prefijo mas largo.</summary>
    /// <param name="indicativoOriginal">Indicativo tal como llega (con modificadores).</param>
    /// <param name="indicativoNormalizado">Parte que determina la entidad.</param>
    public ResultadoEntidad? Buscar(string indicativoOriginal, string indicativoNormalizado)
    {
        string original = AnalizadorMensajeCq.LimpiarIndicativo(indicativoOriginal);
        if (_exactos.TryGetValue(original, out ResultadoEntidad? exacto))
        {
            return exacto;
        }

        if (_exactos.TryGetValue(indicativoNormalizado, out exacto))
        {
            return exacto;
        }

        int longitud = Math.Min(indicativoNormalizado.Length, _longitudMaxima);
        for (int i = longitud; i >= 1; i--)
        {
            if (_prefijos.TryGetValue(indicativoNormalizado[..i], out ResultadoEntidad? resultado))
            {
                return resultado;
            }
        }

        return null;
    }
}

/// <summary>Resolutor que usa una tabla de prefijos y recurre al catalogo si el indicativo no esta en ella.</summary>
public sealed class ResolutorEntidadesPrefijos : IResolutorEntidades
{
    private readonly TablaPrefijos _tabla;
    private readonly IResolutorEntidades _respaldo;

    /// <summary>Crea el resolutor.</summary>
    /// <param name="tabla">Tabla cargada.</param>
    /// <param name="respaldo">Resolutor de respaldo (catalogo).</param>
    public ResolutorEntidadesPrefijos(TablaPrefijos tabla, IResolutorEntidades respaldo)
    {
        _tabla = tabla ?? throw new ArgumentNullException(nameof(tabla));
        _respaldo = respaldo ?? throw new ArgumentNullException(nameof(respaldo));
    }

    /// <inheritdoc />
    public string? VersionTabla => _tabla.Version;

    /// <inheritdoc />
    public ResultadoEntidad Resolver(string indicativo)
    {
        string normalizado = NormalizadorPortable.ParaEntidad(indicativo);
        if (normalizado.Length < 2)
        {
            return ResultadoEntidad.Desconocida;
        }

        ResultadoEntidad? resultado = _tabla.Buscar(indicativo, normalizado);
        return resultado ?? _respaldo.Resolver(indicativo);
    }
}

/// <summary>Resolutor de entidades intercambiable en caliente (catalogo interno o tabla cargada por el usuario).</summary>
public sealed class ProveedorResolutorEntidades : IResolutorEntidades
{
    private IResolutorEntidades _actual;

    /// <summary>Se produce cuando se sustituye el resolutor (el indice debe reconstruirse).</summary>
    public event EventHandler? Cambiado;

    /// <summary>Crea el proveedor con el catalogo interno.</summary>
    public ProveedorResolutorEntidades()
    {
        _actual = new ResolutorEntidadesCatalogo();
    }

    /// <summary>Resolutor de respaldo (siempre el catalogo interno).</summary>
    public IResolutorEntidades Respaldo { get; } = new ResolutorEntidadesCatalogo();

    /// <inheritdoc />
    public string? VersionTabla => Volatile.Read(ref _actual).VersionTabla;

    /// <inheritdoc />
    public ResultadoEntidad Resolver(string indicativo)
    {
        return Volatile.Read(ref _actual).Resolver(indicativo);
    }

    /// <summary>Sustituye el resolutor y avisa del cambio.</summary>
    /// <param name="nuevo">Nuevo resolutor.</param>
    public void Establecer(IResolutorEntidades nuevo)
    {
        ArgumentNullException.ThrowIfNull(nuevo);
        Volatile.Write(ref _actual, nuevo);
        Cambiado?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Vuelve al catalogo interno.</summary>
    public void Restablecer()
    {
        Establecer(Respaldo);
    }
}
