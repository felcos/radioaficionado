namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Mensaje de correo de texto plano que la Web envia a sus usuarios (verificacion, restablecimiento).
/// </summary>
/// <param name="Destinatario">Direccion de correo del destinatario.</param>
/// <param name="Asunto">Asunto del mensaje.</param>
/// <param name="Cuerpo">Cuerpo en texto plano.</param>
/// <param name="EnlaceSensible">Enlace con token incluido en el cuerpo; solo lo usa el enviador de respaldo para registrarlo en el log del servidor.</param>
public sealed record MensajeCorreo(string Destinatario, string Asunto, string Cuerpo, string? EnlaceSensible = null);

/// <summary>
/// Envia correo electronico transaccional. Implementaciones: SMTP configurable y respaldo que solo registra el enlace.
/// </summary>
public interface IEnviadorCorreo
{
    /// <summary>
    /// Envia un mensaje.
    /// </summary>
    /// <param name="mensaje">Mensaje a enviar.</param>
    /// <param name="cancelacion">Token de cancelacion.</param>
    /// <returns>Tarea que termina cuando el mensaje se ha entregado al servidor de correo (o registrado).</returns>
    Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancelacion = default);
}
