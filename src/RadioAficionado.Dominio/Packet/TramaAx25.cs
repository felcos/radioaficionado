using System.Globalization;
using System.Text.RegularExpressions;

namespace RadioAficionado.Dominio.Packet;

/// <summary>
/// Direccion AX.25 de 7 bytes: indicativo de hasta 6 caracteres, variante (SSID, 0 a 15) y marca de repetido (bit H).
/// </summary>
/// <param name="Indicativo">Indicativo o nombre de 1 a 6 caracteres entre A-Z y 0-9, en mayusculas.</param>
/// <param name="Ssid">Variante (0 a 15).</param>
/// <param name="Repetido">True si la trama ya ha pasado por este repetidor (bit H, se escribe <c>*</c>).</param>
public sealed record DireccionAx25(string Indicativo, int Ssid = 0, bool Repetido = false)
{
    private static readonly Regex _patron = new("^[A-Z0-9]{1,6}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Texto <c>INDICATIVO-SSID</c> (sin variante si es 0) y <c>*</c> si esta marcada como repetida.</summary>
    public override string ToString() => TextoSinMarca + (Repetido ? "*" : string.Empty);

    /// <summary>Texto <c>INDICATIVO-SSID</c> sin la marca de repetido.</summary>
    public string TextoSinMarca => Ssid == 0 ? Indicativo : Indicativo + "-" + Ssid.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Interpreta un texto <c>EA4ABC-9</c> o <c>WIDE2-1*</c> como direccion AX.25.
    /// </summary>
    /// <param name="texto">Texto a interpretar.</param>
    /// <param name="direccion">Resultado.</param>
    /// <returns>True si es una direccion valida de AX.25 (indicativo de 1 a 6 caracteres y variante de 0 a 15).</returns>
    public static bool TryParse(string? texto, out DireccionAx25 direccion)
    {
        direccion = new DireccionAx25("NOCALL");
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        string limpio = texto.Trim().ToUpperInvariant();
        bool repetido = false;
        if (limpio.EndsWith('*'))
        {
            repetido = true;
            limpio = limpio[..^1];
        }

        int ssid = 0;
        int guion = limpio.IndexOf('-');
        if (guion >= 0)
        {
            string cola = limpio[(guion + 1)..];
            if (cola.Length is 0 or > 2 || !int.TryParse(cola, NumberStyles.None, CultureInfo.InvariantCulture, out ssid) || ssid > 15)
            {
                return false;
            }

            limpio = limpio[..guion];
        }

        if (!_patron.IsMatch(limpio))
        {
            return false;
        }

        direccion = new DireccionAx25(limpio, ssid, repetido);
        return true;
    }
}

/// <summary>Familia de una trama AX.25 segun su campo de control.</summary>
public enum FamiliaTramaAx25
{
    /// <summary>Trama de informacion (I), usada en modo conectado.</summary>
    Informacion = 0,

    /// <summary>Trama de supervision (S).</summary>
    Supervision = 1,

    /// <summary>Trama no numerada (U), por ejemplo UI.</summary>
    NoNumerada = 2
}

/// <summary>
/// Trama AX.25 decodificada: destino, origen, hasta 8 repetidores, campo de control, PID y datos.
/// </summary>
/// <param name="Destino">Direccion de destino.</param>
/// <param name="Origen">Direccion de origen.</param>
/// <param name="Repetidores">Ruta de repetidores (0 a 8) con su marca de repetido.</param>
/// <param name="Control">Campo de control (0x03 = UI).</param>
/// <param name="Pid">Identificador de protocolo (0xF0 = sin capa 3), o null si la trama no lo lleva (S y la mayoria de U).</param>
/// <param name="Informacion">Campo de informacion.</param>
public sealed record TramaAx25(
    DireccionAx25 Destino,
    DireccionAx25 Origen,
    IReadOnlyList<DireccionAx25> Repetidores,
    byte Control,
    byte? Pid,
    byte[] Informacion)
{
    /// <summary>Campo de control de una trama UI.</summary>
    public const byte ControlUi = 0x03;

    /// <summary>PID de una trama sin protocolo de capa 3 (el que usa APRS).</summary>
    public const byte PidSinCapa3 = 0xF0;

    /// <summary>Numero maximo de repetidores que admite AX.25 en la ruta.</summary>
    public const int MaximoRepetidores = 8;

    /// <summary>Familia de la trama segun el campo de control.</summary>
    public FamiliaTramaAx25 Familia => (Control & 0x01) == 0 ? FamiliaTramaAx25.Informacion : (Control & 0x03) == 0x01 ? FamiliaTramaAx25.Supervision : FamiliaTramaAx25.NoNumerada;

    /// <summary>True si es una trama de informacion no numerada (UI), la que usa APRS.</summary>
    public bool EsUi => (Control & 0xEF) == ControlUi;

    /// <summary>Crea una trama UI de APRS (control 0x03, PID 0xF0).</summary>
    /// <param name="destino">Destino (por ejemplo el tocall <c>APRS</c>).</param>
    /// <param name="origen">Origen.</param>
    /// <param name="repetidores">Ruta de repetidores.</param>
    /// <param name="informacion">Campo de informacion.</param>
    /// <returns>La trama.</returns>
    public static TramaAx25 CrearUi(DireccionAx25 destino, DireccionAx25 origen, IReadOnlyList<DireccionAx25> repetidores, byte[] informacion)
    {
        return new TramaAx25(destino, origen, repetidores, ControlUi, PidSinCapa3, informacion);
    }
}
