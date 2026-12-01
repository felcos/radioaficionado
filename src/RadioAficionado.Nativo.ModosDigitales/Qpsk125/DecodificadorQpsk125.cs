using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Nativo.ModosDigitales.Qpsk125;

/// <summary>
/// Decodificador de QPSK125 (125 baudios, QPSK con codigo convolucional K = 5 y Varicode). EXPERIMENTAL: modulador y demodulador solo se han
/// contrastado entre si; los polinomios y el mapa de fases son los recordados de PSK31 y no estan verificados contra una senal real.
/// </summary>
public sealed class DecodificadorQpsk125 : DecodificadorBpskVaricode
{
    /// <summary>Crea el decodificador.</summary>
    /// <param name="configuracion">Configuracion. Si es null se usa la de por defecto.</param>
    public DecodificadorQpsk125(ConfiguracionQpsk125? configuracion = null)
        : this(configuracion ?? new ConfiguracionQpsk125(), true)
    {
    }

    private DecodificadorQpsk125(ConfiguracionQpsk125 c, bool _)
        : base(SubModoOperacion.QPSK125, c.TasaDeMuestreo, c.FrecuenciaPortadora, new DemoduladorQpsk(c.TasaDeMuestreo, c.FrecuenciaPortadora, c.BaudRate, c.UmbralAmplitud))
    {
    }
}
