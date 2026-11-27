namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Respaldo cuando no hay SMTP: solo escribe el enlace en el log del servidor para que un administrador pueda usarlo.
/// Nunca devuelve el enlace en una respuesta HTTP.
/// </summary>
public sealed class EnviadorCorreoRegistro(ILogger<EnviadorCorreoRegistro> logger) : IEnviadorCorreo
{
    private readonly ILogger<EnviadorCorreoRegistro> _logger = logger;

    /// <inheritdoc />
    public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        _logger.LogWarning(
            "SMTP no configurado (Email:Smtp). Correo para {Destinatario}, asunto {Asunto}. Enlace: {Enlace}",
            mensaje.Destinatario,
            mensaje.Asunto,
            mensaje.EnlaceSensible ?? "(sin enlace)");
        return Task.CompletedTask;
    }
}
