using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Servicio.Protocolo;

/// <summary>
/// Equivalencia entre los modos de la aplicacion y el caracter de modo que WSJT-X escribe en los mensajes Decode
/// (en Status el modo es el nombre, por ejemplo "FT8"). La cabecera NetworkMessage.hpp no define estos caracteres: proceden del
/// formato de la linea de decodificacion de WSJT-X y estan sin verificar contra una captura real (ver PENDIENTES.md).
/// </summary>
public static class MapaModosWsjtx
{
    private static readonly Dictionary<ModoOperacion, string> _aCaracter = new()
    {
        [ModoOperacion.FT8] = "~",
        [ModoOperacion.FT4] = "+",
        [ModoOperacion.JT65] = "#",
        [ModoOperacion.JT9] = "@",
        [ModoOperacion.JT4] = "$",
        [ModoOperacion.MSK144] = "&",
        [ModoOperacion.Q65] = ":",
        [ModoOperacion.FST4] = "`"
    };

    private static readonly Dictionary<string, ModoOperacion> _aModo = _aCaracter.ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);

    /// <summary>Caracter de modo de un modo (la cadena vacia si WSJT-X no define uno).</summary>
    /// <param name="modo">Modo de la aplicacion.</param>
    public static string ACaracter(ModoOperacion modo)
    {
        return _aCaracter.TryGetValue(modo, out string? caracter) ? caracter : string.Empty;
    }

    /// <summary>Convierte el texto de modo de un Decode o de un Status a un modo, aceptando el caracter y el nombre.</summary>
    /// <param name="texto">Caracter ("~") o nombre ("FT8").</param>
    public static ModoOperacion? AModo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        string limpio = texto.Trim();
        if (_aModo.TryGetValue(limpio, out ModoOperacion porCaracter))
        {
            return porCaracter;
        }

        return Enum.TryParse(limpio, ignoreCase: true, out ModoOperacion porNombre) && Enum.IsDefined(porNombre) ? porNombre : null;
    }

    /// <summary>Segundos del periodo T/R de un modo (FT8 15 s, FT4 7 s redondeados, el resto 60 s).</summary>
    /// <param name="modo">Modo.</param>
    public static uint PeriodoSegundos(ModoOperacion modo)
    {
        return modo switch
        {
            ModoOperacion.FT8 => 15,
            ModoOperacion.FT4 => 7,
            _ => 60
        };
    }
}
