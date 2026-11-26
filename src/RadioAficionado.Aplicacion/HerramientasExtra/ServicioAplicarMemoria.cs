using RadioAficionado.Dominio.Compliance;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.HerramientasExtra;

/// <summary>Resultado de aplicar una memoria a la radio activa.</summary>
/// <param name="Estado">Que paso.</param>
/// <param name="MensajeCompliance">Texto del modulo de cumplimiento cuando hay aviso.</param>
public sealed record ResultadoAplicarMemoria(EstadoAplicarMemoria Estado, string? MensajeCompliance);

/// <summary>Estado de la accion de aplicar una memoria a la radio.</summary>
public enum EstadoAplicarMemoria
{
    /// <summary>Se puso la frecuencia y el modo en la radio.</summary>
    Aplicada,

    /// <summary>No hay radio conectada: la accion esta desactivada.</summary>
    SinRadio,

    /// <summary>La memoria no existe.</summary>
    NoEncontrada,

    /// <summary>La frecuencia queda fuera de los limites de la licencia: se pide confirmacion y no se cambio nada.</summary>
    RequiereConfirmacion,
}

/// <summary>
/// Aplica la frecuencia y el modo de una memoria a la radio conectada. Antes verifica los limites de la licencia con el modulo de
/// cumplimiento (aviso, no bloqueo: aplicar es sintonizar, no transmitir) y exige confirmacion si queda fuera. No transmite nada.
/// </summary>
public sealed class ServicioAplicarMemoria
{
    private readonly IRepositorioMemorias _repositorio;
    private readonly IControlRig _radio;
    private readonly IServicioCompliance? _compliance;
    private readonly IProveedorEstacionPacket? _estacion;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio de memorias.</param>
    /// <param name="radio">Control de la radio activa.</param>
    /// <param name="compliance">Modulo de cumplimiento (opcional).</param>
    /// <param name="estacion">Datos de la estacion para montar la licencia (opcional).</param>
    public ServicioAplicarMemoria(IRepositorioMemorias repositorio, IControlRig radio, IServicioCompliance? compliance = null, IProveedorEstacionPacket? estacion = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _radio = radio ?? throw new ArgumentNullException(nameof(radio));
        _compliance = compliance;
        _estacion = estacion;
    }

    /// <summary>Indica si hay radio conectada (para activar o desactivar el boton en la interfaz).</summary>
    public bool HayRadio => _radio.EstaConectado;

    /// <summary>Convierte el modo de la memoria (vocabulario de CHIRP y de radio) al modo de operacion de la aplicacion.</summary>
    /// <param name="modo">Modo de la memoria.</param>
    /// <returns>Modo de operacion y submodo (USB/LSB); <c>FM</c> si no se reconoce.</returns>
    public static (ModoOperacion Modo, SubModoOperacion? SubModo) ConvertirModo(string modo)
    {
        string m = (modo ?? string.Empty).Trim().ToUpperInvariant();
        return m switch
        {
            "NFM" or "WFM" or "FMN" or "FM" => (ModoOperacion.FM, null),
            "NAM" or "AM" => (ModoOperacion.AM, null),
            "CW" or "CWR" or "NCW" or "NCWR" => (ModoOperacion.CW, null),
            "USB" => (ModoOperacion.SSB, SubModoOperacion.USB),
            "LSB" => (ModoOperacion.SSB, SubModoOperacion.LSB),
            "SSB" => (ModoOperacion.SSB, null),
            "RTTY" or "RTTYR" => (ModoOperacion.RTTY, null),
            "DIG" or "PKT" => (ModoOperacion.PKT, null),
            _ => Enum.TryParse(m, out ModoOperacion parseado) && Enum.IsDefined(parseado) ? (parseado, null) : (ModoOperacion.FM, null),
        };
    }

    /// <summary>Aplica una memoria.</summary>
    /// <param name="id">Identificador de la memoria.</param>
    /// <param name="confirmarFueraDeLimites">True si el usuario ya confirmo aplicar una frecuencia fuera de su licencia.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la accion.</returns>
    public async Task<ResultadoAplicarMemoria> AplicarAsync(Guid id, bool confirmarFueraDeLimites, CancellationToken ct)
    {
        if (!_radio.EstaConectado)
        {
            return new ResultadoAplicarMemoria(EstadoAplicarMemoria.SinRadio, null);
        }

        MemoriaRadio? m = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return new ResultadoAplicarMemoria(EstadoAplicarMemoria.NoEncontrada, null);
        }

        (ModoOperacion modo, SubModoOperacion? subModo) = ConvertirModo(m.Modo);
        string? aviso = VerificarLimites(m, modo);
        if (aviso is not null && !confirmarFueraDeLimites)
        {
            return new ResultadoAplicarMemoria(EstadoAplicarMemoria.RequiereConfirmacion, aviso);
        }

        await _radio.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(m.FrecuenciaHz), ct).ConfigureAwait(false);
        await _radio.CambiarModoAsync(modo, subModo, ct).ConfigureAwait(false);
        return new ResultadoAplicarMemoria(EstadoAplicarMemoria.Aplicada, aviso);
    }

    private string? VerificarLimites(MemoriaRadio m, ModoOperacion modo)
    {
        if (_compliance is null || _estacion is null)
        {
            return null;
        }

        try
        {
            string basico = _estacion.Indicativo.Trim().ToUpperInvariant();
            int guion = basico.IndexOf('-');
            if (guion >= 0)
            {
                basico = basico[..guion];
            }

            LicenciaOperador licencia = new(new Indicativo(basico), "XX", _estacion.Nivel, _estacion.Region, Math.Max(1, _estacion.PotenciaMaximaVatios));
            ResultadoCompliance r = _compliance.Verificar(Frecuencia.DesdeHz(m.FrecuenciaHz), modo, licencia, m.PotenciaVatios);
            return r.EsPermitido ? null : r.Mensaje;
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            // Sin indicativo valido no se puede montar la licencia: se aplica sin aviso (sintonizar no es transmitir).
            return null;
        }
    }
}
