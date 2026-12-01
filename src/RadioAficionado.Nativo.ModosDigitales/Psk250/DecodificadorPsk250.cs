using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Nativo.ModosDigitales.Psk250;

/// <summary>
/// Decodificador de PSK250 (250.0 baudios, BPSK con Varicode). Usa el demodulador comun con sincronismo de simbolo y
/// correccion de frecuencia (AFC, +/- baudios/4 alrededor de la portadora configurada).
/// </summary>
public sealed class DecodificadorPsk250 : DecodificadorBpskVaricode
{
    /// <summary>Crea el decodificador.</summary>
    /// <param name="configuracion">Configuracion. Si es null se usa la de por defecto.</param>
    public DecodificadorPsk250(ConfiguracionPsk250? configuracion = null)
        : this(configuracion ?? new ConfiguracionPsk250(), true)
    {
    }

    private DecodificadorPsk250(ConfiguracionPsk250 c, bool _)
        : base(SubModoOperacion.PSK250, c.TasaDeMuestreo, c.FrecuenciaPortadora, c.BaudRate, c.UmbralAmplitud)
    {
    }
}
