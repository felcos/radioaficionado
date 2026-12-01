using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Nativo.ModosDigitales.Qpsk63;

/// <summary>
/// Decodificador de QPSK63 (62,5 baudios, QPSK con codigo convolucional K = 5 y Varicode). EXPERIMENTAL: modulador y demodulador solo se han
/// contrastado entre si; los polinomios y el mapa de fases son los recordados de PSK31 y no estan verificados contra una senal real.
/// </summary>
public sealed class DecodificadorQpsk63 : DecodificadorBpskVaricode
{
    /// <summary>Crea el decodificador.</summary>
    /// <param name="configuracion">Configuracion. Si es null se usa la de por defecto.</param>
    public DecodificadorQpsk63(ConfiguracionQpsk63? configuracion = null)
        : this(configuracion ?? new ConfiguracionQpsk63(), true)
    {
    }

    private DecodificadorQpsk63(ConfiguracionQpsk63 c, bool _)
        : base(SubModoOperacion.QPSK63, c.TasaDeMuestreo, c.FrecuenciaPortadora, new DemoduladorQpsk(c.TasaDeMuestreo, c.FrecuenciaPortadora, c.BaudRate, c.UmbralAmplitud))
    {
    }
}
