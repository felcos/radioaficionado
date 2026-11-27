using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Estaciones;

/// <summary>Resultado de una operacion de la estacion compartida con codigo del contrato de errores.</summary>
/// <param name="Exito">True si se hizo.</param>
/// <param name="CodigoHttp">Codigo del contrato de errores (200, 400, 403, 404, 409, 410, 429, 503).</param>
/// <param name="Codigo">Codigo estable del motivo (cada interfaz lo traduce).</param>
/// <param name="Detalle">Detalle sin datos sensibles.</param>
public record ResultadoEstacion(bool Exito, int CodigoHttp, string Codigo, string? Detalle = null)
{
    /// <summary>Correcto.</summary>
    public static ResultadoEstacion Ok { get; } = new(true, 200, "ok");

    /// <summary>Fallo.</summary>
    /// <param name="http">Codigo HTTP.</param>
    /// <param name="codigo">Codigo estable.</param>
    /// <param name="detalle">Detalle.</param>
    /// <returns>Resultado.</returns>
    public static ResultadoEstacion Fallo(int http, string codigo, string? detalle = null) => new(false, http, codigo, detalle);
}

/// <summary>Resultado con valor.</summary>
/// <typeparam name="T">Tipo del valor.</typeparam>
/// <param name="Exito">True si se hizo.</param>
/// <param name="CodigoHttp">Codigo HTTP.</param>
/// <param name="Codigo">Codigo estable.</param>
/// <param name="Valor">Valor si hubo exito.</param>
/// <param name="Detalle">Detalle.</param>
public sealed record ResultadoEstacion<T>(bool Exito, int CodigoHttp, string Codigo, T? Valor, string? Detalle = null)
{
    /// <summary>Correcto con valor.</summary>
    /// <param name="valor">Valor.</param>
    /// <returns>Resultado.</returns>
    public static ResultadoEstacion<T> Ok(T valor) => new(true, 200, "ok", valor);

    /// <summary>Fallo.</summary>
    /// <param name="http">Codigo HTTP.</param>
    /// <param name="codigo">Codigo estable.</param>
    /// <param name="detalle">Detalle.</param>
    /// <returns>Resultado.</returns>
    public static ResultadoEstacion<T> Fallo(int http, string codigo, string? detalle = null) => new(false, http, codigo, default, detalle);
}

/// <summary>Ajustes de la estacion que edita el propietario (null = no cambiar).</summary>
/// <param name="MaxOyentesAudio">Tope de oyentes de audio (0 a 20).</param>
/// <param name="ZonaHoraria">Zona horaria.</param>
/// <param name="TurnoMaximoSegundos">Turno maximo (30 a 3600).</param>
/// <param name="InactividadMaximaSegundos">Inactividad maxima (10 a 600).</param>
/// <param name="UmbralSwr">Umbral de SWR (1.5 a 10).</param>
/// <param name="ReglasDeLaCasa">Reglas de la casa (hasta 4000 caracteres).</param>
/// <param name="RetencionDias">Retencion del registro (30 a 3650).</param>
/// <param name="PermiteSinLicenciaComprobada">Permite transmitir sin licencia comprobada.</param>
public sealed record AjustesEstacion(
    int? MaxOyentesAudio = null,
    string? ZonaHoraria = null,
    int? TurnoMaximoSegundos = null,
    int? InactividadMaximaSegundos = null,
    double? UmbralSwr = null,
    string? ReglasDeLaCasa = null,
    int? RetencionDias = null,
    bool? PermiteSinLicenciaComprobada = null);

/// <summary>Peticion de crear una invitacion.</summary>
/// <param name="Rol">Rol que se otorga (no puede ser propietario).</param>
/// <param name="PlantillaId">Plantilla propia (obligatoria con el rol personalizado).</param>
/// <param name="Limites">Limites (null = los de partida del rol).</param>
/// <param name="Mensaje">Mensaje de bienvenida y reglas.</param>
/// <param name="Caducidad">Validez (null = 48 horas).</param>
/// <param name="Usos">Usos maximos (1 a 100).</param>
/// <param name="Etiqueta">Nombre de la persona o del uso.</param>
/// <param name="Emergencia">True para la plantilla rapida de emergencia (operador, 4 horas, un uso).</param>
public sealed record SolicitudInvitacion(
    RolEstacion Rol,
    Guid? PlantillaId = null,
    LimitesOperador? Limites = null,
    string Mensaje = "",
    TimeSpan? Caducidad = null,
    int Usos = 1,
    string Etiqueta = "",
    bool Emergencia = false);

/// <summary>Invitacion recien creada: el codigo en claro solo se entrega ahora.</summary>
/// <param name="Invitacion">Invitacion guardada (sin codigo).</param>
/// <param name="Codigo">Codigo en claro.</param>
public sealed record InvitacionCreada(InvitacionEstacion Invitacion, string Codigo);

/// <summary>Lo que ve una persona antes de aceptar una invitacion (no consume la invitacion).</summary>
/// <param name="IndicativoEstacion">Indicativo del propietario.</param>
/// <param name="Rol">Rol que se le otorga.</param>
/// <param name="MensajeBienvenida">Mensaje del propietario.</param>
/// <param name="ReglasDeLaCasa">Reglas de la casa.</param>
/// <param name="VersionAvisoLegal">Version del aviso legal que debe aceptar.</param>
/// <param name="CodigoAviso">Aviso a mostrar: general (sin texto especifico por pais).</param>
/// <param name="ModoEstricto">Si la estacion esta en modo estricto (la aprobacion sera local).</param>
public sealed record VistaPreviaInvitacion(string IndicativoEstacion, RolEstacion Rol, string MensajeBienvenida, string ReglasDeLaCasa, string VersionAvisoLegal, string CodigoAviso, bool ModoEstricto);

/// <summary>Declaracion del invitado al unirse.</summary>
/// <param name="Pais">Pais (ISO 3166-1 alfa-2).</param>
/// <param name="Nivel">Nivel de licencia declarado (null = sin licencia: solo podra escuchar).</param>
/// <param name="LicenciaCaducaEn">Caducidad de la licencia declarada.</param>
/// <param name="AceptaAvisoLegal">Acepta el aviso legal.</param>
/// <param name="AceptaReglas">Acepta las reglas de la casa.</param>
/// <param name="VersionAvisoLegal">Version del aviso legal que vio.</param>
public sealed record DeclaracionMiembro(string? Pais, NivelLicencia? Nivel, DateOnly? LicenciaCaducaEn, bool AceptaAvisoLegal, bool AceptaReglas, string VersionAvisoLegal);

/// <summary>Autorizacion resuelta de una persona sobre una estacion (la usan los hubs y las pantallas).</summary>
/// <param name="EstacionId">Estacion.</param>
/// <param name="PropietarioId">Propietario.</param>
/// <param name="UsuarioId">Persona.</param>
/// <param name="EsPropietario">True si es el propietario.</param>
/// <param name="Rol">Rol.</param>
/// <param name="Estado">Estado del miembro.</param>
/// <param name="Permisos">Permisos efectivos (vacios si no esta activo).</param>
/// <param name="Limites">Limites efectivos del miembro.</param>
/// <param name="EstacionDisponible">Habilitada y sin corte.</param>
/// <param name="MiembroId">Identificador del miembro.</param>
public sealed record AutorizacionEstacion(
    Guid EstacionId,
    string PropietarioId,
    string UsuarioId,
    bool EsPropietario,
    RolEstacion Rol,
    EstadoMiembro Estado,
    IReadOnlySet<PermisoEstacion> Permisos,
    LimitesOperador Limites,
    bool EstacionDisponible,
    Guid? MiembroId)
{
    /// <summary>True si tiene el permiso y la estacion esta disponible.</summary>
    /// <param name="permiso">Permiso.</param>
    /// <returns>True si puede.</returns>
    public bool Puede(PermisoEstacion permiso) => EstacionDisponible && Permisos.Contains(permiso);
}

/// <summary>Datos del usuario que necesita la estacion (los entrega Identity).</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="RegionItu">Region ITU (1 a 3) o null.</param>
public sealed record DatosUsuarioEstacion(string Indicativo, int? RegionItu, bool? IndicativoVerificado = null);

/// <summary>Proveedor de datos de usuario (Identity en la Web).</summary>
public interface IProveedorDatosUsuarioEstacion
{
    /// <summary>Obtiene los datos de un usuario.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Datos o null si no existe.</returns>
    Task<DatosUsuarioEstacion?> ObtenerAsync(string usuarioId, CancellationToken ct = default);
}

/// <summary>Avisa a los demas componentes (estacion de casa, hubs y propietario) de los cambios de la estacion compartida.</summary>
public interface INotificadorEstacion
{
    /// <summary>La politica cambio: hay que entregarla a la estacion de casa.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="politica">Politica nueva.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task PoliticaCambiadaAsync(string propietarioId, PoliticaEstacionDto politica, CancellationToken ct = default);

    /// <summary>Hay que expulsar a una persona (revocacion o suspension): cerrar sus conexiones y liberar su PTT.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="codigo">Codigo del motivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ExpulsarAsync(string propietarioId, string usuarioId, string codigo, CancellationToken ct = default);

    /// <summary>Corte general activado o levantado.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="activo">True si se corta.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task CorteAsync(string propietarioId, bool activo, CancellationToken ct = default);

    /// <summary>Aviso al propietario en sus clientes conectados (entrada, aprobacion pendiente, cuota agotada, caducidades...).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="codigo">Codigo estable del aviso.</param>
    /// <param name="datos">Datos del aviso.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AvisarPropietarioAsync(string propietarioId, string codigo, IReadOnlyDictionary<string, string>? datos = null, CancellationToken ct = default);
}

/// <summary>Notificador que no hace nada (pruebas y entornos sin web).</summary>
public sealed class NotificadorEstacionNulo : INotificadorEstacion
{
    /// <inheritdoc />
    public Task PoliticaCambiadaAsync(string propietarioId, PoliticaEstacionDto politica, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ExpulsarAsync(string propietarioId, string usuarioId, string codigo, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CorteAsync(string propietarioId, bool activo, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task AvisarPropietarioAsync(string propietarioId, string codigo, IReadOnlyDictionary<string, string>? datos = null, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>Avisos legales: version del texto y aviso general (los textos por pais los revisa una persona antes de publicar: NO verificados).</summary>
public static class AvisosLegales
{
    /// <summary>Version del aviso legal vigente. Si cambia, los miembros deben aceptarlo de nuevo antes de volver a transmitir.</summary>
    public const string VersionActual = "2026-11-25.1-sin-revisar";

    /// <summary>Codigo del aviso general (consultar la normativa local).</summary>
    public const string CodigoGeneral = "general";

    /// <summary>Aviso que corresponde a un pais: hoy solo existe el general porque no hay texto legal revisado por pais.</summary>
    /// <param name="pais">Pais declarado.</param>
    /// <returns>Codigo del aviso.</returns>
    public static string Para(string? pais) => CodigoGeneral;
}
