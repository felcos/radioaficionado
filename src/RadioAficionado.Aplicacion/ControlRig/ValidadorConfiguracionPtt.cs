using System.Text.RegularExpressions;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.ControlRig;

/// <summary>
/// Valida los ajustes de PTT de un perfil: rangos, plataforma, formato del dispositivo, del chip y de la linea.
/// </summary>
/// <remarks>
/// <para>Lo usa <see cref="ValidadorPerfilRadio"/>, de modo que la misma validacion vale para la pantalla local, el relay y la importacion.</para>
/// <para>No comprueba que el dispositivo exista (el perfil se puede guardar con la tarjeta desenchufada; al activarlo se explica el motivo).</para>
/// </remarks>
public static class ValidadorConfiguracionPtt
{
    private static readonly Regex _regexChip = new(@"^gpiochip[0-9]{1,4}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Campo con el que se informan los errores de este bloque (prefijo).</summary>
    public const string PrefijoCampo = "Ptt.";

    /// <summary>
    /// Valida los ajustes de PTT del perfil.
    /// </summary>
    /// <param name="perfil">Perfil.</param>
    /// <param name="esLocal">True si lo crea el usuario delante del PC de casa (solo entonces se rechaza un metodo no disponible en el sistema).</param>
    /// <param name="esLinux">True si el sistema es Linux.</param>
    /// <returns>Errores (vacio si es valido).</returns>
    public static IReadOnlyList<ErrorPerfil> Validar(PerfilRadio perfil, bool esLocal, bool esLinux)
    {
        ArgumentNullException.ThrowIfNull(perfil);

        List<ErrorPerfil> errores = new();
        ConfiguracionPtt? ptt = perfil.Ptt;
        if (ptt is null)
        {
            errores.Add(new ErrorPerfil("Ptt", "Los ajustes de PTT son obligatorios."));
            return errores;
        }

        if (ptt.VersionEsquema != 1)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.VersionEsquema), "Version de esquema de PTT no soportada."));
        }

        if (ptt.LimiteSegundos > ConfiguracionPtt.LimiteMaximoSegundos)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.LimiteSegundos),
                $"El limite de transmision no puede superar {ConfiguracionPtt.LimiteMaximoSegundos} s."));
        }
        else if (ptt.LimiteSegundos < ConfiguracionPtt.LimiteMinimoSegundos)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.LimiteSegundos),
                $"El limite de transmision no puede ser inferior a {ConfiguracionPtt.LimiteMinimoSegundos} s."));
        }

        if (ptt.RetardoPrevioMs is < 0 or > ConfiguracionPtt.TiempoMaximoMs)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.RetardoPrevioMs),
                $"El retardo previo debe estar entre 0 y {ConfiguracionPtt.TiempoMaximoMs} ms."));
        }

        if (ptt.ColaMs is < 0 or > ConfiguracionPtt.TiempoMaximoMs)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.ColaMs), $"La cola debe estar entre 0 y {ConfiguracionPtt.TiempoMaximoMs} ms."));
        }

        ValidarPolaridad(perfil, ptt, errores);

        switch (perfil.MetodoPtt)
        {
            case MetodoPttPerfil.TarjetaCm108:
                ValidarTarjeta(ptt, errores);
                break;

            case MetodoPttPerfil.PinGpio:
                ValidarPin(ptt, esLocal, esLinux, errores);
                break;
        }

        return errores;
    }

    private static void ValidarPolaridad(PerfilRadio perfil, ConfiguracionPtt ptt, List<ErrorPerfil> errores)
    {
        if (!ptt.PolaridadInvertida)
        {
            return;
        }

        string campo = PrefijoCampo + nameof(ConfiguracionPtt.PolaridadInvertida);
        switch (perfil.MetodoPtt)
        {
            case MetodoPttPerfil.Cat:
            case MetodoPttPerfil.Vox:
                errores.Add(new ErrorPerfil(campo, "La polaridad invertida no se aplica a la orden a la radio ni a VOX."));
                break;

            case MetodoPttPerfil.Dtr:
            case MetodoPttPerfil.Rts:
                if (perfil.TipoConexion != TipoConexionPerfil.CatNativo)
                {
                    errores.Add(new ErrorPerfil(campo, "Con el motor Hamlib las lineas DTR y RTS no admiten polaridad invertida (solo con el control directo)."));
                }

                break;
        }
    }

    private static void ValidarTarjeta(ConfiguracionPtt ptt, List<ErrorPerfil> errores)
    {
        if (ptt.PinTarjeta is < 1 or > ConfiguracionPtt.PinTarjetaMaximo)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.PinTarjeta),
                $"La salida de la tarjeta debe estar entre 1 y {ConfiguracionPtt.PinTarjetaMaximo}."));
        }

        string? ruta = ptt.Dispositivo;
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (!string.IsNullOrEmpty(ruta) && (ruta.Length > 260 || ruta.Any(char.IsControl)))
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.Dispositivo), "La ruta del dispositivo no es valida."));
        }
    }

    private static void ValidarPin(ConfiguracionPtt ptt, bool esLocal, bool esLinux, List<ErrorPerfil> errores)
    {
        if (esLocal && !esLinux)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.ChipGpio),
                "El PTT por pin de la placa solo esta disponible en Linux."));
        }

        if (!string.IsNullOrWhiteSpace(ptt.ChipGpio) && !_regexChip.IsMatch(ptt.ChipGpio))
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.ChipGpio), "El chip GPIO debe tener la forma gpiochipN."));
        }

        if (ptt.LineaGpio is < 0 or > 511)
        {
            errores.Add(new ErrorPerfil(PrefijoCampo + nameof(ConfiguracionPtt.LineaGpio), "La linea GPIO debe estar entre 0 y 511."));
        }
    }
}
