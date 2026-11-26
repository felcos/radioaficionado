using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Aplicacion.Sdr;

/// <summary>
/// Politica de lo que un invitado puede hacer con el receptor compartido: lista cerrada de comandos permitidos (todo lo demas se rechaza),
/// bandas permitidas (por defecto las de aficionado de la region), aviso legal por region y filtrado del espectro que ve el invitado.
/// </summary>
/// <remarks>
/// El SDR es de solo recepcion: nada de lo que hace un invitado transmite ni usa el coordinador de PTT.
/// </remarks>
public sealed class PoliticaComparticionSdr
{
    /// <summary>Comandos que un invitado puede enviar (siempre sobre SU receptor virtual).</summary>
    public static readonly IReadOnlyCollection<string> ComandosPermitidos = new[]
    {
        "sintonizar", "modo", "ancho", "volumen", "silenciador", "agc", "reductor_ruido", "supresor_impulsos", "notch", "baja_tasa"
    };

    /// <summary>Comandos que se reconocen y se rechazan de forma explicita (frecuencia central, ganancia, grabacion, cierre...).</summary>
    public static readonly IReadOnlyCollection<string> ComandosProhibidos = new[]
    {
        "frecuencia_central", "ganancia", "grabar", "cerrar", "fuente", "invitar", "expulsar", "revocar", "iniciar", "detener", "tasa", "configuracion"
    };

    /// <summary>Region ITU usada para las bandas por defecto.</summary>
    public RegionItu Region { get; }

    /// <summary>Crea la politica.</summary>
    /// <param name="region">Region ITU del propietario (<c>usuarios.region_itu</c>).</param>
    public PoliticaComparticionSdr(RegionItu region)
    {
        Region = region;
    }

    /// <summary>Limites por defecto: 3 oyentes, 60 min, 512 MB, 20 comandos por segundo y bandas de aficionado de la region.</summary>
    /// <returns>Limites.</returns>
    public LimitesComparticionSdr LimitesPorDefecto()
        => new(3, 60, 512L * 1024 * 1024, 20, BandasAficionSdr.Para(Region), false, 32);

    /// <summary>
    /// Numero de invitados que admite la subida del propietario con el codec de audio en uso (por ejemplo 512 kbit/s entre 64 kbit/s
    /// del respaldo G.711 son 8, topado por el maximo configurado). Con un codec de 32 kbit/s admitiria el doble.
    /// </summary>
    /// <param name="subidaKbps">Subida disponible en kbit/s.</param>
    /// <param name="kbpsPorOyente">Tasa de audio por oyente en kbit/s.</param>
    /// <param name="maximoConfigurado">Tope configurado (3 por defecto).</param>
    /// <returns>Invitados simultaneos admitidos (al menos 1).</returns>
    public static int MaximoOyentesPorSubida(int subidaKbps, int kbpsPorOyente, int maximoConfigurado)
        => Math.Max(1, Math.Min(maximoConfigurado, subidaKbps / Math.Max(1, kbpsPorOyente)));

    /// <summary>Evalua un comando de un invitado.</summary>
    /// <param name="comando">Nombre del comando.</param>
    /// <returns>200 si esta permitido; 403 si no (incluidos los desconocidos: se deniega por defecto).</returns>
    public ResultadoComparticionSdr EvaluarComando(string? comando)
    {
        string c = (comando ?? string.Empty).Trim().ToLowerInvariant();
        if (ComandosPermitidos.Contains(c))
        {
            return new ResultadoComparticionSdr(200, "Permitido");
        }

        return new ResultadoComparticionSdr(403, ComandosProhibidos.Contains(c) ? "Comando no permitido para invitados." : "Comando desconocido.");
    }

    /// <summary>
    /// Ajusta una frecuencia pedida por el invitado: si esta dentro de una banda permitida se deja igual; si no, se limita al borde de la
    /// banda permitida mas cercana y se avisa. Sin bandas permitidas devuelve null.
    /// </summary>
    /// <param name="frecuenciaHz">Frecuencia pedida.</param>
    /// <param name="limites">Limites del invitado.</param>
    /// <returns>Frecuencia ajustada y si se recorto, o null si no hay ninguna banda permitida.</returns>
    public (double FrecuenciaHz, bool Recortada)? AjustarFrecuencia(double frecuenciaHz, LimitesComparticionSdr limites)
    {
        ArgumentNullException.ThrowIfNull(limites);
        if (limites.BandasPermitidas.Count == 0)
        {
            return null;
        }

        if (limites.BandasPermitidas.Any(b => b.Contiene(frecuenciaHz)))
        {
            return (frecuenciaHz, false);
        }

        double mejor = limites.BandasPermitidas[0].DesdeHz;
        double distancia = double.MaxValue;
        foreach (RangoFrecuenciaHz banda in limites.BandasPermitidas)
        {
            double borde = frecuenciaHz < banda.DesdeHz ? banda.DesdeHz : banda.HastaHz;
            double d = Math.Abs(frecuenciaHz - borde);
            if (d < distancia)
            {
                distancia = d;
                mejor = borde;
            }
        }

        return (mejor, true);
    }

    /// <summary>
    /// Valida una ampliacion de las bandas compartidas mas alla de las de aficionado: exige confirmacion explicita y devuelve el aviso
    /// legal de la region que debe mostrarse. Si todo cae dentro de bandas de aficionado no hace falta confirmar.
    /// </summary>
    /// <param name="solicitadas">Rangos que se quieren compartir.</param>
    /// <param name="confirmado">True si el propietario confirmo el aviso legal.</param>
    /// <returns>200 si procede; 409 con el aviso legal si falta la confirmacion.</returns>
    public ResultadoComparticionSdr ValidarAmpliacion(IEnumerable<RangoFrecuenciaHz> solicitadas, bool confirmado)
    {
        ArgumentNullException.ThrowIfNull(solicitadas);
        IReadOnlyList<RangoFrecuenciaHz> aficion = BandasAficionSdr.Para(Region);
        bool fuera = solicitadas.Any(s => !aficion.Any(a => s.DesdeHz >= a.DesdeHz && s.HastaHz <= a.HastaHz));
        if (!fuera)
        {
            return new ResultadoComparticionSdr(200, "Dentro de las bandas de aficionado.");
        }

        return confirmado
            ? new ResultadoComparticionSdr(200, "Ampliacion confirmada.", AvisoLegal())
            : new ResultadoComparticionSdr(409, AvisoLegal());
    }

    /// <summary>Aviso legal por region que debe leer el propietario antes de compartir bandas que no son de aficionado.</summary>
    /// <returns>Texto del aviso.</returns>
    public string AvisoLegal()
    {
        string region = Region switch
        {
            RegionItu.Region1 => "Region 1 (Europa, Africa, Oriente Medio y norte de Asia)",
            RegionItu.Region2 => "Region 2 (Americas)",
            _ => "Region 3 (Asia-Pacifico y Oceania)"
        };
        return $"Aviso legal ({region}): retransmitir senales de servicios que no son de aficionados (radiodifusion, aeronautica, seguridad, telefonia, comunicaciones privadas) "
            + "puede estar prohibido o exigir autorizacion en su pais. Usted es responsable de lo que comparte. "
            + "Redaccion provisional: el texto definitivo por pais lo debe revisar el propietario.";
    }

    /// <summary>
    /// Enmascara el espectro que ve el invitado: los bins fuera de las bandas permitidas se sustituyen por el suelo, para no mostrar
    /// senales que no puede sintonizar.
    /// </summary>
    /// <param name="magnitudesDb">Espectro en dB.</param>
    /// <param name="frecuenciaMinHz">Frecuencia del primer bin.</param>
    /// <param name="resolucionHz">Resolucion por bin.</param>
    /// <param name="limites">Limites del invitado.</param>
    /// <param name="sueloDb">Valor que sustituye a los bins ocultos.</param>
    /// <returns>Copia del espectro filtrado.</returns>
    public static double[] FiltrarEspectro(double[] magnitudesDb, double frecuenciaMinHz, double resolucionHz, LimitesComparticionSdr limites, double sueloDb = -120.0)
    {
        ArgumentNullException.ThrowIfNull(magnitudesDb);
        ArgumentNullException.ThrowIfNull(limites);
        double[] resultado = new double[magnitudesDb.Length];
        for (int k = 0; k < magnitudesDb.Length; k++)
        {
            double f = frecuenciaMinHz + (k * resolucionHz);
            resultado[k] = limites.BandasPermitidas.Any(b => b.Contiene(f)) ? magnitudesDb[k] : sueloDb;
        }

        return resultado;
    }

    /// <summary>Reduce el espectro para el modo de baja tasa: agrupa bins (maximo) y devuelve el factor de diezmado de imagenes.</summary>
    /// <param name="magnitudesDb">Espectro en dB.</param>
    /// <param name="bajaTasa">True si el invitado esta en modo de baja tasa.</param>
    /// <returns>Espectro reducido (4 veces menos bins) o el original, y cada cuantas imagenes se envia una.</returns>
    public static (double[] Magnitudes, int CadaNImagenes) ReducirEspectro(double[] magnitudesDb, bool bajaTasa)
    {
        ArgumentNullException.ThrowIfNull(magnitudesDb);
        if (!bajaTasa)
        {
            return (magnitudesDb, 1);
        }

        int grupo = 4;
        double[] reducido = new double[magnitudesDb.Length / grupo];
        for (int i = 0; i < reducido.Length; i++)
        {
            double max = double.MinValue;
            for (int j = 0; j < grupo; j++)
            {
                max = Math.Max(max, magnitudesDb[(i * grupo) + j]);
            }

            reducido[i] = max;
        }

        return (reducido, 3);
    }
}
