using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Aplicacion.Interoperabilidad;

/// <summary>Resultado de analizar el texto de un mensaje de modo digital.</summary>
/// <param name="Origen">Indicativo de la estacion que transmite, si se pudo extraer.</param>
/// <param name="Destinatario">Indicativo al que va dirigido, si procede.</param>
/// <param name="Cuadricula">Cuadricula de 4 o 6 caracteres si el mensaje la lleva.</param>
/// <param name="Cq">Informacion de llamada general.</param>
public sealed record MensajeAnalizado(string? Origen, string? Destinatario, string? Cuadricula, InfoCq Cq);

/// <summary>
/// Analiza mensajes de modos digitales tipo FT8 ("CQ DX EA4ABC IN80", "EA4ABC DL1ABC -10") para extraer indicativos,
/// cuadricula y el modificador de la llamada CQ (DX, POTA, SOTA, TEST, region).
/// </summary>
public static class AnalizadorMensajeCq
{
    private static readonly Regex _indicativo = new(
        @"^(?:[A-Z0-9]{1,4}/)?[A-Z0-9]{1,3}[0-9][A-Z0-9]{0,3}[A-Z](?:/[A-Z0-9]{1,4})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _cuadricula = new(
        @"^[A-R]{2}[0-9]{2}(?:[A-X]{2})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> _noCuadricula = new(StringComparer.Ordinal) { "RR73" };

    /// <summary>Indica si el texto tiene forma de indicativo (admite prefijo y sufijo de portable).</summary>
    /// <param name="texto">Texto a comprobar.</param>
    public static bool PareceIndicativo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        string limpio = LimpiarIndicativo(texto);
        return limpio.Length is >= 3 and <= 14 && _indicativo.IsMatch(limpio);
    }

    /// <summary>Indica si el texto es una cuadricula Maidenhead de 4 o 6 caracteres (excluye "RR73").</summary>
    /// <param name="texto">Texto a comprobar.</param>
    public static bool EsCuadricula(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        string mayus = texto.Trim().ToUpperInvariant();
        return !_noCuadricula.Contains(mayus) && _cuadricula.IsMatch(mayus);
    }

    /// <summary>Quita los signos de los indicativos con hash de FT8 (&lt;EA4ABC&gt;).</summary>
    /// <param name="texto">Indicativo con o sin signos.</param>
    public static string LimpiarIndicativo(string texto)
    {
        return texto.Trim().Trim('<', '>').ToUpperInvariant();
    }

    /// <summary>Analiza solo la parte de llamada CQ de un mensaje.</summary>
    /// <param name="texto">Texto del mensaje.</param>
    public static InfoCq AnalizarCq(string? texto)
    {
        return Analizar(texto).Cq;
    }

    /// <summary>Analiza un mensaje completo.</summary>
    /// <param name="texto">Texto del mensaje decodificado.</param>
    public static MensajeAnalizado Analizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new MensajeAnalizado(null, null, null, InfoCq.NoEsCq);
        }

        string[] partes = texto.Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0)
        {
            return new MensajeAnalizado(null, null, null, InfoCq.NoEsCq);
        }

        if (partes[0] is "CQ" or "QRZ")
        {
            return AnalizarLlamadaGeneral(partes);
        }

        string? destinatario = null;
        string? origen = null;
        string? cuadricula = null;

        if (partes.Length >= 2 && PareceIndicativo(partes[0]) && PareceIndicativo(partes[1]))
        {
            destinatario = LimpiarIndicativo(partes[0]);
            origen = LimpiarIndicativo(partes[1]);
        }
        else if (partes.Length >= 2 && partes[0].StartsWith('<') && PareceIndicativo(partes[1]))
        {
            origen = LimpiarIndicativo(partes[1]);
        }

        if (partes.Length >= 3 && EsCuadricula(partes[2]))
        {
            cuadricula = partes[2];
        }

        return new MensajeAnalizado(origen, destinatario, cuadricula, InfoCq.NoEsCq);
    }

    private static MensajeAnalizado AnalizarLlamadaGeneral(string[] partes)
    {
        ModificadorCq modificador = ModificadorCq.Ninguno;
        string? region = null;
        int indice = 1;

        while (indice < partes.Length && !PareceIndicativo(partes[indice]))
        {
            string token = partes[indice];
            switch (token)
            {
                case "DX":
                    modificador = ModificadorCq.Dx;
                    break;
                case "POTA":
                    modificador = ModificadorCq.Pota;
                    break;
                case "SOTA":
                    modificador = ModificadorCq.Sota;
                    break;
                case "TEST":
                    modificador = ModificadorCq.Test;
                    break;
                default:
                    if (modificador == ModificadorCq.Ninguno && token.Length is >= 1 and <= 4 && token.All(char.IsLetterOrDigit))
                    {
                        modificador = ModificadorCq.Region;
                        region = token;
                    }

                    break;
            }

            indice++;
        }

        string? origen = indice < partes.Length ? LimpiarIndicativo(partes[indice]) : null;
        string? cuadricula = indice + 1 < partes.Length && EsCuadricula(partes[indice + 1]) ? partes[indice + 1] : null;

        return new MensajeAnalizado(origen, null, cuadricula, new InfoCq(true, modificador, region));
    }
}
