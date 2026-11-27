using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Enviador SMTP basado en <see cref="SmtpClient"/> con la configuracion <c>Email:Smtp</c>.
/// </summary>
public sealed class EnviadorCorreoSmtp(IOptions<OpcionesCorreo> opciones, ILogger<EnviadorCorreoSmtp> logger) : IEnviadorCorreo
{
    private readonly OpcionesSmtp _smtp = opciones.Value.Smtp;
    private readonly ILogger<EnviadorCorreoSmtp> _logger = logger;

    /// <inheritdoc />
    public async Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        if (string.IsNullOrWhiteSpace(_smtp.Remitente) || string.IsNullOrWhiteSpace(_smtp.Host))
        {
            throw new InvalidOperationException("SMTP a medio configurar: faltan Email:Smtp:Host o Email:Smtp:Remitente.");
        }

        using SmtpClient cliente = new(_smtp.Host, _smtp.Puerto)
        {
            EnableSsl = _smtp.UsarSsl,
            Timeout = 15000
        };

        if (!string.IsNullOrWhiteSpace(_smtp.Usuario))
        {
            cliente.Credentials = new NetworkCredential(_smtp.Usuario, _smtp.Contrasena);
        }

        using MailMessage correo = new()
        {
            From = new MailAddress(_smtp.Remitente, _smtp.NombreRemitente),
            Subject = mensaje.Asunto,
            Body = mensaje.Cuerpo,
            IsBodyHtml = false
        };
        correo.To.Add(mensaje.Destinatario);

        await cliente.SendMailAsync(correo, cancelacion);
        _logger.LogInformation("Correo enviado por SMTP (asunto: {Asunto}).", mensaje.Asunto);
    }
}
