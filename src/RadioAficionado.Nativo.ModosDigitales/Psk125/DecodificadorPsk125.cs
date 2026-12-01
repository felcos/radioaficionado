using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Nativo.ModosDigitales.Psk125;

/// <summary>
/// Decodificador de PSK125 (125.0 baudios, BPSK con Varicode). Usa el demodulador comun con sincronismo de simbolo y
/// correccion de frecuencia (AFC, +/- baudios/4 alrededor de la portadora configurada).
/// </summary>
public sealed class DecodificadorPsk125 : DecodificadorBpskVaricode
{
    /// <summary>Crea el decodificador.</summary>
    /// <param name="configuracion">Configuracion. Si es null se usa la de por defecto.</param>
    public DecodificadorPsk125(ConfiguracionPsk125? configuracion = null)
        : this(configuracion ?? new ConfiguracionPsk125(), true)
    {
    }

    private DecodificadorPsk125(ConfiguracionPsk125 c, bool _)
        : base(SubModoOperacion.PSK125, c.TasaDeMuestreo, c.FrecuenciaPortadora, c.BaudRate, c.UmbralAmplitud)
    {
    }
}
