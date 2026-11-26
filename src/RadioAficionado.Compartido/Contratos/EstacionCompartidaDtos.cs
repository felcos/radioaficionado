namespace RadioAficionado.Compartido.Contratos;

/// <summary>Miembro tal como lo entrega la web a la estacion de casa (ya con los permisos resueltos).</summary>
/// <param name="MiembroId">Identificador del miembro.</param>
/// <param name="UsuarioId">Usuario.</param>
/// <param name="Indicativo">Indicativo del usuario.</param>
/// <param name="Rol">Rol (nombre de RolEstacion).</param>
/// <param name="Estado">Estado (nombre de EstadoMiembro).</param>
/// <param name="Permisos">Permisos efectivos (nombres de PermisoEstacion).</param>
/// <param name="LimitesJson">Limites y cuotas en JSON.</param>
/// <param name="Nivel">Nivel de licencia declarado (nombre de NivelLicencia) o null.</param>
/// <param name="Pais">Pais declarado.</param>
/// <param name="LicenciaCaducaEn">Caducidad declarada (yyyy-MM-dd) o null.</param>
/// <param name="LicenciaComprobada">True si el propietario la comprobo.</param>
/// <param name="CaducaEn">Caducidad del acceso.</param>
/// <param name="AvisoLegalVigente">True si el miembro acepto la version vigente del aviso legal (si no, no puede transmitir).</param>
public sealed record MiembroPoliticaDto(
    Guid MiembroId,
    string UsuarioId,
    string Indicativo,
    string Rol,
    string Estado,
    IReadOnlyList<string> Permisos,
    string LimitesJson,
    string? Nivel,
    string? Pais,
    string? LicenciaCaducaEn,
    bool LicenciaComprobada,
    DateTimeOffset? CaducaEn,
    bool AvisoLegalVigente = true);

/// <summary>Invitacion en la copia de la estacion (solo hash, sal y prefijo: nunca el codigo en claro).</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Prefijo">Prefijo de 8 caracteres.</param>
/// <param name="HashCodigo">Hash del codigo.</param>
/// <param name="Salt">Sal.</param>
/// <param name="Rol">Rol.</param>
/// <param name="Permisos">Permisos resueltos.</param>
/// <param name="LimitesJson">Limites.</param>
/// <param name="UsosMaximos">Usos maximos.</param>
/// <param name="UsosRealizados">Usos realizados.</param>
/// <param name="CaducaEn">Caducidad.</param>
/// <param name="Revocada">Revocada.</param>
/// <param name="Etiqueta">Etiqueta.</param>
/// <param name="CreadaEn">Creacion.</param>
public sealed record InvitacionPoliticaDto(
    Guid Id,
    string Prefijo,
    string HashCodigo,
    string Salt,
    string Rol,
    IReadOnlyList<string> Permisos,
    string LimitesJson,
    int UsosMaximos,
    int UsosRealizados,
    DateTimeOffset CaducaEn,
    bool Revocada,
    string Etiqueta,
    DateTimeOffset CreadaEn);

/// <summary>Reserva de franja en la copia de la estacion.</summary>
/// <param name="UsuarioId">Usuario.</param>
/// <param name="Inicio">Inicio.</param>
/// <param name="Fin">Fin.</param>
public sealed record ReservaPoliticaDto(string UsuarioId, DateTimeOffset Inicio, DateTimeOffset Fin);

/// <summary>
/// Politica de la estacion compartida que la web entrega a la estacion de casa. La estacion la guarda firmada y SIEMPRE hace cumplir su
/// propia lista local de bloqueo y su aprobacion local por encima de lo que diga esta politica.
/// </summary>
/// <param name="EstacionId">Estacion.</param>
/// <param name="PropietarioId">Propietario.</param>
/// <param name="Habilitada">Uso compartido activo.</param>
/// <param name="ModoEstricto">Modo estricto.</param>
/// <param name="CorteActivo">Corte general vigente.</param>
/// <param name="ZonaHoraria">Zona horaria.</param>
/// <param name="MaxOyentesAudio">Tope de oyentes de audio.</param>
/// <param name="TurnoMaximoSegundos">Tiempo maximo de turno.</param>
/// <param name="InactividadMaximaSegundos">Inactividad maxima.</param>
/// <param name="UmbralSwr">Umbral de SWR.</param>
/// <param name="PermiteSinLicenciaComprobada">Permite transmitir sin licencia comprobada.</param>
/// <param name="RegionItu">Region ITU de la estacion (1, 2 o 3).</param>
/// <param name="Version">Numero de version creciente (una politica con version menor que la guardada se descarta).</param>
/// <param name="GeneradaEn">Momento de generacion.</param>
/// <param name="Miembros">Miembros.</param>
/// <param name="Invitaciones">Invitaciones (solo hash).</param>
/// <param name="Reservas">Reservas.</param>
public sealed record PoliticaEstacionDto(
    Guid EstacionId,
    string PropietarioId,
    bool Habilitada,
    bool ModoEstricto,
    bool CorteActivo,
    string ZonaHoraria,
    int MaxOyentesAudio,
    int TurnoMaximoSegundos,
    int InactividadMaximaSegundos,
    double UmbralSwr,
    bool PermiteSinLicenciaComprobada,
    int RegionItu,
    long Version,
    DateTimeOffset GeneradaEn,
    IReadOnlyList<MiembroPoliticaDto> Miembros,
    IReadOnlyList<InvitacionPoliticaDto> Invitaciones,
    IReadOnlyList<ReservaPoliticaDto> Reservas);

/// <summary>Evento de actividad que la estacion de casa entrega a la web para el registro encadenado.</summary>
/// <param name="Tipo">Nombre del tipo de evento.</param>
/// <param name="UsuarioId">Actor.</param>
/// <param name="Fecha">Momento (UTC).</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo.</param>
/// <param name="FrecuenciaHz">Frecuencia.</param>
/// <param name="PotenciaW">Potencia.</param>
/// <param name="DuracionS">Duracion.</param>
/// <param name="Detalle">Detalle (codigos y numeros).</param>
public sealed record EventoEstacionDto(
    string Tipo,
    string? UsuarioId,
    DateTimeOffset Fecha,
    string? Banda,
    string? Modo,
    long? FrecuenciaHz,
    decimal? PotenciaW,
    int? DuracionS,
    IReadOnlyDictionary<string, string>? Detalle);

/// <summary>Aviso de la estacion a un miembro (turno recibido, perdido, cuota, propietario ha tomado la radio...).</summary>
/// <param name="ActorId">Destinatario.</param>
/// <param name="Codigo">Codigo estable del aviso (cada interfaz lo traduce).</param>
/// <param name="Datos">Datos del aviso.</param>
public sealed record AvisoEstacionDto(string ActorId, string Codigo, IReadOnlyDictionary<string, string>? Datos);

/// <summary>Estado del turno y de la estacion para las pantallas.</summary>
/// <param name="Titular">Titular del turno.</param>
/// <param name="Cola">Cola en orden.</param>
/// <param name="Suspendido">Turno suspendido por el propietario.</param>
/// <param name="TurnoCaducaEn">Caducidad del turno.</param>
/// <param name="CorteActivo">Corte general.</param>
/// <param name="PropietarioPresente">Presencia del propietario.</param>
/// <param name="ModoEstricto">Modo estricto.</param>
/// <param name="Conectados">Personas conectadas.</param>
public sealed record EstadoEstacionDto(
    string? Titular,
    IReadOnlyList<string> Cola,
    bool Suspendido,
    DateTimeOffset? TurnoCaducaEn,
    bool CorteActivo,
    bool PropietarioPresente,
    bool ModoEstricto,
    IReadOnlyList<string> Conectados);

/// <summary>Senalizacion WebRTC de una persona de la estacion compartida (un par por oyente).</summary>
/// <param name="ActorId">Persona (la fija el servidor web a partir de la sesion, nunca el navegador).</param>
/// <param name="ConexionId">Conexion del navegador de la persona.</param>
/// <param name="Senal">Mensaje de senalizacion.</param>
public sealed record SenalizacionEstacionDto(string ActorId, string ConexionId, SenalizacionWebRtc Senal);

/// <summary>Eventos de actividad entregados por lotes a la web (el actor lo comprueba la web contra el propietario del tunel).</summary>
/// <param name="Eventos">Eventos.</param>
public sealed record LoteEventosEstacionDto(IReadOnlyList<EventoEstacionDto> Eventos);
