using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Obtiene contraseñas de servicios externos priorizando el almacén protegido. Si todavía hay una contraseña
/// en memoria (configuración heredada) la migra al almacén y vacía el campo en claro.
/// </summary>
internal static class ResolutorCredenciales
{
    /// <summary>Nombre del secreto de contraseña dentro del almacén.</summary>
    internal const string NombrePassword = "password";

    /// <summary>
    /// Obtiene la contraseña de una cuenta.
    /// </summary>
    /// <param name="almacen">Almacén protegido, o null si no hay (se usa el valor en memoria).</param>
    /// <param name="servicio">Servicio al que pertenece la cuenta.</param>
    /// <param name="cuenta">Cuenta (usuario o email).</param>
    /// <param name="valorEnMemoria">Contraseña en memoria de la configuración.</param>
    /// <param name="vaciarEnMemoria">Acción que vacía la contraseña en memoria tras migrarla.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>La contraseña, o cadena vacía si no hay ninguna.</returns>
    internal static async Task<string> ObtenerPasswordAsync(
        IAlmacenCredenciales? almacen,
        ServicioExterno servicio,
        string cuenta,
        string valorEnMemoria,
        Action vaciarEnMemoria,
        CancellationToken ct)
    {
        if (almacen is null || string.IsNullOrWhiteSpace(cuenta))
        {
            return valorEnMemoria;
        }

        if (!string.IsNullOrWhiteSpace(valorEnMemoria))
        {
            await almacen.GuardarAsync(servicio, cuenta, NombrePassword, valorEnMemoria, ct).ConfigureAwait(false);
            vaciarEnMemoria();
            return valorEnMemoria;
        }

        string? guardada = await almacen.ObtenerAsync(servicio, cuenta, NombrePassword, ct).ConfigureAwait(false);
        return guardada ?? string.Empty;
    }
}
