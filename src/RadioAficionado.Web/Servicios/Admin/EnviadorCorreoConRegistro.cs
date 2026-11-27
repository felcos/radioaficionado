using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Decorador que anota en el registro del panel cada envio (correcto o fallido) y relanza el error original.</summary>
/// <param name="interno">Enviador real.</param>
/// <param name="registro">Registro en memoria.</param>
public sealed class EnviadorCorreoConRegistro(IEnviadorCorreo interno, RegistroPanelAdmin registro) : IEnviadorCorreo
{
    /// <summary>Enviador real al que se delega (SMTP o respaldo de registro).</summary>
    public IEnviadorCorreo Interno { get; } = interno;

    /// <inheritdoc />
    public async Task EnviarAsync(MensajeCorreo mensaje, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        try
        {
            await Interno.EnviarAsync(mensaje, cancelacion);
            registro.AnotarEnvio(mensaje.Destinatario, mensaje.Asunto, correcto: true);
        }
        catch (Exception ex)
        {
            registro.AnotarEnvio(mensaje.Destinatario, mensaje.Asunto, correcto: false, ex.GetType().Name + ": " + ex.Message);
            throw;
        }
    }
}
