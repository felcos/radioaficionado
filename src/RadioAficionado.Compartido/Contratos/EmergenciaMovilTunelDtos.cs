namespace RadioAficionado.Compartido.Contratos;

/// <summary>
/// Mensaje de emergencia de la app movil que la Web entrega a la estacion de casa de su propietario por el tunel (ADR-043). El propietario es
/// implicito (la conexion del tunel); la estacion valida y decide: la Web solo identifica y reenvia.
/// </summary>
/// <param name="Id">Identificador generado por el telefono (clave de deduplicacion en la cola de la estacion).</param>
/// <param name="Formulario">Codigo del formulario.</param>
/// <param name="Campos">Campos saneados por la Web.</param>
/// <param name="CreadoUtc">Fecha de creacion en el telefono.</param>
public sealed record EmergenciaMovilTunelDto(Guid Id, string Formulario, IReadOnlyDictionary<string, string> Campos, DateTime CreadoUtc);

/// <summary>Acuse de la estacion de casa sobre un mensaje del buzon.</summary>
/// <param name="Id">Identificador del mensaje.</param>
/// <param name="Resultado">entregado (esta en la cola de la estacion, nuevo o ya estaba) o descartado (la estacion lo rechazo).</param>
/// <param name="Motivo">Codigo estable del rechazo (sin contenido), solo si es descartado.</param>
public sealed record AcuseEmergenciaMovilDto(Guid Id, string Resultado, string? Motivo = null)
{
    /// <summary>Valor de <see cref="Resultado"/> para un mensaje que la estacion tiene en su cola.</summary>
    public const string Entregado = "entregado";

    /// <summary>Valor de <see cref="Resultado"/> para un mensaje que la estacion rechazo.</summary>
    public const string Descartado = "descartado";
}
