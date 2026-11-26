namespace RadioAficionado.Compartido.Contratos;

/// <summary>
/// Comando enviado desde la Web al Servicio local para controlar el rig remotamente.
/// Se serializa como JSON a traves del tunel SignalR.
/// </summary>
/// <param name="Id">Identificador unico del comando para correlacionar respuestas.</param>
/// <param name="Tipo">Tipo de comando a ejecutar.</param>
/// <param name="UsuarioId">ID del usuario que origina el comando (validacion de aislamiento).</param>
/// <param name="Payload">Datos del comando serializados como diccionario clave-valor.</param>
/// <param name="FechaCreacion">Timestamp UTC de cuando se creo el comando.</param>
public sealed record ComandoRemotoRig(
    Guid Id,
    TipoComandoRig Tipo,
    string UsuarioId,
    IReadOnlyDictionary<string, string> Payload,
    DateTime FechaCreacion)
{
    /// <summary>
    /// Quien ordena realmente (estacion compartida). Si es nulo o igual a <see cref="UsuarioId"/>, ordena el propietario. Solo lo pone el
    /// servidor web a partir de la sesion autenticada y de la membresia; la estacion rechaza a cualquier actor que no este en su politica.
    /// </summary>
    public string? ActorId { get; init; }

    /// <summary>Estacion compartida a la que va el comando (null = la propia del usuario).</summary>
    public Guid? EstacionId { get; init; }

    /// <summary>Quien ordena: el actor, o el propietario si no hay actor.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ActorEfectivo => string.IsNullOrWhiteSpace(ActorId) ? UsuarioId : ActorId;

    /// <summary>True si la orden la da una persona distinta del propietario de la estacion.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool EsDeTercero => !string.IsNullOrWhiteSpace(ActorId) && !string.Equals(ActorId, UsuarioId, StringComparison.Ordinal);

    /// <summary>
    /// Crea un comando con ID y fecha generados automaticamente.
    /// </summary>
    public static ComandoRemotoRig Crear(TipoComandoRig tipo, string usuarioId, Dictionary<string, string>? payload = null)
    {
        return new ComandoRemotoRig(
            Guid.NewGuid(),
            tipo,
            usuarioId,
            payload ?? new Dictionary<string, string>(),
            DateTime.UtcNow);
    }
}
