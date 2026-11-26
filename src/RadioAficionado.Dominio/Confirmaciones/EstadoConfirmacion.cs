namespace RadioAficionado.Dominio.Confirmaciones;

/// <summary>
/// Estado de la confirmación de un contacto (QSO) en un servicio o medio concreto.
/// </summary>
public enum EstadoConfirmacion
{
    /// <summary>El contacto aún no se ha enviado al servicio (o se va a reintentar).</summary>
    SinEnviar,

    /// <summary>El contacto fue enviado al servicio y está pendiente de confirmación.</summary>
    Enviado,

    /// <summary>El servicio confirmó el contacto (la otra estación también lo registró).</summary>
    Confirmado,

    /// <summary>El contacto fue rechazado, localmente o por el servicio; el motivo explica por qué.</summary>
    Rechazado
}
