using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Resultado de importar un fichero de tema propio.
/// </summary>
/// <param name="Tema">Tema validado, o null si hubo errores.</param>
/// <param name="Errores">Motivos del rechazo ("campo: motivo"); vacia si es valido.</param>
public sealed record ResultadoImportacionTema(DefinicionTema? Tema, IReadOnlyList<string> Errores)
{
    /// <summary>Si la importacion fue correcta.</summary>
    public bool Correcta => Tema is not null && Errores.Count == 0;
}

/// <summary>
/// Exporta e importa un tema como fichero de SOLO DATOS (JSON). Un tema propio no puede llevar codigo ni CSS libre:
/// cada valor es un color <c>#rrggbb</c> validado con formato estricto, el filtro de teselas se elige por nombre entre
/// constantes del codigo, el fichero no supera 64 KB y lleva una suma de control de integridad SHA-256 (detecta
/// ficheros alterados o corruptos; NO es autenticacion de origen). Ademas debe cumplir los pares de contraste AA
/// del catalogo (se rechaza un tema que deje texto ilegible).
/// </summary>
public static partial class ArchivoTemaPropio
{
    /// <summary>Marca de formato del fichero.</summary>
    public const string Formato = "ra-tema";

    /// <summary>Version del formato.</summary>
    public const int VersionFormato = 1;

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex PatronNoAlfanumerico();

    /// <summary>
    /// Serializa un tema a su fichero de intercambio (con suma de control).
    /// </summary>
    /// <param name="tema">Tema a exportar (de catalogo o propio).</param>
    /// <param name="nombre">Nombre visible del tema exportado (si es null se usa el del tema).</param>
    /// <returns>Texto JSON.</returns>
    public static string Exportar(DefinicionTema tema, string? nombre = null)
    {
        ArgumentNullException.ThrowIfNull(tema);
        JsonObject cuerpo = ConstruirCuerpo(tema, string.IsNullOrWhiteSpace(nombre) ? tema.Nombre : nombre.Trim());
        cuerpo["suma"] = CalcularSuma(cuerpo);
        return cuerpo.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Valida un fichero de tema y construye el tema propio. Nunca lanza excepciones por contenido invalido.
    /// </summary>
    /// <param name="json">Contenido del fichero.</param>
    /// <returns>Tema y errores.</returns>
    public static ResultadoImportacionTema Importar(string? json)
    {
        List<string> errores = new();
        if (string.IsNullOrWhiteSpace(json))
        {
            errores.Add("fichero: vacio");
            return new ResultadoImportacionTema(null, errores);
        }

        if (Encoding.UTF8.GetByteCount(json) > ValidadorColor.TamanoMaximoTemaBytes)
        {
            errores.Add("fichero: supera el tamano maximo de 64 KB");
            return new ResultadoImportacionTema(null, errores);
        }

        JsonObject? objeto;
        try
        {
            objeto = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            objeto = null;
        }

        if (objeto is null)
        {
            errores.Add("fichero: no es un objeto JSON valido");
            return new ResultadoImportacionTema(null, errores);
        }

        if (LeerTexto(objeto, "formato") != Formato || LeerEntero(objeto, "version") != VersionFormato)
        {
            errores.Add($"formato: se esperaba '{Formato}' version {VersionFormato}");
            return new ResultadoImportacionTema(null, errores);
        }

        string? sumaDeclarada = LeerTexto(objeto, "suma");
        JsonObject sinSuma = (JsonObject)objeto.DeepClone();
        sinSuma.Remove("suma");
        if (sumaDeclarada is null || !string.Equals(sumaDeclarada, CalcularSuma(sinSuma), StringComparison.OrdinalIgnoreCase))
        {
            errores.Add("suma: la suma de control no coincide (fichero alterado, corrupto o de origen dudoso)");
            return new ResultadoImportacionTema(null, errores);
        }

        string nombre = (LeerTexto(objeto, "nombre") ?? string.Empty).Trim();
        if (nombre.Length is < 1 or > 40 || nombre.Any(char.IsControl))
        {
            errores.Add("nombre: debe tener entre 1 y 40 caracteres sin controles");
        }

        string? esquemaTexto = LeerTexto(objeto, "esquema");
        EsquemaColor esquema = EsquemaColor.Claro;
        if (esquemaTexto == "oscuro")
        {
            esquema = EsquemaColor.Oscuro;
        }
        else if (esquemaTexto != "claro")
        {
            errores.Add("esquema: debe ser 'claro' u 'oscuro'");
        }

        string filtroNombre = LeerTexto(objeto, "filtroTeselas") ?? "ninguno";
        if (!CatalogoTemas.FiltrosPermitidos.TryGetValue(filtroNombre, out string? filtro))
        {
            errores.Add($"filtroTeselas: valor no permitido ({string.Join(", ", CatalogoTemas.FiltrosPermitidos.Keys)})");
            filtro = "none";
        }

        Dictionary<string, string> tokens = new();
        JsonObject? nodoTokens = objeto["tokens"] as JsonObject;
        foreach (string token in NombresToken.Todos)
        {
            string? valor = nodoTokens is null ? null : LeerTexto(nodoTokens, token);
            if (!ValidadorColor.EsHexadecimalEstricto(valor))
            {
                errores.Add($"tokens.{token}: ausente o no es un color #rrggbb");
            }
            else
            {
                tokens[token] = valor!.ToLowerInvariant();
            }
        }

        List<string> series = LeerColores(objeto, "series", errores, PaletaDatos.NumeroDeSeries, PaletaDatos.NumeroDeSeries);
        List<string> waterfall = LeerColores(objeto, "waterfall", errores, PaletaDatos.MinimoParadasWaterfall, PaletaDatos.MaximoParadasWaterfall);

        if (errores.Count > 0)
        {
            return new ResultadoImportacionTema(null, errores);
        }

        string id = RegistroTemasPropios.Prefijo + Normalizar(nombre);
        DefinicionTema tema = new(
            id, "Tema_Propio", nombre, "Tema propio importado.", esquema, false, false, false, 1,
            tokens, new PaletaDatos(series, waterfall, filtro), 1.0, true);

        foreach (ParContraste par in GeneradorDePares.Para(false))
        {
            double razon = CalculadorContraste.Razon(tokens[par.PrimerPlano], tokens[par.Fondo]);
            if (razon < par.RazonMinima)
            {
                errores.Add($"contraste: {par} no se cumple ({razon.ToString("0.0", CultureInfo.InvariantCulture)}:1)");
            }
        }

        return errores.Count > 0 ? new ResultadoImportacionTema(null, errores) : new ResultadoImportacionTema(tema, errores);
    }

    /// <summary>
    /// Convierte un nombre en la parte del identificador (kebab-case, 1 a 32 caracteres).
    /// </summary>
    /// <param name="nombre">Nombre visible.</param>
    /// <returns>Identificador sin prefijo.</returns>
    public static string Normalizar(string nombre)
    {
        ArgumentNullException.ThrowIfNull(nombre);
        string sinAcentos = new(nombre.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray());
        string limpio = PatronNoAlfanumerico().Replace(sinAcentos.ToLowerInvariant(), "-").Trim('-');
        if (limpio.Length == 0)
        {
            limpio = "tema";
        }

        return limpio.Length > 32 ? limpio[..32].TrimEnd('-') : limpio;
    }

    private static JsonObject ConstruirCuerpo(DefinicionTema tema, string nombre)
    {
        JsonObject tokens = new();
        foreach (string token in NombresToken.Todos)
        {
            tokens[token] = tema.Tokens[token];
        }

        string filtro = CatalogoTemas.FiltrosPermitidos.FirstOrDefault(f => f.Value == tema.Datos.FiltroTeselas).Key ?? "ninguno";
        return new JsonObject
        {
            ["formato"] = Formato,
            ["version"] = VersionFormato,
            ["nombre"] = nombre,
            ["esquema"] = tema.Esquema == EsquemaColor.Oscuro ? "oscuro" : "claro",
            ["filtroTeselas"] = filtro,
            ["tokens"] = tokens,
            ["series"] = new JsonArray(tema.Datos.Series.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray()),
            ["waterfall"] = new JsonArray(tema.Datos.Waterfall.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray())
        };
    }

    private static string CalcularSuma(JsonObject cuerpoSinSuma)
    {
        // Forma canonica: serializacion compacta del cuerpo (el orden de las claves es el de construccion).
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(cuerpoSinSuma.ToJsonString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static List<string> LeerColores(JsonObject objeto, string clave, List<string> errores, int minimo, int maximo)
    {
        List<string> colores = new();
        if (objeto[clave] is not JsonArray lista || lista.Count < minimo || lista.Count > maximo)
        {
            string cantidad = minimo == maximo
                ? minimo.ToString(CultureInfo.InvariantCulture)
                : $"{minimo} a {maximo}";
            errores.Add($"{clave}: debe ser una lista de {cantidad} colores");
            return colores;
        }

        foreach (JsonNode? nodo in lista)
        {
            string? valor = nodo is JsonValue v && v.TryGetValue(out string? texto) ? texto : null;
            if (!ValidadorColor.EsHexadecimalEstricto(valor))
            {
                errores.Add($"{clave}: contiene un valor que no es un color #rrggbb");
                break;
            }

            colores.Add(valor!.ToLowerInvariant());
        }

        return colores;
    }

    private static string? LeerTexto(JsonObject objeto, string clave)
    {
        return objeto[clave] is JsonValue v && v.TryGetValue(out string? texto) ? texto : null;
    }

    private static int? LeerEntero(JsonObject objeto, string clave)
    {
        return objeto[clave] is JsonValue v && v.TryGetValue(out int numero) ? numero : null;
    }
}
