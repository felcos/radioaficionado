using System.Text.RegularExpressions;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.ControlRig;

/// <summary>
/// Un error de validacion de un perfil: campo y motivo (nunca incluye valores secretos).
/// </summary>
/// <param name="Campo">Nombre del campo del perfil.</param>
/// <param name="Motivo">Motivo del rechazo.</param>
public sealed record ErrorPerfil(string Campo, string Motivo);

/// <summary>
/// Datos del entorno contra los que se valida un perfil.
/// </summary>
/// <param name="Catalogo">Catalogo de radios.</param>
/// <param name="PuertosSerie">Nombres de los puertos serie enumerados en la maquina.</param>
/// <param name="ModelosNativos">Nombres validos del CAT nativo (para el respaldo), incluido "Automatico".</param>
/// <param name="EsLocal">True si el perfil lo crea el usuario delante del PC de casa; false si llega de la web, el movil o un archivo.</param>
/// <param name="PermitirPuertoVacio">True para admitir un perfil sin puerto (perfiles importados, que hay que completar y aprobar en este equipo).</param>
/// <param name="EsLinux">Sistema operativo para validar el PTT por pin de la placa (null usa el del equipo; las pruebas lo fijan).</param>
public sealed record ContextoValidacionPerfil(
    CatalogoRadios Catalogo,
    IReadOnlyCollection<string> PuertosSerie,
    IReadOnlyCollection<string> ModelosNativos,
    bool EsLocal,
    bool PermitirPuertoVacio = false,
    bool? EsLinux = null);

/// <summary>
/// Valida un perfil de radio con listas blancas. Un perfil que no pasa no llega nunca al hardware.
/// </summary>
/// <remarks>
/// <para>Perfiles locales: se admite cualquier puerto con forma segura (el dispositivo puede no estar enchufado todavia) y rigctld externo en cualquier host.</para>
/// <para>Perfiles que llegan de fuera (web, movil, archivo): el puerto debe estar entre los enumerados en la maquina, no se admiten radios de red
/// ni rigctld externo, y el modelo debe estar en el catalogo.</para>
/// </remarks>
public sealed class ValidadorPerfilRadio
{
    /// <summary>Velocidades permitidas.</summary>
    public static readonly IReadOnlyList<int> BaudiosPermitidos = new[] { 300, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400 };

    private static readonly Regex _regexPuerto = new(@"^[A-Za-z0-9_./:\-]{1,64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex _regexHost = new(@"^[A-Za-z0-9]([A-Za-z0-9.\-]{0,253}[A-Za-z0-9])?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Valida el perfil.
    /// </summary>
    /// <param name="perfil">Perfil a validar.</param>
    /// <param name="contexto">Entorno de validacion.</param>
    /// <returns>Lista de errores (vacia si es valido).</returns>
    public IReadOnlyList<ErrorPerfil> Validar(PerfilRadio perfil, ContextoValidacionPerfil contexto)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(contexto);

        List<ErrorPerfil> errores = new();

        ValidarNombre(perfil, errores);
        ValidarEnumerados(perfil, errores);

        switch (perfil.TipoConexion)
        {
            case TipoConexionPerfil.Hamlib:
                ValidarModeloHamlib(perfil, contexto, errores);
                ValidarPuerto(perfil, contexto, errores, obligatorio: perfil.IdModeloHamlib != 1 && !contexto.PermitirPuertoVacio);
                ValidarComunicacion(perfil, errores);
                break;

            case TipoConexionPerfil.CatNativo:
                ValidarModeloNativo(perfil, contexto, errores);
                ValidarPuerto(perfil, contexto, errores, obligatorio: !contexto.PermitirPuertoVacio);
                ValidarComunicacion(perfil, errores);
                break;

            case TipoConexionPerfil.RigctldExterno:
                ValidarRigctldExterno(perfil, contexto, errores);
                break;
        }

        ValidarPtt(perfil, contexto, errores);
        errores.AddRange(ValidadorConfiguracionPtt.Validar(perfil, contexto.EsLocal, contexto.EsLinux ?? OperatingSystem.IsLinux()));
        ValidarNumeros(perfil, errores);

        return errores;
    }

    private static void ValidarNombre(PerfilRadio perfil, List<ErrorPerfil> errores)
    {
        string nombre = perfil.Nombre ?? string.Empty;
        if (string.IsNullOrWhiteSpace(nombre))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.Nombre), "El nombre es obligatorio."));
        }
        else if (nombre.Length > 60 || nombre.Any(char.IsControl))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.Nombre), "El nombre debe tener como maximo 60 caracteres y sin caracteres de control."));
        }
    }

    private static void ValidarEnumerados(PerfilRadio perfil, List<ErrorPerfil> errores)
    {
        ComprobarEnum(perfil.TipoConexion, nameof(PerfilRadio.TipoConexion), errores);
        ComprobarEnum(perfil.Paridad, nameof(PerfilRadio.Paridad), errores);
        ComprobarEnum(perfil.ControlFlujo, nameof(PerfilRadio.ControlFlujo), errores);
        ComprobarEnum(perfil.EstadoDtr, nameof(PerfilRadio.EstadoDtr), errores);
        ComprobarEnum(perfil.EstadoRts, nameof(PerfilRadio.EstadoRts), errores);
        ComprobarEnum(perfil.MetodoPtt, nameof(PerfilRadio.MetodoPtt), errores);
        ComprobarEnum(perfil.Split, nameof(PerfilRadio.Split), errores);
    }

    private static void ComprobarEnum<T>(T valor, string campo, List<ErrorPerfil> errores) where T : struct, Enum
    {
        if (!Enum.IsDefined(valor))
        {
            errores.Add(new ErrorPerfil(campo, "Valor no permitido."));
        }
    }

    private static void ValidarModeloHamlib(PerfilRadio perfil, ContextoValidacionPerfil contexto, List<ErrorPerfil> errores)
    {
        if (perfil.IdModeloHamlib <= 0 || contexto.Catalogo.Buscar(perfil.IdModeloHamlib) is null)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.IdModeloHamlib), "El modelo no esta en el catalogo."));
        }
    }

    private static void ValidarModeloNativo(PerfilRadio perfil, ContextoValidacionPerfil contexto, List<ErrorPerfil> errores)
    {
        if (string.IsNullOrWhiteSpace(perfil.ModeloNativo)
            || !contexto.ModelosNativos.Contains(perfil.ModeloNativo, StringComparer.OrdinalIgnoreCase))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.ModeloNativo), "El modelo no esta soportado por el control directo."));
        }
    }

    private static void ValidarPuerto(PerfilRadio perfil, ContextoValidacionPerfil contexto, List<ErrorPerfil> errores, bool obligatorio)
    {
        string puerto = perfil.Puerto ?? string.Empty;
        if (string.IsNullOrWhiteSpace(puerto))
        {
            if (obligatorio)
            {
                errores.Add(new ErrorPerfil(nameof(PerfilRadio.Puerto), "El puerto es obligatorio."));
            }

            return;
        }

        if (!EsPuertoSeguro(puerto))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.Puerto), "El puerto no tiene un formato valido."));
            return;
        }

        bool esRed = puerto.Contains(':', StringComparison.Ordinal);

        if (!contexto.EsLocal)
        {
            if (esRed)
            {
                errores.Add(new ErrorPerfil(nameof(PerfilRadio.Puerto), "Los radios de red solo se pueden configurar en el PC de casa."));
            }
            else if (!contexto.PuertosSerie.Contains(puerto, StringComparer.OrdinalIgnoreCase))
            {
                errores.Add(new ErrorPerfil(nameof(PerfilRadio.Puerto), "El puerto no existe en el equipo."));
            }
        }
        else if (esRed && !EsDireccionRedValida(puerto))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.Puerto), "La direccion de red debe tener la forma host:puerto."));
        }
    }

    private static void ValidarComunicacion(PerfilRadio perfil, List<ErrorPerfil> errores)
    {
        if (!BaudiosPermitidos.Contains(perfil.Baudios))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.Baudios), $"Velocidad no permitida. Valores validos: {string.Join(", ", BaudiosPermitidos)}."));
        }

        if (perfil.BitsDeDatos is not (7 or 8))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.BitsDeDatos), "Los bits de datos deben ser 7 u 8."));
        }

        if (perfil.BitsDeParada is not (1 or 2))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.BitsDeParada), "Los bits de parada deben ser 1 o 2."));
        }

        if (perfil.DireccionCiv is < 0 or > 255)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.DireccionCiv), "La direccion CI-V debe estar entre 0 y 255."));
        }
    }

    private static void ValidarRigctldExterno(PerfilRadio perfil, ContextoValidacionPerfil contexto, List<ErrorPerfil> errores)
    {
        if (!contexto.EsLocal)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.TipoConexion), "Un rigctld externo solo se puede configurar en el PC de casa."));
            return;
        }

        string host = perfil.HostRigctld ?? string.Empty;
        if (!_regexHost.IsMatch(host))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.HostRigctld), "El host no es valido."));
        }

        if (perfil.PuertoRigctld is < 1 or > 65535)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.PuertoRigctld), "El puerto TCP debe estar entre 1 y 65535."));
        }
    }

    private static void ValidarPtt(PerfilRadio perfil, ContextoValidacionPerfil contexto, List<ErrorPerfil> errores)
    {
        bool usaLineas = perfil.MetodoPtt is MetodoPttPerfil.Dtr or MetodoPttPerfil.Rts;

        if (usaLineas && perfil.TipoConexion == TipoConexionPerfil.RigctldExterno)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.MetodoPtt), "Con un rigctld externo el metodo de PTT lo decide ese programa."));
        }

        string? puertoPtt = perfil.PuertoPtt;
        if (string.IsNullOrWhiteSpace(puertoPtt))
        {
            return;
        }

        if (perfil.TipoConexion == TipoConexionPerfil.CatNativo)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.PuertoPtt), "El control directo (respaldo) no admite un puerto de PTT propio."));
            return;
        }

        if (!usaLineas)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.PuertoPtt), "El puerto de PTT solo se usa con PTT por DTR o RTS."));
            return;
        }

        if (!EsPuertoSeguro(puertoPtt) || puertoPtt.Contains(':', StringComparison.Ordinal))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.PuertoPtt), "El puerto de PTT no tiene un formato valido."));
            return;
        }

        if (!contexto.EsLocal && !contexto.PuertosSerie.Contains(puertoPtt, StringComparer.OrdinalIgnoreCase))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.PuertoPtt), "El puerto de PTT no existe en el equipo."));
        }
    }

    private static void ValidarNumeros(PerfilRadio perfil, List<ErrorPerfil> errores)
    {
        if (perfil.IntervaloPollingMs is < 100 or > 5000)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.IntervaloPollingMs), "El intervalo de lectura debe estar entre 100 y 5000 ms."));
        }

        if (perfil.PotenciaMaximaVatios is <= 0 or > 5000 || double.IsNaN(perfil.PotenciaMaximaVatios))
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.PotenciaMaximaVatios), "La potencia maxima debe estar entre 0 y 5000 W."));
        }

        if (perfil.DesplazamientoSplitSimuladoHz is < -20_000 or > 20_000)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.DesplazamientoSplitSimuladoHz), "El desplazamiento de split debe estar entre -20000 y 20000 Hz."));
        }

        if (Math.Abs(perfil.DesplazamientoTransverterHz) > 300_000_000_000L)
        {
            errores.Add(new ErrorPerfil(nameof(PerfilRadio.DesplazamientoTransverterHz), "El desplazamiento de transverter esta fuera de rango."));
        }
    }

    /// <summary>
    /// Indica si un texto de puerto tiene una forma segura: caracteres permitidos, longitud acotada y sin empezar por guion
    /// (para que nunca se interprete como una opcion de linea de comandos).
    /// </summary>
    /// <param name="puerto">Texto del puerto.</param>
    /// <returns>True si es seguro.</returns>
    public static bool EsPuertoSeguro(string puerto)
    {
        return !string.IsNullOrWhiteSpace(puerto) && puerto[0] != '-' && !puerto.Contains("..", StringComparison.Ordinal) && _regexPuerto.IsMatch(puerto);
    }

    private static bool EsDireccionRedValida(string direccion)
    {
        int indice = direccion.LastIndexOf(':');
        if (indice <= 0 || indice == direccion.Length - 1)
        {
            return false;
        }

        string host = direccion[..indice];
        return _regexHost.IsMatch(host) && int.TryParse(direccion[(indice + 1)..], out int puerto) && puerto is >= 1 and <= 65535;
    }
}
