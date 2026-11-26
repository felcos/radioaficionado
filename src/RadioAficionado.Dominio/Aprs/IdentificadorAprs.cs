using System.Globalization;

namespace RadioAficionado.Dominio.Aprs;

/// <summary>
/// Identificador de una estacion u objeto de APRS: un indicativo base o un nombre libre de APRS (por ejemplo <c>BLN1</c>,
/// <c>NWS-TOR</c>, <c>ANSRVR</c>), mas la variante (SSID, 0 a 15) y la marca de repetido de las rutas. <see cref="ObjetosDeValor.Indicativo"/>
/// NO se modifica: el logbook sigue exigiendo el patron estricto sin guion (la variante solo se admite en APRS).
/// </summary>
/// <param name="Nombre">Nombre base en mayusculas, de 1 a 9 caracteres sin la variante.</param>
/// <param name="Variante">Variante o SSID, de 0 a 15 (0 = sin variante).</param>
/// <param name="Repetido">True si en una ruta lleva la marca de repetido (<c>*</c>).</param>
public sealed record IdentificadorAprs(string Nombre, int Variante = 0, bool Repetido = false)
{
    /// <summary>Longitud maxima del texto de un destinatario de mensaje (9 caracteres, con la variante incluida).</summary>
    public const int LongitudMaximaTexto = 9;

    /// <summary>Texto del identificador sin la marca de repetido: <c>EA4ABC-9</c>, o <c>EA4ABC</c> si la variante es 0.</summary>
    public string Texto => Variante == 0 ? Nombre : Nombre + "-" + Variante.ToString(CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override string ToString() => Texto + (Repetido ? "*" : string.Empty);

    /// <summary>
    /// Interpreta un texto de APRS (<c>EA4ABC-9</c>, <c>BLN3</c>, <c>NWS-TOR</c>, con o sin <c>*</c> final).
    /// </summary>
    /// <param name="texto">Texto a interpretar.</param>
    /// <param name="identificador">Resultado si es valido.</param>
    /// <returns>True si es un nombre valido de APRS (1 a 9 caracteres entre letras, digitos y los signos <c>/ _ -</c>).</returns>
    public static bool TryParse(string? texto, out IdentificadorAprs identificador)
    {
        identificador = new IdentificadorAprs("X");
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        string limpio = texto.Trim();
        bool repetido = false;
        if (limpio.EndsWith('*'))
        {
            repetido = true;
            limpio = limpio[..^1];
        }

        if (limpio.Length is < 1 or > LongitudMaximaTexto)
        {
            return false;
        }

        foreach (char c in limpio)
        {
            bool valido = c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '/' or '_' or '-';
            if (!valido)
            {
                return false;
            }
        }

        int variante = 0;
        string nombre = limpio.ToUpperInvariant();
        int guion = nombre.LastIndexOf('-');
        if (guion > 0 && guion < nombre.Length - 1)
        {
            string cola = nombre[(guion + 1)..];
            if (cola.Length <= 2 && int.TryParse(cola, NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v is >= 0 and <= 15)
            {
                variante = v;
                nombre = nombre[..guion];
            }
        }

        if (nombre.Length == 0 || nombre == "-")
        {
            return false;
        }

        identificador = new IdentificadorAprs(nombre, variante, repetido);
        return true;
    }
}
