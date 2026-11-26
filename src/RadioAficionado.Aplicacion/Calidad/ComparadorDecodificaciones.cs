using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Un mensaje de la referencia emparejado con el que decodifico la aplicacion.</summary>
/// <param name="Referencia">Mensaje de la referencia.</param>
/// <param name="Obtenido">Mensaje obtenido.</param>
public sealed record ParCoincidente(MensajeReferencia Referencia, MensajeReferencia Obtenido);

/// <summary>Resultado de emparejar un conjunto de mensajes obtenidos con la referencia.</summary>
/// <param name="Coincidencias">Mensajes que coinciden.</param>
/// <param name="Perdidos">Mensajes de la referencia que no se decodificaron.</param>
/// <param name="Extras">Mensajes obtenidos que no estan en la referencia.</param>
public sealed record ResultadoEmparejado(
    IReadOnlyList<ParCoincidente> Coincidencias,
    IReadOnlyList<MensajeReferencia> Perdidos,
    IReadOnlyList<MensajeReferencia> Extras);

/// <summary>Normalizacion y comparacion de textos de mensajes digitales.</summary>
public static class NormalizadorMensajes
{
    /// <summary>Marca de indicativo con hash parcial que WSJT-X escribe como <c>&lt;...&gt;</c>.</summary>
    public const string HashParcial = "<...>";

    /// <summary>Pasa a mayusculas, quita espacios sobrantes y la marca de decodificacion con informacion previa.</summary>
    /// <param name="texto">Texto original.</param>
    /// <returns>Texto normalizado.</returns>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        string[] palabras = texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', palabras).ToUpperInvariant();
    }

    /// <summary>
    /// Compara dos textos: iguales tras normalizar, tratando <c>&lt;...&gt;</c> como comodin y <c>&lt;CALL&gt;</c> como <c>CALL</c>.
    /// </summary>
    /// <param name="a">Primer texto.</param>
    /// <param name="b">Segundo texto.</param>
    /// <returns>True si se consideran el mismo mensaje.</returns>
    public static bool Coinciden(string? a, string? b)
    {
        string[] ta = Normalizar(a).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] tb = Normalizar(b).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (ta.Length == 0 || ta.Length != tb.Length)
        {
            return false;
        }

        for (int i = 0; i < ta.Length; i++)
        {
            if (ta[i] == HashParcial || tb[i] == HashParcial)
            {
                continue;
            }

            if (QuitarAngulos(ta[i]) != QuitarAngulos(tb[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static string QuitarAngulos(string palabra) =>
        palabra.Length > 2 && palabra[0] == '<' && palabra[^1] == '>' ? palabra[1..^1] : palabra;
}

/// <summary>Clasifica un mensaje extra como plausible o sospechoso por su sintaxis.</summary>
public static class ClasificadorExtras
{
    private static readonly Regex _indicativo = new(@"^<?[A-Z0-9]{1,3}[0-9][A-Z0-9]{0,3}[A-Z](/[A-Z0-9]{1,4})?>?$", RegexOptions.Compiled);
    private static readonly Regex _localizador = new(@"^[A-R]{2}[0-9]{2}([A-X]{2})?$", RegexOptions.Compiled);
    private static readonly Regex _reporte = new(@"^R?[+-][0-9]{2}$", RegexOptions.Compiled);
    private static readonly HashSet<string> _fijas = new(StringComparer.Ordinal) { "CQ", "DX", "QRZ", "DE", "RRR", "RR73", "73", "TEST", "RO", "<...>" };

    /// <summary>Indica si el texto tiene la sintaxis de un mensaje estandar (indicativos, localizador, reporte o palabras fijas).</summary>
    /// <param name="texto">Texto del mensaje.</param>
    /// <returns>True si es plausible.</returns>
    public static bool EsPlausible(string? texto)
    {
        string[] palabras = NormalizadorMensajes.Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palabras.Length < 2 || palabras.Length > 4)
        {
            return false;
        }

        bool algunIndicativo = false;
        foreach (string palabra in palabras)
        {
            if (_fijas.Contains(palabra) || _localizador.IsMatch(palabra) || _reporte.IsMatch(palabra))
            {
                continue;
            }

            // Prefijos de CQ dirigido (CQ NA, CQ POTA...): letras de 2 a 4.
            if (palabras[0] == "CQ" && palabra.Length is >= 2 and <= 4 && palabra.All(char.IsLetter))
            {
                continue;
            }

            if (_indicativo.IsMatch(palabra))
            {
                algunIndicativo = true;
                continue;
            }

            return false;
        }

        return algunIndicativo;
    }
}

/// <summary>
/// Empareja los mensajes obtenidos por un decodificador con los de una referencia y calcula recuperacion, perdidos y extras.
/// </summary>
/// <remarks>
/// Regla de emparejado: mismo periodo, texto igual tras normalizar (con comodines de hash parcial) y frecuencia de audio a menos de
/// la tolerancia (10 Hz por defecto). Si hay varios candidatos se toma el mas cercano en frecuencia. Es determinista: el orden de
/// entrada no cambia el resultado.
/// </remarks>
public static class ComparadorDecodificaciones
{
    /// <summary>Tolerancia por defecto de frecuencia, en Hz.</summary>
    public const int ToleranciaHzPorDefecto = 10;

    /// <summary>Empareja obtenidos con referencia.</summary>
    /// <param name="referencia">Mensajes de la referencia.</param>
    /// <param name="obtenidos">Mensajes decodificados por la aplicacion (o por el motor que se mide).</param>
    /// <param name="toleranciaHz">Tolerancia de frecuencia.</param>
    /// <returns>Coincidencias, perdidos y extras.</returns>
    public static ResultadoEmparejado Comparar(
        IReadOnlyList<MensajeReferencia> referencia,
        IReadOnlyList<MensajeReferencia> obtenidos,
        int toleranciaHz = ToleranciaHzPorDefecto)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        ArgumentNullException.ThrowIfNull(obtenidos);

        List<ParCoincidente> coincidencias = new();
        List<MensajeReferencia> perdidos = new();
        List<MensajeReferencia> extras = new();

        IEnumerable<string> periodos = referencia.Select(m => m.IdPeriodo).Concat(obtenidos.Select(m => m.IdPeriodo)).Distinct().OrderBy(p => p, StringComparer.Ordinal);
        foreach (string periodo in periodos)
        {
            List<MensajeReferencia> refs = referencia.Where(m => m.IdPeriodo == periodo).OrderBy(m => m.FrecuenciaHz).ThenBy(m => m.Texto, StringComparer.Ordinal).ToList();
            List<MensajeReferencia> obt = obtenidos.Where(m => m.IdPeriodo == periodo).OrderBy(m => m.FrecuenciaHz).ThenBy(m => m.Texto, StringComparer.Ordinal).ToList();
            bool[] usado = new bool[obt.Count];

            foreach (MensajeReferencia r in refs)
            {
                int mejor = -1;
                int mejorDistancia = int.MaxValue;
                for (int i = 0; i < obt.Count; i++)
                {
                    if (usado[i] || !NormalizadorMensajes.Coinciden(r.Texto, obt[i].Texto))
                    {
                        continue;
                    }

                    int distancia = Math.Abs(r.FrecuenciaHz - obt[i].FrecuenciaHz);
                    if (distancia <= toleranciaHz && distancia < mejorDistancia)
                    {
                        mejor = i;
                        mejorDistancia = distancia;
                    }
                }

                if (mejor >= 0)
                {
                    usado[mejor] = true;
                    coincidencias.Add(new ParCoincidente(r, obt[mejor]));
                }
                else
                {
                    perdidos.Add(r);
                }
            }

            for (int i = 0; i < obt.Count; i++)
            {
                if (!usado[i])
                {
                    extras.Add(obt[i]);
                }
            }
        }

        return new ResultadoEmparejado(coincidencias, perdidos, extras);
    }
}
