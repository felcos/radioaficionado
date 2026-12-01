using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Nativo.ModosDigitales.Psk31;

/// <summary>
/// Decodificador de PSK31 (31.25 baudios, BPSK con Varicode). Usa el demodulador comun con sincronismo de simbolo y
/// correccion de frecuencia (AFC, +/- baudios/4 alrededor de la portadora configurada).
/// </summary>
public sealed class DecodificadorPsk31 : DecodificadorBpskVaricode
{
    /// <summary>Crea el decodificador.</summary>
    /// <param name="configuracion">Configuracion. Si es null se usa la de por defecto.</param>
    public DecodificadorPsk31(ConfiguracionPsk31? configuracion = null)
        : this(configuracion ?? new ConfiguracionPsk31(), true)
    {
    }

    private DecodificadorPsk31(ConfiguracionPsk31 c, bool _)
        : base(SubModoOperacion.PSK31, c.TasaDeMuestreo, c.FrecuenciaPortadora, c.BaudRate, c.UmbralAmplitud)
    {
    }
}
