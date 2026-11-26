using System.Globalization;
using System.Text.RegularExpressions;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Interoperabilidad;

/// <summary>Resultado de cargar un fichero de prefijos.</summary>
/// <param name="Tabla">Tabla construida, o null si el fichero no es valido.</param>
/// <param name="Error">Motivo (con la linea) si no es valido.</param>
/// <param name="Entidades">Numero de entidades leidas.</param>
public sealed record ResultadoCargaPrefijos(TablaPrefijos? Tabla, string? Error, int Entidades);

/// <summary>
/// Lee un fichero de prefijos estandar en formato cty.dat (Country File de AD1C): una linea por entidad con nombre, zona CQ,
/// zona ITU, continente, latitud, longitud (positiva al oeste), desfase horario y prefijo principal, seguida de la lista de
/// prefijos e indicativos exactos (con <c>=</c>) y sus excepciones <c>(zona CQ)</c>, <c>[zona ITU]</c>, <c>{continente}</c>, <c>&lt;lat/lon&gt;</c>
/// y <c>~desfase~</c>. Formato conocido de la documentacion publica del fichero; sin verificar contra una copia real del fichero
/// actual en esta sesion (ver PENDIENTES.md). Un fichero dañado nunca sustituye a la tabla anterior.
/// </summary>
public static class CargadorPrefijos
{
    /// <summary>Tamano maximo aceptado del fichero (el cty.dat completo ronda 600 KB).</summary>
    public const int MaximoBytes = 5 * 1024 * 1024;

    private static readonly Regex _version = new(@"^VER(\d{8})$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex _excepcion = new(@"\((\d+)\)|\[(\d+)\]|\{([A-Za-z]{2})\}|<[^>]*>|~[^~]*~", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex _nombreDeIndicativo = new(@"^[A-Z0-9/]{1,20}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Carga el fichero.</summary>
    /// <param name="texto">Contenido del fichero.</param>
    /// <param name="versionPorDefecto">Version a mostrar si el fichero no trae una (por ejemplo su fecha).</param>
    /// <param name="entidadesMinimas">Minimo de entidades para considerarlo valido (un cty.dat real tiene mas de 300).</param>
    public static ResultadoCargaPrefijos Cargar(string texto, string versionPorDefecto, int entidadesMinimas = 50)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new ResultadoCargaPrefijos(null, "el fichero esta vacio", 0);
        }

        if (texto.Length > MaximoBytes)
        {
            return new ResultadoCargaPrefijos(null, "el fichero es demasiado grande", 0);
        }

        Dictionary<string, ResultadoEntidad> exactos = new(StringComparer.Ordinal);
        Dictionary<string, ResultadoEntidad> prefijos = new(StringComparer.Ordinal);
        string version = versionPorDefecto;
        string[] lineas = texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int entidades = 0;
        int indice = 0;

        try
        {
            while (indice < lineas.Length)
            {
                string linea = lineas[indice];
                if (string.IsNullOrWhiteSpace(linea))
                {
                    indice++;
                    continue;
                }

                if (char.IsWhiteSpace(linea[0]))
                {
                    throw new FormatException($"linea {indice + 1}: la lista de prefijos no sigue a una entidad");
                }

                int numeroLinea = indice + 1;
                string[] campos = linea.Split(':');
                if (campos.Length < 8)
                {
                    throw new FormatException($"linea {numeroLinea}: se esperaban 8 campos separados por dos puntos");
                }

                string nombre = campos[0].Trim();
                if (!int.TryParse(campos[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int zonaCq) || zonaCq is < 1 or > 40)
                {
                    throw new FormatException($"linea {numeroLinea}: zona CQ no valida");
                }

                if (!int.TryParse(campos[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int zonaItu) || zonaItu is < 1 or > 90)
                {
                    throw new FormatException($"linea {numeroLinea}: zona ITU no valida");
                }

                string continente = campos[3].Trim().ToUpperInvariant();
                if (continente.Length != 2)
                {
                    throw new FormatException($"linea {numeroLinea}: continente no valido");
                }

                if (!double.TryParse(campos[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double latitud) ||
                    !double.TryParse(campos[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double longitudOeste) ||
                    Math.Abs(latitud) > 90 || Math.Abs(longitudOeste) > 180)
                {
                    throw new FormatException($"linea {numeroLinea}: coordenadas no validas");
                }

                string principal = campos[7].Trim().TrimStart('*').ToUpperInvariant();
                if (!_nombreDeIndicativo.IsMatch(principal))
                {
                    throw new FormatException($"linea {numeroLinea}: prefijo principal no valido");
                }

                // Lista de prefijos: lineas siguientes hasta el punto y coma.
                List<string> alias = new();
                indice++;
                bool cerrada = false;
                while (indice < lineas.Length && !cerrada)
                {
                    string continuacion = lineas[indice].Trim();
                    indice++;
                    if (continuacion.Length == 0)
                    {
                        continue;
                    }

                    if (continuacion.EndsWith(';'))
                    {
                        continuacion = continuacion[..^1];
                        cerrada = true;
                    }

                    alias.AddRange(continuacion.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }

                if (!cerrada)
                {
                    throw new FormatException($"linea {numeroLinea}: la lista de prefijos de {nombre} no termina en punto y coma");
                }

                entidades++;
                EntidadDxcc entidad = CrearEntidad(nombre, principal, continente, zonaCq, zonaItu, latitud, -longitudOeste, entidades);
                RegistrarEntidad(entidad, principal, alias, exactos, prefijos, ref version);
            }
        }
        catch (FormatException ex)
        {
            return new ResultadoCargaPrefijos(null, ex.Message, entidades);
        }

        if (entidades < entidadesMinimas)
        {
            return new ResultadoCargaPrefijos(null, $"solo se encontraron {entidades} entidades (se esperaban al menos {entidadesMinimas})", entidades);
        }

        return new ResultadoCargaPrefijos(new TablaPrefijos(version, exactos, prefijos), null, entidades);
    }

    private static EntidadDxcc CrearEntidad(string nombre, string principal, string continente, int zonaCq, int zonaItu, double latitud, double longitud, int orden)
    {
        EntidadDxcc? delCatalogo = CatalogoDxcc.ObtenerPorPrefijo(principal);
        int numero = delCatalogo is not null && string.Equals(delCatalogo.Prefijo, principal, StringComparison.OrdinalIgnoreCase)
            ? delCatalogo.Numero
            : 10_000 + orden;
        return new EntidadDxcc(numero, nombre, principal, continente, zonaCq, zonaItu, latitud, Math.Clamp(longitud, -180, 180), false);
    }

    private static void RegistrarEntidad(
        EntidadDxcc entidad,
        string principal,
        List<string> alias,
        Dictionary<string, ResultadoEntidad> exactos,
        Dictionary<string, ResultadoEntidad> prefijos,
        ref string version)
    {
        bool multizona = alias.Any(a => ZonaDeExcepcion(a) is int zona && zona != entidad.ZonaCq);

        prefijos[principal] = new ResultadoEntidad(entidad, entidad.ZonaCq, entidad.ZonaItu, entidad.Continente, !multizona, "prefijos");

        foreach (string token in alias)
        {
            bool esExacto = token.StartsWith('=');
            string limpio = _excepcion.Replace(esExacto ? token[1..] : token, string.Empty).Trim().ToUpperInvariant();
            if (limpio.Length == 0)
            {
                continue;
            }

            Match v = _version.Match(limpio);
            if (v.Success)
            {
                version = v.Groups[1].Value[..4] + "-" + v.Groups[1].Value.Substring(4, 2) + "-" + v.Groups[1].Value.Substring(6, 2);
                continue;
            }

            if (!_nombreDeIndicativo.IsMatch(limpio))
            {
                throw new FormatException($"prefijo no valido en la entidad {entidad.Nombre}");
            }

            int? zonaCq = ZonaDeExcepcion(token);
            int? zonaItu = ItuDeExcepcion(token);
            string? continente = ContinenteDeExcepcion(token);
            bool zonaSegura = esExacto || zonaCq.HasValue || !multizona;
            ResultadoEntidad resultado = new(
                entidad,
                zonaCq ?? entidad.ZonaCq,
                zonaItu ?? entidad.ZonaItu,
                continente ?? entidad.Continente,
                zonaSegura,
                "prefijos");

            if (esExacto)
            {
                exactos[limpio] = resultado;
            }
            else
            {
                prefijos[limpio] = resultado;
            }
        }
    }

    private static int? ZonaDeExcepcion(string token)
    {
        Match m = Regex.Match(token, @"\((\d+)\)", RegexOptions.CultureInvariant);
        return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int z) && z is >= 1 and <= 40 ? z : null;
    }

    private static int? ItuDeExcepcion(string token)
    {
        Match m = Regex.Match(token, @"\[(\d+)\]", RegexOptions.CultureInvariant);
        return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int z) && z is >= 1 and <= 90 ? z : null;
    }

    private static string? ContinenteDeExcepcion(string token)
    {
        Match m = Regex.Match(token, @"\{([A-Za-z]{2})\}", RegexOptions.CultureInvariant);
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
    }
}

/// <summary>Carga y aplica la tabla de prefijos elegida por el usuario sobre el proveedor de resolucion de entidades.</summary>
public sealed class ServicioTablaPrefijos
{
    private readonly ProveedorResolutorEntidades _proveedor;
    private readonly object _candado = new();
    private string? _ruta;
    private int _entidades;

    /// <summary>Crea el servicio.</summary>
    /// <param name="proveedor">Proveedor del resolutor de entidades.</param>
    public ServicioTablaPrefijos(ProveedorResolutorEntidades proveedor)
    {
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
    }

    /// <summary>Version de la tabla en uso (null si se usa el catalogo interno).</summary>
    public string? Version => _proveedor.VersionTabla;

    /// <summary>Entidades de la tabla cargada.</summary>
    public int Entidades
    {
        get
        {
            lock (_candado)
            {
                return _entidades;
            }
        }
    }

    /// <summary>Ruta del fichero cargado.</summary>
    public string? Ruta
    {
        get
        {
            lock (_candado)
            {
                return _ruta;
            }
        }
    }

    /// <summary>Carga un fichero; si es valido sustituye la tabla, si no conserva la anterior y devuelve el motivo.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="ct">Cancelacion.</param>
    public async Task<ResultadoCargaPrefijos> CargarAsync(string ruta, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
        {
            return new ResultadoCargaPrefijos(null, "no se encuentra el fichero", 0);
        }

        FileInfo info = new(ruta);
        if (info.Length > CargadorPrefijos.MaximoBytes)
        {
            return new ResultadoCargaPrefijos(null, "el fichero es demasiado grande", 0);
        }

        string texto = await File.ReadAllTextAsync(ruta, ct).ConfigureAwait(false);
        ResultadoCargaPrefijos resultado = CargadorPrefijos.Cargar(texto, info.LastWriteTimeUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return Aplicar(resultado, ruta);
    }

    /// <summary>Aplica un resultado de carga ya hecho.</summary>
    /// <param name="resultado">Resultado de la carga.</param>
    /// <param name="ruta">Ruta de origen.</param>
    public ResultadoCargaPrefijos Aplicar(ResultadoCargaPrefijos resultado, string? ruta)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        if (resultado.Tabla is null)
        {
            return resultado;
        }

        _proveedor.Establecer(new ResolutorEntidadesPrefijos(resultado.Tabla, _proveedor.Respaldo));
        lock (_candado)
        {
            _ruta = ruta;
            _entidades = resultado.Entidades;
        }

        return resultado;
    }

    /// <summary>Vuelve al catalogo interno.</summary>
    public void Restablecer()
    {
        _proveedor.Restablecer();
        lock (_candado)
        {
            _ruta = null;
            _entidades = 0;
        }
    }
}
