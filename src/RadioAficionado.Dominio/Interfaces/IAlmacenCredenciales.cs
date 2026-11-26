namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Almacén de credenciales (contraseñas, claves de API) cifradas en el equipo del usuario.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> guardar de forma segura las credenciales de LoTW, eQSL y Club Log. Nunca salen del equipo
/// y no aparecen en ficheros de configuración legibles ni en registros (Art. 6).</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Seguridad.AlmacenCredencialesProtegido</c>.</para>
/// <para><b>Registro DI:</b> Singleton en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// </remarks>
public interface IAlmacenCredenciales
{
    /// <summary>
    /// Guarda (o reemplaza) un secreto cifrado.
    /// </summary>
    /// <param name="servicio">Servicio al que pertenece.</param>
    /// <param name="cuenta">Cuenta o indicativo al que pertenece (por ejemplo EA4ABC).</param>
    /// <param name="nombreSecreto">Nombre del secreto (por ejemplo "password" o "apikey").</param>
    /// <param name="secreto">Valor a cifrar.</param>
    /// <param name="ct">Token de cancelación.</param>
    Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default);

    /// <summary>
    /// Recupera un secreto descifrado.
    /// </summary>
    /// <param name="servicio">Servicio al que pertenece.</param>
    /// <param name="cuenta">Cuenta o indicativo.</param>
    /// <param name="nombreSecreto">Nombre del secreto.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>El secreto, o null si no existe o no se puede descifrar.</returns>
    Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default);

    /// <summary>
    /// Elimina un secreto.
    /// </summary>
    /// <param name="servicio">Servicio al que pertenece.</param>
    /// <param name="cuenta">Cuenta o indicativo.</param>
    /// <param name="nombreSecreto">Nombre del secreto.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>True si existía y se eliminó.</returns>
    Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default);
}
