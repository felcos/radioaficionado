namespace RadioAficionado.Dominio.Sdr;

/// <summary>
/// Configuracion de un receptor virtual (canal) dentro del ancho capturado por la fuente IQ. La frecuencia es ABSOLUTA: si el usuario
/// recentra la fuente, el canal conserva su frecuencia.
/// </summary>
/// <param name="Id">Identificador del canal (lo asigna el motor si es 0).</param>
/// <param name="Nombre">Nombre para mostrar.</param>
/// <param name="FrecuenciaHz">Frecuencia absoluta sintonizada en Hz.</param>
/// <param name="Modo">Modo de demodulacion.</param>
/// <param name="AnchoFiltroHz">Ancho del filtro de canal en Hz (0 = el recomendado del modo).</param>
/// <param name="VolumenDb">Volumen en dB (0 = sin cambio).</param>
/// <param name="SilenciadorActivo">Si el silenciador esta activo.</param>
/// <param name="UmbralSilenciadorDbfs">Umbral del silenciador en dBFS (potencia del canal).</param>
/// <param name="AgcActivo">Control automatico de ganancia.</param>
/// <param name="ReductorRuido">Reductor de ruido (filtro adaptativo).</param>
/// <param name="SupresorImpulsos">Supresor de impulsos (blanker).</param>
/// <param name="NotchHz">Frecuencia del notch de audio en Hz (0 = desactivado).</param>
/// <param name="TonoCwHz">Tono de escucha de CW en Hz.</param>
/// <param name="Destinos">Destinos del audio.</param>
/// <param name="TasaAudioHz">Tasa del audio del altavoz (48 000 por defecto).</param>
/// <param name="TasaDecodificadorHz">Tasa del audio hacia el decodificador (12 000 por defecto).</param>
/// <param name="ModoDecodificador">Modo digital al que se envia el audio cuando el destino incluye decodificador (por ejemplo <c>Ft8</c>); null si no aplica.</param>
public sealed record ConfiguracionCanalReceptor(
    int Id,
    string Nombre,
    double FrecuenciaHz,
    ModoDemodulacion Modo,
    double AnchoFiltroHz = 0,
    double VolumenDb = 0,
    bool SilenciadorActivo = false,
    double UmbralSilenciadorDbfs = -80,
    bool AgcActivo = true,
    bool ReductorRuido = false,
    bool SupresorImpulsos = false,
    double NotchHz = 0,
    double TonoCwHz = 700,
    DestinoAudioSdr Destinos = DestinoAudioSdr.Altavoz,
    int TasaAudioHz = 48_000,
    int TasaDecodificadorHz = 12_000,
    string? ModoDecodificador = null)
{
    /// <summary>Ancho de filtro recomendado por modo (Hz).</summary>
    /// <param name="modo">Modo de demodulacion.</param>
    /// <returns>Ancho recomendado.</returns>
    public static double AnchoRecomendado(ModoDemodulacion modo) => modo switch
    {
        ModoDemodulacion.Am => 6_000,
        ModoDemodulacion.FmEstrecha => 12_500,
        ModoDemodulacion.FmAncha => 180_000,
        ModoDemodulacion.Usb => 2_400,
        ModoDemodulacion.Lsb => 2_400,
        ModoDemodulacion.Cw => 500,
        _ => 3_000
    };

    /// <summary>Ancho efectivo: el configurado o, si es 0, el recomendado del modo.</summary>
    public double AnchoEfectivoHz => AnchoFiltroHz > 0 ? AnchoFiltroHz : AnchoRecomendado(Modo);

    /// <summary>Valida la configuracion y devuelve el motivo del primer problema, o null si es correcta.</summary>
    /// <returns>Motivo de invalidez (campo y causa) o null.</returns>
    public string? Validar()
    {
        if (FrecuenciaHz <= 0 || double.IsNaN(FrecuenciaHz))
        {
            return "FrecuenciaHz: debe ser mayor que 0.";
        }

        if (!Enum.IsDefined(Modo))
        {
            return "Modo: valor no valido.";
        }

        if (AnchoFiltroHz < 0 || AnchoFiltroHz > 400_000)
        {
            return "AnchoFiltroHz: debe estar entre 0 y 400000.";
        }

        if (TonoCwHz < 100 || TonoCwHz > 2_000)
        {
            return "TonoCwHz: debe estar entre 100 y 2000.";
        }

        if (TasaAudioHz < 8_000 || TasaAudioHz > 96_000)
        {
            return "TasaAudioHz: debe estar entre 8000 y 96000.";
        }

        if (TasaDecodificadorHz < 4_000 || TasaDecodificadorHz > TasaAudioHz)
        {
            return "TasaDecodificadorHz: debe estar entre 4000 y la tasa de audio.";
        }

        if (NotchHz < 0 || NotchHz > 20_000)
        {
            return "NotchHz: debe estar entre 0 y 20000.";
        }

        return null;
    }
}
