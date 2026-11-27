namespace RadioAficionado.Dominio.Entidades;

/// <summary>Estado de un mensaje de emergencia del buzon de la Web.</summary>
public enum EstadoMensajeEmergenciaMovil
{
    /// <summary>Guardado en el buzon; la estacion de casa aun no lo ha confirmado.</summary>
    Recibido = 0,

    /// <summary>La estacion de casa lo metio en su cola de emergencias y lo confirmo.</summary>
    Entregado = 1,

    /// <summary>No se puede entregar (la estacion lo rechazo o caduco en el buzon).</summary>
    Descartado = 2
}

/// <summary>
/// Mensaje de emergencia dejado por la app movil en el buzon de la Web (ADR-043). Es TRANSITO, no almacen: la fuente de verdad es la cola de
/// emergencias de la estacion de casa. La clave es compuesta (<see cref="UsuarioId"/>, <see cref="Id"/>) para que dos personas nunca
/// compartan identificadores y el reintento del movil sea idempotente por persona.
/// </summary>
public class MensajeEmergenciaMovil
{
    /// <summary>Identificador generado por el telefono (clave de idempotencia dentro de la persona).</summary>
    public Guid Id { get; set; }

    /// <summary>Persona duena del mensaje (sesion autenticada, nunca el cuerpo de la peticion).</summary>
    public string UsuarioId { get; set; } = string.Empty;

    /// <summary>Codigo del formulario en mayusculas (por ejemplo ICS-213).</summary>
    public string Formulario { get; set; } = string.Empty;

    /// <summary>Campos saneados y acotados como JSON compacto (objeto de cadenas).</summary>
    public string CamposJson { get; set; } = "{}";

    /// <summary>Estado.</summary>
    public EstadoMensajeEmergenciaMovil Estado { get; set; }

    /// <summary>Fecha de creacion declarada por el telefono (UTC, acotada al rango razonable).</summary>
    public DateTime CreadoEnCliente { get; set; }

    /// <summary>Cuando llego a la Web (UTC).</summary>
    public DateTime RecibidoEn { get; set; }

    /// <summary>Ultimo cambio de estado (UTC).</summary>
    public DateTime ActualizadoEn { get; set; }

    /// <summary>Cuando la estacion de casa lo confirmo (UTC), si procede.</summary>
    public DateTime? EntregadoEn { get; set; }

    /// <summary>Codigo estable del motivo si esta descartado (sin contenido del mensaje).</summary>
    public string? MotivoDescarte { get; set; }

    /// <summary>Veces que se envio a la estacion de casa por el tunel.</summary>
    public int Intentos { get; set; }

    /// <summary>Navegacion a la persona duena.</summary>
    public UsuarioRadio? Usuario { get; set; }
}
