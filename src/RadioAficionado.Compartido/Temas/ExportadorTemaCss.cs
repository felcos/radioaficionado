using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Genera, en tiempo de ejecucion, la hoja de estilo con las variables CSS de cada tema
/// (<c>:root[data-tema="..."]</c>) a partir del catalogo. Es la unica fuente de la hoja de temas:
/// no hay ficheros CSS de colores escritos a mano. Solo emite valores que pasan
/// <see cref="ValidadorColor"/>, de modo que un tema (propio o importado) nunca puede inyectar CSS.
/// </summary>
public static partial class ExportadorTemaCss
{
    /// <summary>Prefijo de las variables CSS de tema.</summary>
    public const string PrefijoVariable = "--tema-";

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronIdentificador();

    private static readonly Lazy<string> _hojaDelCatalogo = new(() => Exportar(CatalogoTemas.Todos));

    /// <summary>
    /// Hoja de estilo completa del catalogo base (temas + puente de Bootstrap + accesibilidad). Se calcula una vez.
    /// </summary>
    public static string HojaDelCatalogo => _hojaDelCatalogo.Value;

    /// <summary>
    /// Version de contenido de la hoja del catalogo (huella corta), para ETag y cache.
    /// </summary>
    public static string VersionDelCatalogo => CalcularVersion(HojaDelCatalogo);

    /// <summary>
    /// Calcula una huella corta (8 hex) de un texto.
    /// </summary>
    /// <param name="contenido">Texto a resumir.</param>
    /// <returns>Huella SHA-256 truncada.</returns>
    public static string CalcularVersion(string contenido)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(contenido));
        return Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
    }

    /// <summary>
    /// Exporta una lista de temas a una hoja de estilo con variables CSS.
    /// </summary>
    /// <param name="temas">Temas a exportar.</param>
    /// <returns>Texto CSS.</returns>
    /// <exception cref="ArgumentException">Si algun identificador o color no es valido (nunca se emite CSS sin validar).</exception>
    public static string Exportar(IEnumerable<DefinicionTema> temas)
    {
        ArgumentNullException.ThrowIfNull(temas);
        StringBuilder css = new();
        css.AppendLine("/* Generado por ExportadorTemaCss a partir de CatalogoTemas. No editar a mano. */");
        AgregarTemas(css, temas, true);
        css.AppendLine();
        css.Append(RecursosTemas.PuenteBootstrap);
        css.AppendLine();
        css.Append(RecursosTemas.Componentes);
        return css.ToString();
    }

    /// <summary>
    /// Hoja completa: catalogo base mas los temas propios importados (que se anaden al final y nunca pisan a los base).
    /// </summary>
    /// <returns>Texto CSS.</returns>
    public static string HojaConPropios()
    {
        IReadOnlyList<DefinicionTema> propios = RegistroTemasPropios.Todos;
        if (propios.Count == 0)
        {
            return HojaDelCatalogo;
        }

        StringBuilder css = new(HojaDelCatalogo);
        css.AppendLine();
        css.AppendLine("/* Temas propios importados por el usuario (solo datos validados). */");
        AgregarTemas(css, propios, false);
        return css.ToString();
    }

    /// <summary>
    /// Version de contenido de <see cref="HojaConPropios"/> (cambia al importar o quitar un tema propio).
    /// </summary>
    /// <returns>Huella corta.</returns>
    public static string VersionConPropios() => CalcularVersion(HojaConPropios());

    private static void AgregarTemas(StringBuilder css, IEnumerable<DefinicionTema> temas, bool primeroEsPorDefecto)
    {
        bool primero = primeroEsPorDefecto;
        foreach (DefinicionTema tema in temas)
        {
            Validar(tema);
            string selector = primero
                ? $":root[data-tema=\"{tema.Id}\"],\n:root:not([data-tema])"
                : $":root[data-tema=\"{tema.Id}\"]";
            primero = false;

            css.AppendLine(selector + " {");
            css.AppendLine($"  color-scheme: {(tema.Esquema == EsquemaColor.Oscuro ? "dark" : "light")};");
            foreach (string token in NombresToken.Todos)
            {
                string valor = tema.Tokens[token];
                css.AppendLine($"  {PrefijoVariable}{token}: {valor};");
                css.AppendLine($"  {PrefijoVariable}{token}-rgb: {ComoRgb(valor)};");
            }

            for (int i = 0; i < tema.Datos.Series.Count; i++)
            {
                css.AppendLine($"  {PrefijoVariable}dato-{i + 1}: {tema.Datos.Series[i]};");
            }

            css.AppendLine($"  {PrefijoVariable}wf-paradas: {tema.Datos.Waterfall.Count};");
            for (int i = 0; i < tema.Datos.Waterfall.Count; i++)
            {
                css.AppendLine($"  {PrefijoVariable}wf-{i}: {tema.Datos.Waterfall[i]};");
            }

            css.AppendLine($"  {PrefijoVariable}mapa-filtro: {tema.Datos.FiltroTeselas};");
            IReadOnlyList<string> marca = ColoresMarca.Para(tema);
            for (int i = 0; i < ColoresMarca.Nombres.Count; i++)
            {
                css.AppendLine($"  --marca-{ColoresMarca.Nombres[i]}: {marca[i]};");
            }

            if (Math.Abs(tema.EscalaTexto - 1.0) > 0.001)
            {
                // Tema con texto propio mas grande (proyector). El tamano elegido por el usuario (estilo en la raiz) manda sobre este.
                css.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  font-size: {Math.Round(tema.EscalaTexto * 100)}%;"));
            }

            css.AppendLine("}");
        }
    }

    /// <summary>
    /// Convierte <c>#rrggbb</c> en la terna "r, g, b" usada por las utilidades de Bootstrap.
    /// </summary>
    /// <param name="color">Color hexadecimal estricto.</param>
    /// <returns>Terna separada por comas.</returns>
    public static string ComoRgb(string color)
    {
        (int rojo, int verde, int azul) = CalculadorContraste.ObtenerComponentes(color);
        return string.Create(CultureInfo.InvariantCulture, $"{rojo}, {verde}, {azul}");
    }

    private static void Validar(DefinicionTema tema)
    {
        if (!PatronIdentificador().IsMatch(tema.Id))
        {
            throw new ArgumentException($"Identificador de tema no valido: '{tema.Id}'.", nameof(tema));
        }

        foreach (string token in NombresToken.Todos)
        {
            if (!tema.Tokens.TryGetValue(token, out string? valor) || !ValidadorColor.EsHexadecimalEstricto(valor))
            {
                throw new ArgumentException($"El token '{token}' del tema '{tema.Id}' no es un color #rrggbb.", nameof(tema));
            }
        }

        foreach (string color in tema.Datos.Series.Concat(tema.Datos.Waterfall))
        {
            if (!ValidadorColor.EsHexadecimalEstricto(color))
            {
                throw new ArgumentException($"Color de datos no valido en el tema '{tema.Id}': '{color}'.", nameof(tema));
            }
        }

        string[] filtrosPermitidos = CatalogoTemas.FiltrosPermitidos.Values.ToArray();
        if (!filtrosPermitidos.Contains(tema.Datos.FiltroTeselas, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Filtro de teselas no permitido en el tema '{tema.Id}'.", nameof(tema));
        }
    }
}
