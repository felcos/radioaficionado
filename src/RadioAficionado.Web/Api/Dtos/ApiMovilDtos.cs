namespace RadioAficionado.Web.Api.Dtos;

/// <summary>Estacion compartida a la que pertenece la cuenta, tal como la recibe el movil (contrato de <c>EstacionMiembroDto</c> de la app).</summary>
/// <param name="PropietarioId">Propietario de la estacion.</param>
/// <param name="IndicativoPropietario">Indicativo del propietario.</param>
/// <param name="Rol">Rol de la cuenta.</param>
/// <param name="Estado">Estado del miembro.</param>
/// <param name="Permisos">Permisos efectivos (nombres de PermisoEstacion).</param>
/// <param name="AvisoLegalVigente">false si falta aceptar la version vigente del aviso legal.</param>
/// <param name="Disponible">true si la estacion de casa esta conectada y no hay corte.</param>
public sealed record EstacionMiembroMovilDto(string PropietarioId, string IndicativoPropietario, string Rol, string Estado, IReadOnlyList<string> Permisos, bool AvisoLegalVigente, bool Disponible);

/// <summary>Solicitud de union con una invitacion (contrato de <c>SolicitudUnirseEstacionDto</c> de la app).</summary>
/// <param name="Codigo">Codigo de la invitacion.</param>
/// <param name="AceptaAvisoLegal">true si acepta el aviso legal vigente.</param>
/// <param name="AceptaReglas">true si acepta las reglas de la casa.</param>
/// <param name="Pais">Pais declarado (ISO 3166-1 alfa-2, opcional).</param>
/// <param name="Nivel">Nivel de licencia declarado (opcional).</param>
public sealed record SolicitudUnirseEstacionMovil(string? Codigo, bool AceptaAvisoLegal, bool AceptaReglas, string? Pais = null, string? Nivel = null);

/// <summary>Resultado de unirse (contrato de <c>ResultadoUnirseEstacionDto</c> de la app).</summary>
/// <param name="PropietarioId">Estacion a la que se unio.</param>
/// <param name="Rol">Rol concedido.</param>
/// <param name="Estado">Estado (Pendiente si el propietario debe aprobar).</param>
public sealed record ResultadoUnirseEstacionMovil(string PropietarioId, string Rol, string Estado);

/// <summary>Cuerpo de error estable de la API movil: la app lee solo <c>codigo</c>.</summary>
/// <param name="Codigo">Codigo estable (minusculas con guion bajo).</param>
public sealed record ErrorApiMovil(string Codigo)
{
    /// <summary>Mensaje generico para humanos (el texto traducido lo pone la app a partir del codigo).</summary>
    public string Error => Codigo;
}
