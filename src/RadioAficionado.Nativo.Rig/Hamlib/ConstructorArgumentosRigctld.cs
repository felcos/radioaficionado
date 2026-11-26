using System.Globalization;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Construye la lista de argumentos de <c>rigctld</c> para un perfil.
/// </summary>
/// <remarks>
/// <para>Seguridad: <c>-T 127.0.0.1</c> va SIEMPRE (rigctld escucha en todas las interfaces por defecto y no autentica).
/// Los argumentos se pasan uno a uno con <c>ProcessStartInfo.ArgumentList</c>, nunca por shell. Los valores de texto que pueden venir
/// de un cliente (puertos) se rechazan si empiezan por guion o llevan caracteres de control, para que no se interpreten como opciones.</para>
/// <para>Nombres de parametros verificados con <c>rigctl -L</c> de Hamlib 4.6.1: data_bits, stop_bits, serial_parity, serial_handshake, dtr_state, rts_state.</para>
/// </remarks>
public static class ConstructorArgumentosRigctld
{
    /// <summary>Direccion en la que se obliga a escuchar al motor.</summary>
    public const string DireccionLoopback = "127.0.0.1";

    /// <summary>
    /// Construye los argumentos.
    /// </summary>
    /// <param name="perfil">Perfil a conectar (debe usar el motor Hamlib).</param>
    /// <param name="puertoTcp">Puerto TCP local en el que escuchara el motor.</param>
    /// <returns>Argumentos, uno por elemento (sin comillas ni shell).</returns>
    /// <exception cref="ArgumentException">Si el perfil no usa Hamlib o algun valor no es seguro.</exception>
    public static IReadOnlyList<string> Construir(PerfilRadio perfil, int puertoTcp)
    {
        ArgumentNullException.ThrowIfNull(perfil);

        if (perfil.TipoConexion != TipoConexionPerfil.Hamlib)
        {
            throw new ArgumentException("El perfil no usa el motor Hamlib.", nameof(perfil));
        }

        if (perfil.IdModeloHamlib <= 0)
        {
            throw new ArgumentException("El perfil no tiene modelo de Hamlib.", nameof(perfil));
        }

        if (puertoTcp is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(puertoTcp), puertoTcp, "El puerto TCP debe estar entre 1 y 65535.");
        }

        List<string> args = new()
        {
            "-m", perfil.IdModeloHamlib.ToString(CultureInfo.InvariantCulture)
        };

        bool tienePuerto = !string.IsNullOrWhiteSpace(perfil.Puerto);
        bool esRed = tienePuerto && perfil.Puerto.Contains(':', StringComparison.Ordinal);

        if (tienePuerto)
        {
            args.Add("-r");
            args.Add(ValidarTexto(perfil.Puerto, nameof(perfil.Puerto)));
        }

        if (tienePuerto && !esRed)
        {
            args.Add("-s");
            args.Add(perfil.Baudios.ToString(CultureInfo.InvariantCulture));
        }

        if (perfil.DireccionCiv is int civ)
        {
            args.Add("-c");
            args.Add(civ.ToString(CultureInfo.InvariantCulture));
        }

        args.Add("-t");
        args.Add(puertoTcp.ToString(CultureInfo.InvariantCulture));
        args.Add("-T");
        args.Add(DireccionLoopback);

        if (tienePuerto && !esRed)
        {
            AgregarConf(args, "data_bits", perfil.BitsDeDatos.ToString(CultureInfo.InvariantCulture));
            AgregarConf(args, "stop_bits", perfil.BitsDeParada.ToString(CultureInfo.InvariantCulture));
            AgregarConf(args, "serial_parity", NombreParidad(perfil.Paridad));
            AgregarConf(args, "serial_handshake", NombreControlFlujo(perfil.ControlFlujo));
            AgregarConf(args, "dtr_state", NombreEstadoLinea(perfil.EstadoDtr));
            AgregarConf(args, "rts_state", NombreEstadoLinea(perfil.EstadoRts));
        }

        AgregarPtt(args, perfil, tienePuerto);

        return args;
    }

    private static void AgregarPtt(List<string> args, PerfilRadio perfil, bool tienePuerto)
    {
        switch (perfil.MetodoPtt)
        {
            case MetodoPttPerfil.Dtr:
            case MetodoPttPerfil.Rts:
                args.Add("-P");
                args.Add(perfil.MetodoPtt == MetodoPttPerfil.Dtr ? "DTR" : "RTS");

                string? puertoPtt = string.IsNullOrWhiteSpace(perfil.PuertoPtt) ? (tienePuerto ? perfil.Puerto : null) : perfil.PuertoPtt;
                if (!string.IsNullOrWhiteSpace(puertoPtt))
                {
                    args.Add("-p");
                    args.Add(ValidarTexto(puertoPtt, nameof(perfil.PuertoPtt)));
                }

                break;

            case MetodoPttPerfil.Vox:
            case MetodoPttPerfil.TarjetaCm108:
            case MetodoPttPerfil.PinGpio:
                // Con VOX el radio transmite por audio y con la tarjeta o el pin el PTT lo activa la propia aplicacion (coordinador):
                // el motor no debe intentar activarlo.
                args.Add("-P");
                args.Add("None");
                break;

            case MetodoPttPerfil.Cat:
            default:
                break;
        }
    }

    private static void AgregarConf(List<string> args, string clave, string valor)
    {
        args.Add("-C");
        args.Add($"{clave}={valor}");
    }

    private static string ValidarTexto(string valor, string campo)
    {
        string texto = valor.Trim();
        if (texto.Length == 0 || texto.Length > 128 || texto[0] == '-' || texto.Any(char.IsControl))
        {
            throw new ArgumentException($"El valor de '{campo}' no es seguro para pasarlo al motor.", campo);
        }

        return texto;
    }

    /// <summary>Nombre de la paridad en Hamlib.</summary>
    /// <param name="paridad">Paridad.</param>
    /// <returns>None, Odd, Even, Mark o Space.</returns>
    public static string NombreParidad(ParidadSerie paridad)
    {
        return paridad switch
        {
            ParidadSerie.Impar => "Odd",
            ParidadSerie.Par => "Even",
            ParidadSerie.Marca => "Mark",
            ParidadSerie.Espacio => "Space",
            _ => "None"
        };
    }

    /// <summary>Nombre del control de flujo en Hamlib.</summary>
    /// <param name="flujo">Control de flujo.</param>
    /// <returns>None, Hardware o XONXOFF.</returns>
    public static string NombreControlFlujo(ControlFlujoSerie flujo)
    {
        return flujo switch
        {
            ControlFlujoSerie.Hardware => "Hardware",
            ControlFlujoSerie.Software => "XONXOFF",
            _ => "None"
        };
    }

    /// <summary>Nombre del estado de una linea en Hamlib.</summary>
    /// <param name="estado">Estado.</param>
    /// <returns>Unset, ON u OFF.</returns>
    public static string NombreEstadoLinea(EstadoLineaSerie estado)
    {
        return estado switch
        {
            EstadoLineaSerie.Alta => "ON",
            EstadoLineaSerie.Baja => "OFF",
            _ => "Unset"
        };
    }
}
