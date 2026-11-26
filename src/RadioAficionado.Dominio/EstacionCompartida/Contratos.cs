namespace RadioAficionado.Dominio.Estaciones;

/// <summary>Dato de actividad que se anota en el registro (sin claves, codigos ni direcciones IP).</summary>
/// <param name="Tipo">Tipo de evento.</param>
/// <param name="UsuarioId">Actor (null = sistema).</param>
/// <param name="Fecha">Momento (UTC).</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo.</param>
/// <param name="FrecuenciaHz">Frecuencia.</param>
/// <param name="PotenciaW">Potencia.</param>
/// <param name="DuracionS">Duracion.</param>
/// <param name="Detalle">Detalle clave-valor (codigos y numeros).</param>
public sealed record EventoActividad(
    TipoEventoEstacion Tipo,
    string? UsuarioId,
    DateTimeOffset Fecha,
    string? Banda = null,
    string? Modo = null,
    long? FrecuenciaHz = null,
    decimal? PotenciaW = null,
    int? DuracionS = null,
    IReadOnlyDictionary<string, string>? Detalle = null);

/// <summary>Registro de actividad de la estacion (solo anade; la implementacion de la web lo encadena por hash).</summary>
public interface IRegistroActividadEstacion
{
    /// <summary>Anota un evento.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="evento">Evento.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AnotarAsync(Guid estacionId, EventoActividad evento, CancellationToken ct = default);
}

/// <summary>Resultado de pedir el turno.</summary>
public enum ResultadoTurno
{
    /// <summary>Turno concedido.</summary>
    Concedido = 0,

    /// <summary>Ya era titular (no se amplia el tiempo).</summary>
    YaEsTitular = 1,

    /// <summary>Esta en la cola (ver posicion).</summary>
    EnCola = 2,

    /// <summary>Rechazado por limites, cuota, franja o permiso.</summary>
    Rechazado = 3,

    /// <summary>La estacion no esta disponible (sin compartir, corte o propietario ausente en estricto).</summary>
    NoDisponible = 4
}

/// <summary>Por que termino un turno.</summary>
public enum MotivoFinTurno
{
    /// <summary>Lo libero el titular.</summary>
    Voluntario = 0,

    /// <summary>Tiempo maximo del turno.</summary>
    TiempoMaximo = 1,

    /// <summary>Sin ordenes ni audio durante el tiempo de inactividad.</summary>
    Inactividad = 2,

    /// <summary>Cuota agotada.</summary>
    CuotaAgotada = 3,

    /// <summary>El propietario tomo la radio.</summary>
    PropietarioTomaRadio = 4,

    /// <summary>Revocado, suspendido o expulsado.</summary>
    Expulsado = 5,

    /// <summary>Corte general.</summary>
    Corte = 6,

    /// <summary>Se perdio la conexion (latido o enlace con la web).</summary>
    ConexionPerdida = 7,

    /// <summary>Proteccion por SWR.</summary>
    ProteccionSwr = 8,

    /// <summary>Cedido a otra persona.</summary>
    Cedido = 9,

    /// <summary>Propietario ausente en modo estricto.</summary>
    PropietarioAusente = 10,

    /// <summary>Un limite cambio y ya no se cumple.</summary>
    LimiteInfringido = 11
}

/// <summary>Respuesta a pedir, liberar o ceder turno.</summary>
/// <param name="Resultado">Resultado.</param>
/// <param name="Posicion">Posicion en la cola (1 = siguiente), 0 si no esta en cola.</param>
/// <param name="Titular">Titular tras la operacion.</param>
/// <param name="Motivo">Codigo estable del motivo (vacio si todo fue bien).</param>
/// <param name="TiempoMaximoSegundos">Tiempo maximo del turno concedido (0 si no hay turno).</param>
public sealed record RespuestaTurno(ResultadoTurno Resultado, int Posicion, string? Titular, string Motivo, int TiempoMaximoSegundos = 0)
{
    /// <summary>Codigo del contrato de errores.</summary>
    public int CodigoHttp => Resultado switch
    {
        ResultadoTurno.Concedido or ResultadoTurno.YaEsTitular => 200,
        ResultadoTurno.EnCola => 409,
        ResultadoTurno.NoDisponible => 503,
        _ => Motivo is "cuota_agotada" ? 429 : 403
    };
}

/// <summary>Estado publico del turno.</summary>
/// <param name="Titular">Titular (null = libre).</param>
/// <param name="TitularDesde">Inicio del turno.</param>
/// <param name="TurnoCaducaEn">Instante en que termina por tiempo maximo.</param>
/// <param name="Cola">Cola en orden.</param>
/// <param name="Suspendido">True si el turno esta suspendido por el propietario.</param>
public sealed record EstadoTurno(string? Titular, DateTimeOffset? TitularDesde, DateTimeOffset? TurnoCaducaEn, IReadOnlyList<string> Cola, bool Suspendido);

/// <summary>Cambio de turno (para avisar a los clientes y anotar el registro).</summary>
/// <param name="ActorId">Persona afectada.</param>
/// <param name="Concedido">True si recibe el turno; false si lo pierde.</param>
/// <param name="Motivo">Motivo si lo pierde.</param>
/// <param name="Duracion">Duracion del turno si lo pierde.</param>
public sealed record CambioTurno(string ActorId, bool Concedido, MotivoFinTurno? Motivo, TimeSpan Duracion);

/// <summary>Decide quien puede tener el turno de transmision y mantiene la cola. La ejecucion y la vigilancia del PTT siguen siendo de <c>ICoordinadorPtt</c>.</summary>
public interface IArbitroTurnos
{
    /// <summary>Estado actual del turno.</summary>
    EstadoTurno Estado { get; }

    /// <summary>Se dispara cuando alguien recibe o pierde el turno.</summary>
    event EventHandler<CambioTurno>? TurnoCambiado;

    /// <summary>Pide el turno. El propietario lo obtiene siempre de inmediato y suspende al titular anterior.</summary>
    /// <param name="actorId">Persona (el propietario se identifica como tal).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta.</returns>
    Task<RespuestaTurno> PedirAsync(string actorId, CancellationToken ct = default);

    /// <summary>Libera el turno (o sale de la cola). Si lo tenia, pasa al siguiente en menos de 1 s.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta.</returns>
    Task<RespuestaTurno> LiberarAsync(string actorId, CancellationToken ct = default);

    /// <summary>El titular cede el turno a una persona concreta sin pasar por la cola (relevo de operadores).</summary>
    /// <param name="titularId">Titular actual.</param>
    /// <param name="destinoId">Persona que lo recibe.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta.</returns>
    Task<RespuestaTurno> CederAsync(string titularId, string destinoId, CancellationToken ct = default);

    /// <summary>Retira a una persona del turno y de la cola (revocacion, suspension, expulsion).</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="motivo">Motivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ExpulsarAsync(string actorId, MotivoFinTurno motivo, CancellationToken ct = default);

    /// <summary>Retira a todos los terceros (corte general, propietario ausente).</summary>
    /// <param name="motivo">Motivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ExpulsarATodosAsync(MotivoFinTurno motivo, CancellationToken ct = default);

    /// <summary>True si la persona es el titular del turno ahora mismo y no esta suspendido.</summary>
    /// <param name="actorId">Persona.</param>
    /// <returns>True si es titular.</returns>
    bool EsTitular(string actorId);

    /// <summary>Anota actividad del titular (orden o audio) para el control de inactividad.</summary>
    /// <param name="actorId">Persona.</param>
    void RegistrarActividad(string actorId);
}

/// <summary>Resultado de comprobar si alguien puede tener el turno.</summary>
/// <param name="Permitido">True si puede.</param>
/// <param name="Motivo">Codigo estable del motivo si no puede.</param>
public sealed record ElegibilidadTurno(bool Permitido, string Motivo)
{
    /// <summary>Puede.</summary>
    public static ElegibilidadTurno Si { get; } = new(true, string.Empty);

    /// <summary>No puede.</summary>
    /// <param name="motivo">Motivo.</param>
    /// <returns>Resultado.</returns>
    public static ElegibilidadTurno No(string motivo) => new(false, motivo);
}

/// <summary>Reglas externas del arbitro: elegibilidad (rol, licencia, cuotas, franja, estricto) y prioridad por reserva.</summary>
public interface IElegibilidadTurno
{
    /// <summary>Comprueba si una persona (no propietaria) puede tener el turno ahora.</summary>
    /// <param name="actorId">Persona.</param>
    /// <param name="ahora">Instante.</param>
    /// <returns>Resultado.</returns>
    ElegibilidadTurno Evaluar(string actorId, DateTimeOffset ahora);

    /// <summary>Persona que tiene una reserva vigente ahora (null si ninguna).</summary>
    /// <param name="ahora">Instante.</param>
    /// <returns>Identificador o null.</returns>
    string? TitularDeReservaVigente(DateTimeOffset ahora);

    /// <summary>True si el propietario esta presente (necesario en modo estricto).</summary>
    /// <param name="ahora">Instante.</param>
    /// <returns>True si esta presente o no hace falta.</returns>
    bool PropietarioPresente(DateTimeOffset ahora);
}

/// <summary>Invitacion con los permisos ya resueltos (rol base o plantilla).</summary>
/// <param name="Invitacion">Invitacion.</param>
/// <param name="Permisos">Permisos que otorga.</param>
public sealed record InvitacionConPermisos(InvitacionEstacion Invitacion, IReadOnlySet<PermisoEstacion> Permisos);

/// <summary>
/// Almacen SINCRONO de la tabla unica de invitaciones tal como la ve la estacion de casa (copia local con solo hash, sal y prefijo). Lo usa el
/// proveedor de invitaciones del SDR; en la web la misma tabla vive en base de datos.
/// </summary>
public interface IAlmacenInvitacionesEstacion
{
    /// <summary>Estacion a la que pertenecen las invitaciones.</summary>
    Guid EstacionId { get; }

    /// <summary>Invitaciones candidatas por prefijo del codigo.</summary>
    /// <param name="prefijo">Prefijo de 8 caracteres.</param>
    /// <returns>Candidatas.</returns>
    IReadOnlyList<InvitacionConPermisos> BuscarPorPrefijo(string prefijo);

    /// <summary>Todas las invitaciones.</summary>
    /// <returns>Lista.</returns>
    IReadOnlyList<InvitacionConPermisos> Listar();

    /// <summary>Anade una invitacion creada en local.</summary>
    /// <param name="invitacion">Invitacion.</param>
    void Agregar(InvitacionConPermisos invitacion);

    /// <summary>Guarda el estado de una invitacion tras usarla o revocarla.</summary>
    /// <param name="invitacion">Invitacion.</param>
    void Actualizar(InvitacionEstacion invitacion);
}
