using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Nativo.ModosDigitales.Psk63;

/// <summary>
/// Decodificador de PSK63 (62.5 baudios, BPSK con Varicode). Usa el demodulador comun con sincronismo de simbolo y
/// correccion de frecuencia (AFC, +/- baudios/4 alrededor de la portadora configurada).
/// </summary>
public sealed class DecodificadorPsk63 : DecodificadorBpskVaricode
{
    /// <summary>Crea el decodificador.</summary>
    /// <param name="configuracion">Configuracion. Si es null se usa la de por defecto.</param>
    public DecodificadorPsk63(ConfiguracionPsk63? configuracion = null)
        : this(configuracion ?? new ConfiguracionPsk63(), true)
    {
    }

    private DecodificadorPsk63(ConfiguracionPsk63 c, bool _)
        : base(SubModoOperacion.PSK63, c.TasaDeMuestreo, c.FrecuenciaPortadora, c.BaudRate, c.UmbralAmplitud)
    {
    }
}
