using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// Crea los controladores de PTT con hardware propio (tarjeta CM108 y pin de la placa).
/// </summary>
public sealed class FabricaControladoresPtt : IFabricaControladoresPtt
{
    private readonly IProveedorHid _hid;
    private readonly IProveedorGpio _gpio;
    private readonly TimeProvider _reloj;
    private readonly ILogger? _logger;

    /// <summary>Crea la fabrica.</summary>
    /// <param name="hid">Acceso a los dispositivos HID.</param>
    /// <param name="gpio">Acceso a los pines.</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="logger">Registro (opcional).</param>
    public FabricaControladoresPtt(IProveedorHid hid, IProveedorGpio gpio, TimeProvider? reloj = null, ILogger? logger = null)
    {
        _hid = hid ?? throw new ArgumentNullException(nameof(hid));
        _gpio = gpio ?? throw new ArgumentNullException(nameof(gpio));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <inheritdoc />
    public IControladorPtt? CrearHardwarePropio(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return perfil.MetodoPtt switch
        {
            MetodoPttPerfil.TarjetaCm108 => new ControladorPttCm108(_hid, perfil.Ptt, _reloj, _logger),
            MetodoPttPerfil.PinGpio => new ControladorPttGpio(_gpio, perfil.Ptt, _logger),
            _ => null
        };
    }
}
