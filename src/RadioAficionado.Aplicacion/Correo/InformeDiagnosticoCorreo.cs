using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Aplicacion.Correo;

/// <summary>Construye el informe de diagnostico exportable: ajustes y bitacora de sesiones, sin contrasenas, sin huellas y sin cuerpos de mensajes.</summary>
public static class InformeDiagnosticoCorreo
{
    /// <summary>Genera el informe en texto plano.</summary>
    /// <param name="configuracion">Configuracion vigente (la contrasena nunca esta en ella).</param>
    /// <param name="sesiones">Sesiones recientes.</param>
    /// <param name="version">Version del programa que genera el informe.</param>
    /// <param name="generadoUtc">Instante de generacion.</param>
    /// <returns>Texto del informe.</returns>
    public static string Crear(ConfiguracionCorreo configuracion, IReadOnlyList<SesionCorreo> sesiones, string version, DateTimeOffset generadoUtc)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(sesiones);
        CultureInfo c = CultureInfo.InvariantCulture;
        StringBuilder t = new();
        t.AppendLine("RadioAficionado - Winlink diagnostic report");
        t.Append("Generated (UTC): ").AppendLine(generadoUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", c));
        t.Append("Version: ").AppendLine(version);
        t.AppendLine();
        t.AppendLine("[Settings]");
        t.Append("Callsign: ").AppendLine(configuracion.Indicativo);
        t.Append("Transport: ").AppendLine(configuracion.Transporte.ToString());
        t.Append("Gateway configured: ").AppendLine(string.IsNullOrWhiteSpace(configuracion.RutaPasarela) ? "no" : "yes (" + Path.GetFileName(configuracion.RutaPasarela) + ")");
        t.Append("Demo mode: ").AppendLine(configuracion.ModoDemostracion ? "yes" : "no");
        t.Append("Mailbox encryption at rest: ").AppendLine(configuracion.CifrarBuzon ? "yes" : "no");
        t.Append("Store password: ").AppendLine(configuracion.GuardarContrasena ? "yes" : "no");
        t.Append("Radio notice accepted: ").AppendLine(configuracion.AvisoLegalAceptado ? "yes" : "no");
        t.Append("Warn size / max size (bytes): ").Append(configuracion.UmbralAvisoBytes.ToString(c)).Append(" / ").AppendLine(configuracion.TamanoMaximoBytes.ToString(c));
        t.Append("Session max time (min): ").AppendLine(configuracion.TiempoMaximoSesionMinutos.ToString(c));
        t.Append("Scheduled sessions: ").AppendLine(configuracion.SesionesProgramadas ? "every " + PlanificadorSesiones.AplicarMinimo(configuracion.IntervaloProgramadoMinutos, out _).ToString(c) + " min" : "off");
        t.AppendLine();
        t.AppendLine("[Sessions] (newest first)");
        foreach (SesionCorreo s in sesiones)
        {
            t.Append(s.Inicio.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", c)).Append("Z ")
                .Append(s.Transporte).Append(' ')
                .Append(s.Resultado).Append(" cause=").Append(s.Causa ?? "-")
                .Append(" sent=").Append(s.Enviados.ToString(c)).Append(" recv=").Append(s.Recibidos.ToString(c))
                .Append(" bytes=").Append(s.BytesEnviados.ToString(c)).Append('/').Append(s.BytesRecibidos.ToString(c));
            if (s.Fin is DateTimeOffset fin)
            {
                t.Append(" duration=").Append(((int)(fin - s.Inicio).TotalSeconds).ToString(c)).Append('s');
            }

            t.AppendLine();
        }

        t.AppendLine();
        t.AppendLine("No passwords, key material or message bodies are included in this report.");
        return t.ToString();
    }
}
