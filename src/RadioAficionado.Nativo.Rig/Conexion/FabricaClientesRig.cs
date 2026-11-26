using System.IO.Ports;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Nativo.Rig.Cat;

namespace RadioAficionado.Nativo.Rig.Conexion;

/// <summary>
/// Crea los clientes de control del radio a partir de un perfil (permite sustituirlos por dobles en las pruebas).
/// </summary>
public interface IFabricaClientesRig
{
    /// <summary>Crea un cliente rigctld con los ajustes del perfil (aun sin conectar).</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Cliente sin conectar.</returns>
    IControlRig CrearRigctld(PerfilRadio perfil);

    /// <summary>Crea un cliente de CAT nativo con los ajustes del perfil (aun sin conectar).</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Cliente sin conectar.</returns>
    IControlRig CrearCatNativo(PerfilRadio perfil);

    /// <summary>Indica si el perfil se puede controlar con el CAT nativo (modelo con protocolo o deteccion automatica).</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>True si es posible.</returns>
    bool PuedeUsarCatNativo(PerfilRadio perfil);
}

/// <summary>
/// Implementacion real de <see cref="IFabricaClientesRig"/>.
/// </summary>
public sealed class FabricaClientesRig : IFabricaClientesRig
{
    /// <inheritdoc />
    public IControlRig CrearRigctld(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return new ClienteRigctld(ConfiguracionDesdePerfil.ParaRigctld(perfil));
    }

    /// <inheritdoc />
    public IControlRig CrearCatNativo(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return new ClienteCatSerial(ConfiguracionDesdePerfil.ParaCatNativo(perfil));
    }

    /// <inheritdoc />
    public bool PuedeUsarCatNativo(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return ConfiguracionDesdePerfil.ObtenerModeloNativo(perfil) is { } modelo
            && (modelo == ModeloRadio.Automatico || FabricaProtocoloCat.Crear(modelo) is not null);
    }
}

/// <summary>
/// Traduce un perfil a la configuracion de cada cliente.
/// </summary>
public static class ConfiguracionDesdePerfil
{
    /// <summary>Ajustes del cliente rigctld.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Configuracion del cliente.</returns>
    public static ConfiguracionRig ParaRigctld(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return new ConfiguracionRig
        {
            IntervaloPollingMs = Math.Clamp(perfil.IntervaloPollingMs, 100, 5000),
            PotenciaMaximaVatios = perfil.PotenciaMaximaVatios > 0 ? perfil.PotenciaMaximaVatios : 100.0,
            TimeoutMs = 5000
        };
    }

    /// <summary>Ajustes del cliente de CAT nativo.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Configuracion del puerto serie.</returns>
    public static ConfiguracionPuertoSerie ParaCatNativo(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return new ConfiguracionPuertoSerie
        {
            PuertoSerie = perfil.Puerto,
            VelocidadBaudios = perfil.Baudios,
            BitsDeDatos = perfil.BitsDeDatos,
            Paridad = perfil.Paridad switch
            {
                ParidadSerie.Impar => Parity.Odd,
                ParidadSerie.Par => Parity.Even,
                ParidadSerie.Marca => Parity.Mark,
                ParidadSerie.Espacio => Parity.Space,
                _ => Parity.None
            },
            BitsDeParada = perfil.BitsDeParada == 2 ? StopBits.Two : StopBits.One,
            ControlFlujo = perfil.ControlFlujo switch
            {
                ControlFlujoSerie.Hardware => Handshake.RequestToSend,
                ControlFlujoSerie.Software => Handshake.XOnXOff,
                _ => Handshake.None
            },
            // Con polaridad invertida la linea de PTT debe nacer en alto (su reposo): asi abrir el puerto no transmite.
            RtsEnable = perfil.EstadoRts == EstadoLineaSerie.Alta || (perfil.MetodoPtt == MetodoPttPerfil.Rts && perfil.Ptt.PolaridadInvertida),
            DtrEnable = perfil.EstadoDtr == EstadoLineaSerie.Alta || (perfil.MetodoPtt == MetodoPttPerfil.Dtr && perfil.Ptt.PolaridadInvertida),
            Modelo = ObtenerModeloNativo(perfil) ?? ModeloRadio.Automatico,
            IntervaloPollingMs = Math.Clamp(perfil.IntervaloPollingMs, 100, 5000)
        };
    }

    /// <summary>Convierte el nombre guardado en el perfil al enumerado del CAT nativo.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>El modelo nativo o null si el perfil no tiene uno valido.</returns>
    public static ModeloRadio? ObtenerModeloNativo(PerfilRadio perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        if (string.IsNullOrWhiteSpace(perfil.ModeloNativo))
        {
            return null;
        }

        return Enum.TryParse(perfil.ModeloNativo, true, out ModeloRadio modelo) && Enum.IsDefined(modelo) ? modelo : null;
    }
}
