namespace RadioAficionado.Nativo.ModosDigitales.Qpsk31;

/// <summary>Configuracion del decodificador QPSK31 (QPSK con Varicode a 31,25 baudios). Experimental.</summary>
public sealed class ConfiguracionQpsk31
{
    /// <summary>Frecuencia de la portadora de audio en Hz.</summary>
    public double FrecuenciaPortadora { get; set; } = 1000.0;

    /// <summary>Tasa de muestreo del audio en Hz.</summary>
    public int TasaDeMuestreo { get; set; } = 12_000;

    /// <summary>Velocidad de simbolos en baudios.</summary>
    public double BaudRate { get; set; } = 31.25;

    /// <summary>Amplitud normalizada minima (0 a 1) para considerar que hay senal.</summary>
    public double UmbralAmplitud { get; set; } = 0.02;
}
