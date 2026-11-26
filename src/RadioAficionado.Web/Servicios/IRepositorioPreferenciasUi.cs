namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Acceso a la columna <c>usuarios.preferencias_ui</c> (jsonb) del contexto de identidad.
/// </summary>
/// <remarks>
/// <para><b>Para que sirve:</b> guarda por usuario las preferencias de apariencia (tema, tamano de texto,
/// densidad, movimiento) para que le acompanen en cualquier dispositivo.</para>
/// <para><b>Tolerancia:</b> si la columna aun no existe en la base de datos (la migracion se aplica a mano,
/// ver <c>docs/migraciones/postgres-usuarios-preferencias-ui.md</c>), la lectura devuelve null y NO rompe el
/// inicio de sesion (Art. 19).</para>
/// <para><b>Registro DI:</b> Scoped, en <c>Program.cs</c>.</para>
/// </remarks>
public interface IRepositorioPreferenciasUi
{
    /// <summary>
    /// Lee el JSON de preferencias del usuario.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario (clave primaria de Identity).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El JSON almacenado, o null si no hay datos o la columna no existe.</returns>
    Task<string?> ObtenerJsonAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>
    /// Guarda el JSON de preferencias del usuario (sustituye el valor anterior).
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <param name="json">JSON ya validado y fusionado (maximo 4 KB).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>true si se guardo; false si la columna no existe todavia.</returns>
    Task<bool> GuardarJsonAsync(string usuarioId, string json, CancellationToken ct = default);
}
