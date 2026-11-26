using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Confirmaciones;

/// <summary>
/// Grupo de modo usado por LoTW para decidir si dos contactos coinciden (CW, PHONE, DATA).
/// </summary>
public enum GrupoModo
{
    /// <summary>Telegrafía.</summary>
    Cw,

    /// <summary>Fonía (SSB, AM, FM y voz digital).</summary>
    Phone,

    /// <summary>Modos digitales de datos (FT8, FT4, RTTY, PSK...).</summary>
    Data,

    /// <summary>Modo no agrupable (imagen u otro desconocido): solo coincide con el mismo nombre de modo.</summary>
    Otro
}

/// <summary>
/// Conversión de modos a su grupo, como hace LoTW.
/// </summary>
public static class GrupoModoExtensiones
{
    private static readonly string[] _prefijosDeDatos =
    {
        "PSK", "QPSK", "MFSK", "OLIVIA", "JT", "THOR", "DOMINO", "MT63", "FSK", "RTTY", "ASCI", "PKT",
        "PACKET", "PACTOR", "PAC", "PAX", "HELL", "CONTESTIA", "FST", "Q65", "QRA", "JS8", "MSK", "WSPR",
        "ROS", "TOR", "AMTOR", "VARA", "ARDOP", "WINMOR", "FT", "ISCAT", "OPERA", "FSQ", "CHIP", "THROB",
        "T10", "V4", "DATA", "DIGITAL", "DYNAMIC", "CLO"
    };

    /// <summary>
    /// Obtiene el grupo de un modo de operación del dominio.
    /// </summary>
    /// <param name="modo">Modo de operación.</param>
    /// <returns>Grupo de modo.</returns>
    public static GrupoModo ObtenerGrupo(this ModoOperacion modo)
    {
        return modo switch
        {
            ModoOperacion.CW => GrupoModo.Cw,
            ModoOperacion.SSB or ModoOperacion.AM or ModoOperacion.FM or
            ModoOperacion.DIGITALVOICE or ModoOperacion.VOI => GrupoModo.Phone,
            ModoOperacion.SSTV or ModoOperacion.FAX or ModoOperacion.ATV => GrupoModo.Otro,
            _ => GrupoModo.Data
        };
    }

    /// <summary>
    /// Obtiene el grupo a partir de las cadenas de un registro ADIF. Si el registro trae el grupo
    /// explícito (por ejemplo APP_LoTW_MODEGROUP) tiene prioridad sobre el modo.
    /// </summary>
    /// <param name="modo">Valor del campo MODE.</param>
    /// <param name="subModo">Valor del campo SUBMODE.</param>
    /// <param name="grupoExplicito">Grupo explícito (CW, PHONE, DATA) si el servicio lo informa.</param>
    /// <returns>Grupo de modo, o <see cref="GrupoModo.Otro"/> si no se reconoce.</returns>
    public static GrupoModo ObtenerGrupoDesdeAdif(string? modo, string? subModo, string? grupoExplicito)
    {
        if (!string.IsNullOrWhiteSpace(grupoExplicito))
        {
            switch (grupoExplicito.Trim().ToUpperInvariant())
            {
                case "CW":
                    return GrupoModo.Cw;
                case "PHONE":
                    return GrupoModo.Phone;
                case "DATA":
                    return GrupoModo.Data;
            }
        }

        foreach (string? candidato in new[] { modo, subModo })
        {
            if (string.IsNullOrWhiteSpace(candidato))
            {
                continue;
            }

            string texto = candidato.Trim().ToUpperInvariant();
            if (texto is "USB" or "LSB" or "PHONE" or "SSB" or "AM" or "FM" or "DIGITALVOICE" or "C4FM" or "DSTAR" or "DMR" or "FREEDV" or "M17")
            {
                return GrupoModo.Phone;
            }

            if (texto is "CW" or "PCW")
            {
                return GrupoModo.Cw;
            }

            if (_prefijosDeDatos.Any(p => texto.StartsWith(p, StringComparison.Ordinal)))
            {
                return GrupoModo.Data;
            }
        }

        return GrupoModo.Otro;
    }
}
