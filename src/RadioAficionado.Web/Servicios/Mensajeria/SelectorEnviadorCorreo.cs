using Microsoft.Extensions.Options;

namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Elige el <see cref="IEnviadorCorreo"/> segun la configuracion: SMTP si <c>Email:Smtp</c> esta completo; si no, el respaldo que solo registra el enlace.
/// </summary>
public static class SelectorEnviadorCorreo
{
    /// <summary>
    /// Crea el enviador adecuado.
    /// </summary>
    /// <param name="proveedor">Proveedor de servicios.</param>
    /// <returns>Enviador SMTP o de respaldo.</returns>
    public static IEnviadorCorreo Crear(IServiceProvider proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        OpcionesCorreo opciones = proveedor.GetRequiredService<IOptions<OpcionesCorreo>>().Value;
        return opciones.Smtp.EstaConfigurado
            ? ActivatorUtilities.CreateInstance<EnviadorCorreoSmtp>(proveedor)
            : ActivatorUtilities.CreateInstance<EnviadorCorreoRegistro>(proveedor);
    }
}
