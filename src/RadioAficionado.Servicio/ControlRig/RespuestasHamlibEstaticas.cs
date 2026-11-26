using System.Text;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Respuestas fijas del proxy rigctl a las ordenes de descubrimiento del cliente <c>NET rigctl</c> de Hamlib (modelo 2).
/// </summary>
/// <remarks>
/// El formato de <c>\dump_state</c> (version de protocolo 1) se tomo de la salida real de <c>rigctld -m 1</c> de Hamlib 4.6.1
/// (copia de WSJT-X), que es la que lee <c>netrigctl</c>. El contenido es CONSERVADOR y FIJO: anuncia solo lo que el proxy atiende
/// (frecuencia, modo, PTT, VFO A/B), ninguna funcion, nivel ni parametro, y ningun dato del radio real ni del usuario. Asi el cliente
/// no intenta ordenes que el proxy rechaza por seguridad (configuracion del radio).
/// </remarks>
public static class RespuestasHamlibEstaticas
{
    /// <summary>Version de protocolo de rigctld que se declara (1, la de Hamlib 4.x).</summary>
    public const int VersionProtocolo = 1;

    /// <summary>Modelo declarado: 2 = NET rigctl (el propio proxy).</summary>
    public const int ModeloDeclarado = 2;

    /// <summary>Mascara de modos admitidos: AM CW USB LSB RTTY FM WFM CWR RTTYR.</summary>
    private const string MascaraModos = "0x1ff";

    /// <summary>VFO A y VFO B.</summary>
    private const string MascaraVfo = "0x3";

    /// <summary>Una sola antena.</summary>
    private const string MascaraAntenas = "0x1";

    /// <summary>Respuesta a <c>\dump_state</c>.</summary>
    public static string DumpState { get; } = ConstruirDumpState();

    /// <summary>Respuesta a <c>\dump_caps</c> (resumen minimo y fijo).</summary>
    public static string DumpCaps { get; } = ConstruirDumpCaps();

    private static string ConstruirDumpState()
    {
        StringBuilder sb = new();
        sb.Append("1\n");                                // version de protocolo
        sb.Append("2\n");                                // modelo
        sb.Append("0\n");                                // region ITU
        // Rangos RX y TX (150 kHz a 1,5 GHz) y su terminador; el TX tambien se declara para que el cliente permita el PTT.
        sb.Append($"150000.000000 1500000000.000000 {MascaraModos} -1 -1 {MascaraVfo} {MascaraAntenas}\n");
        sb.Append("0 0 0 0 0 0 0\n");
        sb.Append($"150000.000000 1500000000.000000 {MascaraModos} 5000 100000 {MascaraVfo} {MascaraAntenas}\n");
        sb.Append("0 0 0 0 0 0 0\n");
        // Pasos de sintonia: 1 Hz para todos los modos, y terminador.
        sb.Append($"{MascaraModos} 1\n");
        sb.Append($"{MascaraModos} 0\n");
        sb.Append("0 0\n");
        // Filtros por modo: USB/LSB, CW, RTTY, AM, FM; y terminador.
        sb.Append("0xc 2400\n0xc 0\n0x2 500\n0x2 0\n0x10 300\n0x10 0\n0x1 8000\n0x1 0\n0x20 15000\n0x20 0\n");
        sb.Append("0 0\n");
        sb.Append("0\n");                                // max RIT
        sb.Append("0\n");                                // max XIT
        sb.Append("0\n");                                // max IF shift
        sb.Append("0\n");                                // anuncios
        sb.Append('\n');                                 // preamplificadores (ninguno)
        sb.Append('\n');                                 // atenuadores (ninguno)
        sb.Append("0x0\n0x0\n0x0\n0x0\n0x0\n0x0\n");     // funciones, niveles y parametros (get y set): ninguno
        return sb.ToString();
    }

    private static string ConstruirDumpCaps()
    {
        StringBuilder sb = new();
        sb.Append("Caps dump for model: 2\n");
        sb.Append("Model name:\tRadioAficionado (radio compartido)\n");
        sb.Append("Mfg name:\tRadioAficionado\n");
        sb.Append("Backend status:\tStable\n");
        sb.Append("Rig type:\tTransceiver\n");
        sb.Append("PTT type:\tRig capable\n");
        sb.Append("Port type:\tNetwork link\n");
        sb.Append("Has targetable VFO:\tN\n");
        sb.Append("Mode list: AM CW USB LSB RTTY FM WFM CWR RTTYR\n");
        sb.Append("VFO list: VFOA VFOB\n");
        sb.Append("Can set Frequency:\tY\nCan get Frequency:\tY\n");
        sb.Append("Can set Mode:\tY\nCan get Mode:\tY\n");
        sb.Append("Can set PTT:\tY\nCan get PTT:\tY\n");
        sb.Append("Can get VFO:\tY\nCan set VFO:\tN\n");
        sb.Append("Can set Conf:\tN\nCan get Conf:\tN\n");
        sb.Append("Can set Level:\tN\nCan get Level:\tN\n");
        sb.Append("Can set Func:\tN\nCan get Func:\tN\n");
        sb.Append("Can set Power Stat:\tN\nCan get Power Stat:\tY\n");
        sb.Append("Overall backend warnings: 0\n");
        sb.Append("RPRT 0\n");
        return sb.ToString();
    }
}
