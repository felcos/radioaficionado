namespace RadioAficionado.Nativo.ModosDigitales.Qpsk125;

/// <summary>Configuracion del decodificador QPSK125 (QPSK con Varicode a 125 baudios). Experimental.</summary>
public sealed class ConfiguracionQpsk125
{
    /// <summary>Frecuencia de la portadora de audio en Hz.</summary>
    public double FrecuenciaPortadora { get; set; } = 1000.0;

    /// <summary>Tasa de muestreo del audio en Hz.</summary>
    public int TasaDeMuestreo { get; set; } = 12_000;

    /// <summary>Velocidad de simbolos en baudios.</summary>
    public double BaudRate { get; set; } = 125.0;

    /// <summary>Amplitud normalizada minima (0 a 1) para considerar que hay senal.</summary>
    public double UmbralAmplitud { get; set; } = 0.02;
}
