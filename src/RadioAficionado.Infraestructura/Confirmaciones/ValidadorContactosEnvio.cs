using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Resultado de validar los contactos pendientes de un envío.
/// </summary>
/// <param name="Validos">Contactos que se pueden enviar.</param>
/// <param name="Incidencias">Contactos descartados con el motivo y cómo corregirlo.</param>
public sealed record ResultadoValidacionEnvio(IReadOnlyList<Qso> Validos, IReadOnlyList<IncidenciaEnvio> Incidencias);

/// <summary>
/// Validación previa de contactos antes de enviarlos: datos que faltan, fechas imposibles,
/// banda desconocida, ubicación de LoTW ausente y duplicados. Es una función pura y no envía nada.
/// </summary>
public static class ValidadorContactosEnvio
{
    private const string IndicativoPropioMarcador = "N0CALL";
    private static readonly DateTimeOffset _primeraFechaPosible = new(1945, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _margenFuturo = TimeSpan.FromMinutes(5);

    private readonly record struct ClaveDuplicado(string Contacto, string Propio, BandaRadio Banda, ModoOperacion Modo);

    /// <summary>
    /// Valida los contactos pendientes.
    /// </summary>
    /// <param name="pendientes">Contactos candidatos al envío.</param>
    /// <param name="yaEnviados">Contactos ya enviados o confirmados en ese servicio (referencia para detectar duplicados).</param>
    /// <param name="servicio">Servicio de destino.</param>
    /// <param name="configuracionLoTW">Configuración de LoTW (para comprobar la ubicación por indicativo).</param>
    /// <param name="ahora">Instante actual (UTC).</param>
    /// <param name="toleranciaDuplicados">Margen de tiempo para considerar duplicados.</param>
    /// <returns>Contactos válidos e incidencias.</returns>
    public static ResultadoValidacionEnvio Validar(
        IReadOnlyList<Qso> pendientes,
        IReadOnlyList<Qso> yaEnviados,
        ServicioExterno servicio,
        ConfiguracionLoTW configuracionLoTW,
        DateTimeOffset ahora,
        TimeSpan toleranciaDuplicados)
    {
        ArgumentNullException.ThrowIfNull(pendientes);
        ArgumentNullException.ThrowIfNull(yaEnviados);
        ArgumentNullException.ThrowIfNull(configuracionLoTW);

        List<IncidenciaEnvio> incidencias = new();
        List<Qso> candidatos = new();

        foreach (Qso qso in pendientes)
        {
            IncidenciaEnvio? incidencia = ValidarIndividual(qso, servicio, configuracionLoTW, ahora);
            if (incidencia is null)
            {
                candidatos.Add(qso);
            }
            else
            {
                incidencias.Add(incidencia);
            }
        }

        Dictionary<ClaveDuplicado, List<DateTime>> horasEnviadas = new();
        foreach (Qso enviado in yaEnviados)
        {
            ClaveDuplicado? clave = CrearClave(enviado);
            if (clave is null)
            {
                continue;
            }

            if (!horasEnviadas.TryGetValue(clave.Value, out List<DateTime>? horas))
            {
                horas = new List<DateTime>();
                horasEnviadas[clave.Value] = horas;
            }

            horas.Add(enviado.FechaHoraInicio.UtcDateTime);
        }

        foreach (List<DateTime> horas in horasEnviadas.Values)
        {
            horas.Sort();
        }

        Dictionary<ClaveDuplicado, (DateTime Hora, Guid Id)> ultimoAceptado = new();
        List<Qso> validos = new();

        foreach (Qso qso in candidatos.OrderBy(q => q.FechaHoraInicio.UtcDateTime))
        {
            ClaveDuplicado? clave = CrearClave(qso);
            DateTime hora = qso.FechaHoraInicio.UtcDateTime;

            if (clave is not null)
            {
                bool repetidoDeEnviado = horasEnviadas.TryGetValue(clave.Value, out List<DateTime>? enviadas) &&
                                         HayHoraCercana(enviadas, hora, toleranciaDuplicados);
                bool repetidoDePendiente = ultimoAceptado.TryGetValue(clave.Value, out (DateTime Hora, Guid Id) previo) &&
                                           (hora - previo.Hora).Duration() <= toleranciaDuplicados;

                if (repetidoDeEnviado || repetidoDePendiente)
                {
                    string motivo = repetidoDeEnviado
                        ? "Parece repetido de un contacto ya enviado a este servicio (mismo indicativo, banda y modo con hora muy próxima). Elimina el duplicado del log si lo es."
                        : "Parece repetido de otro contacto pendiente (mismo indicativo, banda y modo con hora muy próxima). Elimina el duplicado del log si lo es.";
                    incidencias.Add(new IncidenciaEnvio(qso.Id, TipoIncidenciaEnvio.Duplicado, motivo));
                    continue;
                }

                ultimoAceptado[clave.Value] = (hora, qso.Id);
            }

            validos.Add(qso);
        }

        return new ResultadoValidacionEnvio(validos, incidencias);
    }

    private static IncidenciaEnvio? ValidarIndividual(Qso qso, ServicioExterno servicio, ConfiguracionLoTW lotw, DateTimeOffset ahora)
    {
        string propio = qso.IndicativoPropio.Valor;
        if (string.Equals(propio, IndicativoPropioMarcador, StringComparison.OrdinalIgnoreCase))
        {
            return new IncidenciaEnvio(
                qso.Id,
                TipoIncidenciaEnvio.DatosFaltantes,
                "El indicativo propio no está informado (N0CALL). Edita el contacto e indica tu indicativo.");
        }

        if (qso.FechaHoraInicio > ahora + _margenFuturo || (qso.FechaHoraFin.HasValue && qso.FechaHoraFin.Value > ahora + _margenFuturo))
        {
            return new IncidenciaEnvio(qso.Id, TipoIncidenciaEnvio.FechaImposible, "La fecha del contacto es futura. Corrige la fecha y hora (UTC).");
        }

        if (qso.FechaHoraInicio < _primeraFechaPosible)
        {
            return new IncidenciaEnvio(qso.Id, TipoIncidenciaEnvio.FechaImposible, "La fecha del contacto es anterior a 1945. Corrige la fecha.");
        }

        if (qso.FechaHoraFin.HasValue && qso.FechaHoraFin.Value < qso.FechaHoraInicio)
        {
            return new IncidenciaEnvio(qso.Id, TipoIncidenciaEnvio.FechaImposible, "La hora de fin es anterior a la de inicio. Corrige las horas.");
        }

        if (qso.Frecuencia.ObtenerBanda() is null)
        {
            return new IncidenciaEnvio(
                qso.Id,
                TipoIncidenciaEnvio.BandaDesconocida,
                "La frecuencia no pertenece a ninguna banda de radioaficionado. Corrige la frecuencia.");
        }

        if (servicio == ServicioExterno.LoTW && string.IsNullOrWhiteSpace(lotw.ObtenerUbicacion(propio)))
        {
            return new IncidenciaEnvio(
                qso.Id,
                TipoIncidenciaEnvio.SinUbicacion,
                $"No hay ubicación de estación de TQSL configurada para {propio}. Añádela en la configuración de LoTW.");
        }

        return null;
    }

    private static ClaveDuplicado? CrearClave(Qso qso)
    {
        BandaRadio? banda = qso.Frecuencia.ObtenerBanda();
        if (banda is null)
        {
            return null;
        }

        return new ClaveDuplicado(
            NormalizadorIndicativo.Normalizar(qso.IndicativoContacto.Valor),
            NormalizadorIndicativo.Normalizar(qso.IndicativoPropio.Valor),
            banda.Value,
            qso.Modo);
    }

    private static bool HayHoraCercana(List<DateTime> horasOrdenadas, DateTime hora, TimeSpan tolerancia)
    {
        int indice = horasOrdenadas.BinarySearch(hora - tolerancia);
        if (indice < 0)
        {
            indice = ~indice;
        }

        return indice < horasOrdenadas.Count && horasOrdenadas[indice] <= hora + tolerancia;
    }
}
