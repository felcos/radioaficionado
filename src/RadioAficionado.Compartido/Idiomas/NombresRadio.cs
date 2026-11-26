using System.Reflection;
using System.Text.Json;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Nombres de modos, bandas, categorias de banda y entidades DXCC en el idioma del usuario (PRP i18n-web, Fase 6).
/// Los datos viven en ficheros embebidos <c>nombres-radio-{idioma}.json</c> (solo datos, sin codigo). Cadena de
/// respaldo: idioma pedido, luego ingles, luego el codigo tecnico o el nombre canonico en espanol; nunca se
/// devuelve vacio. Los indicativos y localizadores no pasan por aqui (no se traducen).
/// </summary>
public static class NombresRadio
{
    private static readonly Lazy<IReadOnlyDictionary<string, DatosIdioma>> _datos = new(CargarTodos);

    /// <summary>Conjunto de nombres de un idioma.</summary>
    /// <param name="Modos">Modos y submodos por codigo ADIF.</param>
    /// <param name="Bandas">Bandas por nombre corto (<c>40m</c>, <c>70cm</c>, <c>1_25m</c>).</param>
    /// <param name="CategoriasBanda">Categorias (<c>Hf</c>, <c>Vhf</c>...).</param>
    /// <param name="Entidades">Entidades DXCC por nombre canonico en espanol (el del catalogo).</param>
    /// <param name="Continentes">Continentes por codigo (<c>EU</c>, <c>NA</c>...).</param>
    public sealed record DatosIdioma(
        IReadOnlyDictionary<string, string> Modos,
        IReadOnlyDictionary<string, string> Bandas,
        IReadOnlyDictionary<string, string> CategoriasBanda,
        IReadOnlyDictionary<string, string> Entidades,
        IReadOnlyDictionary<string, string> Continentes);

    /// <summary>Idiomas con fichero de nombres cargado.</summary>
    public static IReadOnlyCollection<string> IdiomasConNombres => _datos.Value.Keys.ToList();

    /// <summary>Datos de un idioma, o null si no tiene fichero.</summary>
    /// <param name="idioma">Codigo de idioma.</param>
    /// <returns>Datos o null.</returns>
    public static DatosIdioma? Datos(string? idioma) =>
        !string.IsNullOrWhiteSpace(idioma) && _datos.Value.TryGetValue(Normalizar(idioma), out DatosIdioma? d) ? d : null;

    /// <summary>Nombre de un modo o submodo (<c>SSB</c>, <c>FT8</c>, <c>DMR</c>).</summary>
    /// <param name="codigoModo">Codigo ADIF del modo.</param>
    /// <param name="idioma">Idioma del usuario.</param>
    /// <returns>Nombre localizado, o el propio codigo si no tiene nombre descriptivo.</returns>
    public static string Modo(string? codigoModo, string? idioma) =>
        Resolver(codigoModo, idioma, d => d.Modos, codigoModo ?? string.Empty);

    /// <summary>Nombre de una banda (<c>40m</c>) en palabras: "40 metros" o "40 meters".</summary>
    /// <param name="banda">Nombre corto (<c>40m</c>) o nombre del enum (<c>Banda40m</c>).</param>
    /// <param name="idioma">Idioma del usuario.</param>
    /// <returns>Nombre localizado, o el nombre corto si no existe.</returns>
    public static string Banda(string? banda, string? idioma)
    {
        string corto = QuitarPrefijoBanda(banda);
        return Resolver(corto, idioma, d => d.Bandas, banda ?? string.Empty);
    }

    /// <summary>Nombre de una categoria de banda (<c>Hf</c>, <c>Vhf</c>).</summary>
    /// <param name="categoria">Nombre de la categoria.</param>
    /// <param name="idioma">Idioma del usuario.</param>
    /// <returns>Nombre localizado, o la propia categoria si no existe.</returns>
    public static string CategoriaBanda(string? categoria, string? idioma) =>
        Resolver(categoria, idioma, d => d.CategoriasBanda, categoria ?? string.Empty);

    /// <summary>Nombre de una entidad DXCC en el idioma del usuario.</summary>
    /// <param name="nombreCanonico">Nombre del catalogo (espanol).</param>
    /// <param name="idioma">Idioma del usuario.</param>
    /// <returns>Nombre localizado, o el canonico si no hay traduccion.</returns>
    public static string Entidad(string? nombreCanonico, string? idioma) =>
        Resolver(nombreCanonico, idioma, d => d.Entidades, nombreCanonico ?? string.Empty);

    /// <summary>Nombre de un continente a partir de su codigo (<c>EU</c>, <c>SA</c>...).</summary>
    /// <param name="codigo">Codigo de continente.</param>
    /// <param name="idioma">Idioma del usuario.</param>
    /// <returns>Nombre localizado, o el propio codigo si no existe.</returns>
    public static string Continente(string? codigo, string? idioma) =>
        Resolver(codigo, idioma, d => d.Continentes, codigo ?? string.Empty);

    private static string QuitarPrefijoBanda(string? banda)
    {
        if (string.IsNullOrWhiteSpace(banda))
        {
            return string.Empty;
        }

        return banda.StartsWith("Banda", StringComparison.Ordinal) ? banda["Banda".Length..] : banda;
    }

    private static string Resolver(string? clave, string? idioma, Func<DatosIdioma, IReadOnlyDictionary<string, string>> tabla, string respaldo)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            return respaldo;
        }

        // Cadena: idioma pedido, ingles, espanol (el catalogo canonico), y por ultimo el respaldo.
        foreach (string codigo in new[] { Normalizar(idioma), "en", IdiomasDisponibles.CodigoPorDefecto })
        {
            if (_datos.Value.TryGetValue(codigo, out DatosIdioma? datos) && tabla(datos).TryGetValue(clave, out string? texto) && !string.IsNullOrWhiteSpace(texto))
            {
                return texto;
            }
        }

        return respaldo;
    }

    private static string Normalizar(string? idioma)
    {
        if (string.IsNullOrWhiteSpace(idioma))
        {
            return IdiomasDisponibles.CodigoPorDefecto;
        }

        int guion = idioma.IndexOfAny(new[] { '-', '_' });
        return (guion > 0 ? idioma[..guion] : idioma).ToLowerInvariant();
    }

    private static IReadOnlyDictionary<string, DatosIdioma> CargarTodos()
    {
        Dictionary<string, DatosIdioma> resultado = new(StringComparer.Ordinal);
        Assembly ensamblado = typeof(NombresRadio).Assembly;
        foreach (string codigo in new[] { "es", "en" })
        {
            using Stream? flujo = ensamblado.GetManifestResourceStream($"RadioAficionado.Compartido.RecursosIdiomas.nombres-radio-{codigo}.json");
            if (flujo is null)
            {
                continue;
            }

            using JsonDocument documento = JsonDocument.Parse(flujo);
            JsonElement raiz = documento.RootElement;
            resultado[codigo] = new DatosIdioma(
                Tabla(raiz, "modos"), Tabla(raiz, "bandas"), Tabla(raiz, "categoriasBanda"), Tabla(raiz, "entidades"), Tabla(raiz, "continentes"));
        }

        return resultado;
    }

    private static Dictionary<string, string> Tabla(JsonElement raiz, string nombre)
    {
        Dictionary<string, string> tabla = new(StringComparer.OrdinalIgnoreCase);
        if (raiz.TryGetProperty(nombre, out JsonElement elemento) && elemento.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in elemento.EnumerateObject())
            {
                tabla[p.Name] = p.Value.GetString() ?? string.Empty;
            }
        }

        return tabla;
    }
}
