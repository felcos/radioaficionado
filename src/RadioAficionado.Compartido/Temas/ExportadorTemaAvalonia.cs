using System.Globalization;
using System.Text;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Un recurso de color de Avalonia generado desde el catalogo: una clave de pincel
/// (<c>{DynamicResource TemaFondo}</c>), opcionalmente una clave de color
/// (<c>{DynamicResource TemaColorFondo}</c>) y el valor hexadecimal.
/// </summary>
/// <param name="ClaveBrush">Clave del <c>SolidColorBrush</c>.</param>
/// <param name="ClaveColor">Clave del <c>Color</c> (null si solo se publica el pincel).</param>
/// <param name="Hex">Valor <c>#rrggbb</c> o <c>#aarrggbb</c> (formato de Avalonia: alfa primero).</param>
public sealed record RecursoColorAvalonia(string ClaveBrush, string? ClaveColor, string Hex);

/// <summary>
/// Genera, desde <see cref="CatalogoTemas"/>, los recursos de color que consume Avalonia en Escritorio y Movil.
/// No depende de Avalonia (la logica es testeable y compartida): el adaptador de cada aplicacion solo
/// convierte cada <see cref="RecursoColorAvalonia"/> en un <c>SolidColorBrush</c> y un <c>Color</c>.
/// Solo emite valores que pasan <see cref="ValidadorColor"/>: un tema nunca puede inyectar nada que no sea un color.
/// </summary>
public static class ExportadorTemaAvalonia
{
    /// <summary>Prefijo de todas las claves de recursos de tema.</summary>
    public const string Prefijo = "Tema";

    /// <summary>Clave del pincel de acento con 13 % de opacidad (seleccion suave, antiguo <c>#22</c> de alfa).</summary>
    public const string ClaveAcentoVelo = "TemaAcentoVelo";

    /// <summary>Clave del pincel de acento con 20 % de opacidad (cursor encima, antiguo <c>#33</c> de alfa).</summary>
    public const string ClaveAcentoVeloFuerte = "TemaAcentoVeloFuerte";

    /// <summary>Claves antiguas de Escritorio que se conservan como alias del token que las sustituye (Art. 5).</summary>
    public static readonly IReadOnlyDictionary<string, string> AliasHeredadosEscritorio = new Dictionary<string, string>
    {
        ["FondoPanelOscuro"] = NombresToken.FondoHundido,
        ["FondoPanelMedio"] = NombresToken.FondoElevado,
        ["BordeMetalico"] = NombresToken.Borde,
        ["AmbarLed"] = NombresToken.Aviso,
        ["VerdeActivo"] = NombresToken.Correcto,
        ["RojoPtt"] = NombresToken.Error,
        ["TextoApagado"] = NombresToken.TextoTenue,
        ["TextoSec"] = NombresToken.TextoTenue
    };

    /// <summary>
    /// Convierte un token en kebab-case a PascalCase ("fondo-elevado" a "FondoElevado").
    /// </summary>
    /// <param name="token">Nombre del token.</param>
    /// <returns>Nombre en PascalCase.</returns>
    public static string APascal(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        StringBuilder resultado = new();
        foreach (string parte in token.Split('-', StringSplitOptions.RemoveEmptyEntries))
        {
            resultado.Append(char.ToUpperInvariant(parte[0]));
            resultado.Append(parte, 1, parte.Length - 1);
        }

        return resultado.ToString();
    }

    /// <summary>Clave del pincel de un token (<c>TemaFondoElevado</c>).</summary>
    /// <param name="token">Nombre del token.</param>
    /// <returns>Clave de recurso.</returns>
    public static string ClaveBrush(string token) => Prefijo + APascal(token);

    /// <summary>Clave del color de un token (<c>TemaColorFondoElevado</c>).</summary>
    /// <param name="token">Nombre del token.</param>
    /// <returns>Clave de recurso.</returns>
    public static string ClaveColor(string token) => Prefijo + "Color" + APascal(token);

    /// <summary>Clave del pincel de la serie de datos n (1 a 8).</summary>
    /// <param name="numero">Numero de serie, de 1 a 8.</param>
    /// <returns>Clave de recurso.</returns>
    public static string ClaveSerie(int numero) => $"{Prefijo}Serie{numero.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Clave del pincel de la parada n del waterfall (a partir de 0).</summary>
    /// <param name="indice">Indice de parada.</param>
    /// <returns>Clave de recurso.</returns>
    public static string ClaveWaterfall(int indice) => $"{Prefijo}Waterfall{indice.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Traduce un nombre de color que llega de un ViewModel a la clave de recurso que lo contiene:
    /// un token del catalogo (<c>correcto</c>), una serie (<c>serie-3</c>) o una parada de waterfall (<c>wf-0</c>).
    /// </summary>
    /// <param name="nombre">Nombre en kebab-case.</param>
    /// <returns>Clave del pincel o null si el nombre no es valido.</returns>
    public static string? ClaveRecurso(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return null;
        }

        string limpio = nombre.Trim().ToLowerInvariant();
        if (NombresToken.Todos.Contains(limpio))
        {
            return ClaveBrush(limpio);
        }

        if (limpio.StartsWith("serie-", StringComparison.Ordinal)
            && int.TryParse(limpio.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out int serie)
            && serie >= 1 && serie <= PaletaDatos.NumeroDeSeries)
        {
            return ClaveSerie(serie);
        }

        if (limpio.StartsWith("wf-", StringComparison.Ordinal)
            && int.TryParse(limpio.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int parada)
            && parada >= 0 && parada < PaletaDatos.MaximoParadasWaterfall)
        {
            return ClaveWaterfall(parada);
        }

        return null;
    }

    /// <summary>
    /// Nombre de la variante base de Fluent que corresponde al esquema del tema: <c>Light</c> o <c>Dark</c>.
    /// </summary>
    /// <param name="tema">Tema.</param>
    /// <returns>"Light" o "Dark".</returns>
    public static string VarianteFluent(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        return tema.Esquema == EsquemaColor.Oscuro ? "Dark" : "Light";
    }

    /// <summary>
    /// Genera todos los recursos de color de un tema: tokens, series de datos, paradas del waterfall,
    /// velos del acento y alias heredados de Escritorio.
    /// </summary>
    /// <param name="tema">Tema a exportar.</param>
    /// <returns>Recursos en orden estable.</returns>
    /// <exception cref="ArgumentException">Si algun color del tema no es un hexadecimal estricto.</exception>
    public static IReadOnlyList<RecursoColorAvalonia> Exportar(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        List<RecursoColorAvalonia> recursos = new();

        foreach (string token in NombresToken.Todos)
        {
            string valor = Validado(tema.Valor(token), token);
            recursos.Add(new RecursoColorAvalonia(ClaveBrush(token), ClaveColor(token), valor));
        }

        string acento = tema.Valor(NombresToken.Acento);
        recursos.Add(new RecursoColorAvalonia(ClaveAcentoVelo, null, ConAlfa(acento, 0x22)));
        recursos.Add(new RecursoColorAvalonia(ClaveAcentoVeloFuerte, null, ConAlfa(acento, 0x33)));

        for (int i = 0; i < tema.Datos.Series.Count; i++)
        {
            recursos.Add(new RecursoColorAvalonia(ClaveSerie(i + 1), null, Validado(tema.Datos.Series[i], $"serie {i + 1}")));
        }

        for (int i = 0; i < tema.Datos.Waterfall.Count; i++)
        {
            recursos.Add(new RecursoColorAvalonia(ClaveWaterfall(i), null, Validado(tema.Datos.Waterfall[i], $"waterfall {i}")));
        }

        foreach (KeyValuePair<string, string> alias in AliasHeredadosEscritorio)
        {
            recursos.Add(new RecursoColorAvalonia(alias.Key, null, Validado(tema.Valor(alias.Value), alias.Value)));
        }

        return recursos;
    }

    /// <summary>
    /// Anade un canal alfa (formato Avalonia <c>#aarrggbb</c>) a un color <c>#rrggbb</c>.
    /// </summary>
    /// <param name="color">Color hexadecimal estricto.</param>
    /// <param name="alfa">Alfa de 0 a 255.</param>
    /// <returns>Color <c>#aarrggbb</c> en minusculas.</returns>
    public static string ConAlfa(string color, byte alfa)
    {
        string valido = Validado(color, "alfa");
        string rgb = valido[1..7];
        return "#" + alfa.ToString("x2", CultureInfo.InvariantCulture) + rgb.ToLowerInvariant();
    }

    private static string Validado(string valor, string origen)
    {
        if (!ValidadorColor.EsHexadecimalEstricto(valor))
        {
            throw new ArgumentException($"El color de '{origen}' no es un hexadecimal valido.", nameof(valor));
        }

        return valor.ToLowerInvariant();
    }
}
