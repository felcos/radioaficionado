namespace RadioAficionado.Nativo.ModosDigitales.Psk125;

/// <summary>Configuracion del decodificador PSK125 (BPSK con Varicode a 125.0 baudios).</summary>
public sealed class ConfiguracionPsk125
{
    /// <summary>Frecuencia de la portadora de audio en Hz. Tipicamente 1000 Hz.</summary>
    public double FrecuenciaPortadora { get; set; } = 1000.0;

    /// <summary>Tasa de muestreo del audio en Hz.</summary>
    public int TasaDeMuestreo { get; set; } = 12_000;

    /// <summary>Velocidad de simbolos en baudios.</summary>
    public double BaudRate { get; set; } = 125.0;

    /// <summary>Umbral heredado de la version anterior (sin uso desde el demodulador comun; se mantiene por compatibilidad).</summary>
    public double UmbralDeteccion { get; set; } = 0.5;

    /// <summary>Amplitud normalizada minima (0 a 1) para considerar que hay senal. Por debajo no se decodifica.</summary>
    public double UmbralAmplitud { get; set; } = 0.02;
}
