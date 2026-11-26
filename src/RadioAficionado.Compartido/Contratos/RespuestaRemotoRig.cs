namespace RadioAficionado.Compartido.Contratos;

/// <summary>
/// Respuesta del Servicio local a un comando remoto del rig.
/// Se envia de vuelta al browser a traves del tunel SignalR Web.
/// </summary>
/// <param name="ComandoId">ID del comando al que responde.</param>
/// <param name="Exitoso">Si el comando se ejecuto correctamente.</param>
/// <param name="MensajeError">Mensaje de error si no fue exitoso.</param>
/// <param name="Datos">Datos de respuesta (ej: estado actual del rig) como diccionario.</param>
/// <param name="FechaRespuesta">Timestamp UTC de la respuesta.</param>
/// <param name="CodigoHttp">Codigo del contrato de errores (200, 400, 403, 404, 409, 429, 500, 503).</param>
/// <param name="CodigoMensaje">Codigo estable del mensaje (para traducirlo en cada interfaz); vacio si no hay.</param>
public sealed record RespuestaRemotoRig(
    Guid ComandoId,
    bool Exitoso,
    string? MensajeError,
    IReadOnlyDictionary<string, string>? Datos,
    DateTime FechaRespuesta,
    int CodigoHttp = 0,
    string? CodigoMensaje = null)
{
    /// <summary>
    /// Crea una respuesta exitosa.
    /// </summary>
    public static RespuestaRemotoRig Exito(Guid comandoId, Dictionary<string, string>? datos = null)
    {
        return new RespuestaRemotoRig(comandoId, true, null, datos, DateTime.UtcNow, 200);
    }

    /// <summary>
    /// Crea una respuesta de error.
    /// </summary>
    public static RespuestaRemotoRig Error(Guid comandoId, string mensajeError)
    {
        return new RespuestaRemotoRig(comandoId, false, mensajeError, null, DateTime.UtcNow, 500);
    }

    /// <summary>
    /// Crea una respuesta de error con codigo del contrato de errores (400, 403, 404, 409, 429, 503...).
    /// </summary>
    /// <param name="comandoId">ID del comando.</param>
    /// <param name="codigoHttp">Codigo del contrato de errores.</param>
    /// <param name="mensajeError">Mensaje para el usuario.</param>
    /// <param name="codigoMensaje">Codigo estable del mensaje (opcional).</param>
    public static RespuestaRemotoRig ErrorConCodigo(Guid comandoId, int codigoHttp, string mensajeError, string? codigoMensaje = null)
    {
        return new RespuestaRemotoRig(comandoId, false, mensajeError, null, DateTime.UtcNow, codigoHttp, codigoMensaje);
    }
}
