using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Genera el informe CSV de pendientes de confirmación: contactos por enviar, enviados sin confirmar y rechazados, por servicio.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> que el usuario vea de un vistazo qué falta por servicio (o lo lleve a una hoja de cálculo).</para>
/// <para><b>Seguridad:</b> los valores que empiezan por <c>=</c>, <c>+</c>, <c>-</c> o <c>@</c> se neutralizan para evitar la inyección de fórmulas al abrir el CSV en una hoja de cálculo.</para>
/// </remarks>
public static class ExportadorPendientesConfirmaciones
{
    /// <summary>Cabecera del CSV (independiente del idioma para que sea procesable).</summary>
    public const string Cabecera = "servicio,situacion,indicativo,fecha_utc,banda,modo,indicativo_propio,fecha_envio_utc,motivo";

    /// <summary>
    /// Construye el CSV.
    /// </summary>
    /// <param name="contactos">Contactos del log.</param>
    /// <param name="registros">Registros de confirmación existentes.</param>
    /// <returns>Contenido CSV con cabecera y saltos de línea CRLF.</returns>
    public static string Generar(IReadOnlyList<Qso> contactos, IReadOnlyList<RegistroConfirmacion> registros)
    {
        ArgumentNullException.ThrowIfNull(contactos);
        ArgumentNullException.ThrowIfNull(registros);

        Dictionary<(Guid, ServicioExterno), RegistroConfirmacion> porClave = registros
            .ToDictionary(r => (r.QsoId, r.Servicio));

        StringBuilder csv = new();
        csv.Append(Cabecera).Append("\r\n");

        ServicioExterno[] servicios =
        {
            ServicioExterno.LoTW, ServicioExterno.EQsl, ServicioExterno.ClubLog, ServicioExterno.QslPapel
        };

        foreach (ServicioExterno servicio in servicios)
        {
            foreach (Qso qso in contactos.OrderBy(q => q.FechaHoraInicio.UtcDateTime))
            {
                porClave.TryGetValue((qso.Id, servicio), out RegistroConfirmacion? registro);
                string? situacion = ObtenerSituacion(registro, servicio);
                if (situacion is null)
                {
                    continue;
                }

                string[] campos =
                {
                    servicio.ToString(),
                    situacion,
                    qso.IndicativoContacto.Valor,
                    qso.FechaHoraInicio.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                    qso.Frecuencia.ObtenerBanda().ObtenerEtiqueta(),
                    qso.Modo.ObtenerNombreAdif(),
                    qso.IndicativoPropio.Valor,
                    registro?.FechaEnvio?.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
                    registro?.Motivo ?? string.Empty
                };

                csv.Append(string.Join(',', campos.Select(Escapar))).Append("\r\n");
            }
        }

        return csv.ToString();
    }

    /// <summary>
    /// Escapa un valor para CSV: neutraliza fórmulas y entrecomilla si contiene separadores o saltos de línea.
    /// </summary>
    /// <param name="valor">Valor original.</param>
    /// <returns>Valor seguro para el CSV.</returns>
    public static string Escapar(string? valor)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(valor))
        {
            return string.Empty;
        }

        string seguro = valor;
        if (seguro[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            seguro = "'" + seguro;
        }

        if (seguro.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
        {
            seguro = "\"" + seguro.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return seguro;
    }

    private static string? ObtenerSituacion(RegistroConfirmacion? registro, ServicioExterno servicio)
    {
        if (registro is null)
        {
            return "PorEnviar";
        }

        return registro.Estado switch
        {
            EstadoConfirmacion.SinEnviar => "PorEnviar",
            EstadoConfirmacion.Rechazado => "Rechazado",
            // Club Log no devuelve confirmaciones: un contacto enviado a Club Log no queda "pendiente de confirmar".
            EstadoConfirmacion.Enviado => servicio == ServicioExterno.ClubLog ? null : "EnviadoSinConfirmar",
            _ => null
        };
    }
}
