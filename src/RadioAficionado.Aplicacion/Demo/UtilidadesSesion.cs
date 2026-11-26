using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Demo;

/// <summary>Utilidades para leer los eventos de una sesion como decodificaciones, contactos y marcadores.</summary>
public static class UtilidadesSesion
{
    /// <summary>Tipo de evento de decodificacion.</summary>
    public const string TipoDecodificacion = "decodificacion";

    /// <summary>Tipo de evento de contacto completado.</summary>
    public const string TipoContacto = "contacto";

    /// <summary>Tipo de evento de marcador.</summary>
    public const string TipoMarcador = "marcador";

    /// <summary>Tipo de evento de nota.</summary>
    public const string TipoNota = "nota";

    /// <summary>Tipo de evento de estado del radio.</summary>
    public const string TipoEstadoRig = "estado_rig";

    /// <summary>Identificador de periodo de 15 s al estilo de WSJT-X (<c>yyMMdd_HHmmss</c>) para un instante.</summary>
    /// <param name="instante">Instante UTC.</param>
    /// <param name="segundosPeriodo">Duracion del periodo (15 en FT8, 7,5 no se admite: se trunca a segundos enteros).</param>
    /// <returns>Identificador.</returns>
    public static string IdPeriodo(DateTimeOffset instante, int segundosPeriodo = 15)
    {
        DateTime utc = instante.UtcDateTime;
        int segundo = utc.Second - (utc.Second % Math.Max(1, segundosPeriodo));
        DateTime inicio = new(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, segundo, DateTimeKind.Utc);
        return inicio.ToString("yyMMdd_HHmmss", CultureInfo.InvariantCulture);
    }

    /// <summary>Convierte los eventos de decodificacion de una sesion en mensajes de referencia (para el comparador unico de decodificaciones).</summary>
    /// <param name="eventos">Eventos de la sesion.</param>
    /// <returns>Mensajes de referencia con origen <c>sesion</c>.</returns>
    public static IReadOnlyList<MensajeReferencia> DecodificacionesComoReferencia(IEnumerable<EventoSesion> eventos)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        List<MensajeReferencia> lista = new();
        foreach (EventoSesion e in eventos.Where(x => x.Tipo == TipoDecodificacion))
        {
            string texto = e.Texto("texto") ?? string.Empty;
            if (texto.Length == 0)
            {
                continue;
            }

            string modoTexto = e.Texto("modo") ?? "FT8";
            ModoOperacion modo = Enum.TryParse(modoTexto, true, out ModoOperacion m) ? m : ModoOperacion.FT8;
            double dt = e.Datos.TryGetValue("dt", out System.Text.Json.JsonElement d) && d.ValueKind == System.Text.Json.JsonValueKind.Number ? d.GetDouble() : 0;
            lista.Add(new MensajeReferencia(IdPeriodo(e.Utc), modo, texto, (int)(e.Entero("hz") ?? 0), (int)(e.Entero("snr") ?? 0), dt, "sesion"));
        }

        return lista;
    }

    /// <summary>Formatea las decodificaciones como lineas del historial de WSJT-X (<c>yyMMdd_HHmmss MHz Rx MODO snr dt hz mensaje</c>).</summary>
    /// <param name="eventos">Eventos de la sesion.</param>
    /// <param name="frecuenciaDialPorDefectoHz">Frecuencia de dial si el evento no la lleva.</param>
    /// <returns>Lineas de texto.</returns>
    public static IReadOnlyList<string> LineasHistorialWsjtx(IEnumerable<EventoSesion> eventos, long frecuenciaDialPorDefectoHz)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        List<string> lineas = new();
        foreach (EventoSesion e in eventos.Where(x => x.Tipo == TipoDecodificacion))
        {
            string texto = e.Texto("texto") ?? string.Empty;
            if (texto.Length == 0)
            {
                continue;
            }

            long dial = e.Entero("dialHz") ?? frecuenciaDialPorDefectoHz;
            string dt = (e.Datos.TryGetValue("dt", out System.Text.Json.JsonElement d) && d.ValueKind == System.Text.Json.JsonValueKind.Number ? d.GetDouble() : 0.0)
                .ToString("0.0", CultureInfo.InvariantCulture);
            StringBuilder linea = new();
            linea.Append(IdPeriodo(e.Utc)).Append(' ')
                .Append((dial / 1_000_000.0).ToString("0.000", CultureInfo.InvariantCulture).PadLeft(9)).Append(" Rx ")
                .Append((e.Texto("modo") ?? "FT8").PadRight(6)).Append(' ')
                .Append(((int)(e.Entero("snr") ?? 0)).ToString(CultureInfo.InvariantCulture).PadLeft(3)).Append(' ')
                .Append(dt.PadLeft(5)).Append(' ')
                .Append(((int)(e.Entero("hz") ?? 0)).ToString(CultureInfo.InvariantCulture).PadLeft(4)).Append(' ')
                .Append(texto);
            lineas.Add(linea.ToString());
        }

        return lineas;
    }
}
