using System.Globalization;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Resultado de interpretar el ADIF de confirmaciones de un servicio.
/// </summary>
/// <param name="Confirmaciones">Confirmaciones válidas (confirmadas y con indicativo, fecha y hora correctos).</param>
/// <param name="NoConfirmadas">Registros que el servicio devuelve sin confirmar (QSL_RCVD distinto de Y).</param>
/// <param name="Invalidas">Registros sin indicativo o con fecha u hora imposibles.</param>
public sealed record ResultadoParseoConfirmaciones(
    IReadOnlyList<ConfirmacionDescargada> Confirmaciones,
    int NoConfirmadas,
    int Invalidas);

/// <summary>
/// Convierte el ADIF descargado de LoTW o eQSL en confirmaciones para cruzar con el log local.
/// Reutiliza <see cref="ParserAdif"/>.
/// </summary>
public static class ParserConfirmacionesAdif
{
    /// <summary>
    /// Interpreta el contenido ADIF de confirmaciones.
    /// Una fila cuenta como confirmada si trae QSL_RCVD=Y, o si no trae QSL_RCVD pero sí QSLRDATE.
    /// </summary>
    /// <param name="contenidoAdif">Contenido ADIF descargado.</param>
    /// <returns>Confirmaciones válidas y recuentos de filas descartadas.</returns>
    /// <exception cref="ArgumentNullException">Si el contenido es null.</exception>
    public static ResultadoParseoConfirmaciones Parsear(string contenidoAdif)
    {
        ArgumentNullException.ThrowIfNull(contenidoAdif);

        ResultadoParserAdif lectura = ParserAdif.Parsear(contenidoAdif);
        List<ConfirmacionDescargada> confirmaciones = new();
        int noConfirmadas = 0;
        int invalidas = 0;

        foreach (RegistroAdif registro in lectura.Registros)
        {
            string? recibida = registro["QSL_RCVD"];
            string? fechaRecepcion = registro["QSLRDATE"];
            bool confirmada = string.IsNullOrWhiteSpace(recibida)
                ? !string.IsNullOrWhiteSpace(fechaRecepcion)
                : string.Equals(recibida.Trim(), "Y", StringComparison.OrdinalIgnoreCase);

            if (!confirmada)
            {
                noConfirmadas++;
                continue;
            }

            DateTimeOffset? fechaHora = ParsearFechaHora(registro.FechaQso, registro.HoraInicio);
            if (string.IsNullOrWhiteSpace(registro.Indicativo) || fechaHora is null)
            {
                invalidas++;
                continue;
            }

            double? frecuencia = null;
            if (double.TryParse(registro.Frecuencia, NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz) && mhz > 0)
            {
                frecuencia = mhz;
            }

            confirmaciones.Add(new ConfirmacionDescargada(
                registro.Indicativo.Trim(),
                fechaHora.Value,
                registro.Banda,
                frecuencia,
                registro.Modo,
                registro.SubModo,
                registro["APP_LOTW_MODEGROUP"],
                registro["APP_LOTW_OWNCALL"] ?? registro.IndicativoPropio,
                ParsearFecha(fechaRecepcion)));
        }

        return new ResultadoParseoConfirmaciones(confirmaciones, noConfirmadas, invalidas);
    }

    private static DateTimeOffset? ParsearFecha(string? fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha) || fecha.Trim().Length != 8)
        {
            return null;
        }

        return DateTime.TryParseExact(
            fecha.Trim(),
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out DateTime valor)
            ? new DateTimeOffset(valor, TimeSpan.Zero)
            : null;
    }

    private static DateTimeOffset? ParsearFechaHora(string? fecha, string? hora)
    {
        DateTimeOffset? dia = ParsearFecha(fecha);
        if (dia is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(hora))
        {
            // Sin hora no se puede cruzar con seguridad: se descarta en lugar de suponer medianoche.
            return null;
        }

        string texto = hora.Trim();
        if (texto.Length is not (4 or 6) || !texto.All(char.IsDigit))
        {
            return null;
        }

        int horas = int.Parse(texto[..2], CultureInfo.InvariantCulture);
        int minutos = int.Parse(texto[2..4], CultureInfo.InvariantCulture);
        int segundos = texto.Length == 6 ? int.Parse(texto[4..6], CultureInfo.InvariantCulture) : 0;
        if (horas > 23 || minutos > 59 || segundos > 59)
        {
            return null;
        }

        return dia.Value.AddHours(horas).AddMinutes(minutos).AddSeconds(segundos);
    }
}
