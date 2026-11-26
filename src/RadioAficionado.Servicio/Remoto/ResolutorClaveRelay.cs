using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Servicio.Remoto;

/// <summary>
/// Resuelve la clave de API de la app de casa hacia la Web publica: la guarda cifrada en el almacen de credenciales y la lee de ahi,
/// de modo que no tenga que vivir en claro en un fichero de configuracion (PRP saneamiento-tecnico, Fase 4).
/// </summary>
/// <remarks>
/// Compatibilidad: si <c>Remoto:ClaveApi</c> (o la variable <c>Remoto__ClaveApi</c>) trae un valor, se usa y ademas se copia al almacen
/// cifrado. La copia en claro del fichero NO se borra automaticamente (Art. 5): el usuario la retira tras comprobar que el almacen la lee.
/// </remarks>
public sealed class ResolutorClaveRelay
{
    /// <summary>Cuenta fija bajo la que se guarda la clave del relay en el almacen.</summary>
    public const string Cuenta = "relay-web";

    /// <summary>Nombre del secreto dentro del almacen.</summary>
    public const string NombreSecreto = "claveapi";

    private readonly IAlmacenCredenciales? _almacen;

    /// <summary>
    /// Crea el resolutor.
    /// </summary>
    /// <param name="almacen">Almacen cifrado de credenciales; si es null solo se usa la configuracion.</param>
    public ResolutorClaveRelay(IAlmacenCredenciales? almacen)
    {
        _almacen = almacen;
    }

    /// <summary>
    /// Devuelve la clave de API efectiva: la de la configuracion (copiandola al almacen) o, si esta vacia, la guardada.
    /// </summary>
    /// <param name="claveConfigurada">Valor de <c>Remoto:ClaveApi</c> (puede estar vacio).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La clave, o cadena vacia si no hay ninguna.</returns>
    public async Task<string> ResolverAsync(string? claveConfigurada, CancellationToken ct = default)
    {
        string configurada = claveConfigurada?.Trim() ?? string.Empty;

        if (_almacen is null)
        {
            return configurada;
        }

        if (configurada.Length > 0)
        {
            await _almacen.GuardarAsync(ServicioExterno.RelayWeb, Cuenta, NombreSecreto, configurada, ct).ConfigureAwait(false);
            return configurada;
        }

        return await _almacen.ObtenerAsync(ServicioExterno.RelayWeb, Cuenta, NombreSecreto, ct).ConfigureAwait(false) ?? string.Empty;
    }

    /// <summary>
    /// Guarda una clave nueva directamente en el almacen cifrado (sin pasar por ningun fichero de configuracion).
    /// </summary>
    /// <param name="clave">Clave de API de la Web publica.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <exception cref="InvalidOperationException">Si no hay almacen de credenciales disponible.</exception>
    public async Task GuardarAsync(string clave, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            throw new ArgumentException("La clave no puede estar vacia.", nameof(clave));
        }

        if (_almacen is null)
        {
            throw new InvalidOperationException("No hay almacen de credenciales disponible.");
        }

        await _almacen.GuardarAsync(ServicioExterno.RelayWeb, Cuenta, NombreSecreto, clave.Trim(), ct).ConfigureAwait(false);
    }
}
