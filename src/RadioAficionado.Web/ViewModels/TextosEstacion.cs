using Microsoft.Extensions.Localization;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Resources;

namespace RadioAficionado.Web.ViewModels;

/// <summary>
/// Textos traducidos de los enumerados de la estacion compartida. Las claves siguen el patron <c>Est_Permiso_*</c>, <c>Est_Evento_*</c> y
/// <c>Est_Motivo_*</c>; una prueba comprueba que cada valor tiene su clave en espanol e ingles.
/// </summary>
public static class TextosEstacion
{
    /// <summary>Texto de un permiso.</summary>
    /// <param name="l">Localizador.</param>
    /// <param name="permiso">Permiso.</param>
    /// <returns>Texto traducido.</returns>
    public static string Permiso(IStringLocalizer<RecursoWeb> l, PermisoEstacion permiso) => l["Est_Permiso_" + permiso].Value;

    /// <summary>Texto de un tipo de evento del registro.</summary>
    /// <param name="l">Localizador.</param>
    /// <param name="tipo">Tipo de evento.</param>
    /// <returns>Texto traducido.</returns>
    public static string Evento(IStringLocalizer<RecursoWeb> l, TipoEventoEstacion tipo) => l["Est_Evento_" + tipo].Value;

    /// <summary>Texto de un estado de miembro.</summary>
    /// <param name="l">Localizador.</param>
    /// <param name="estado">Estado.</param>
    /// <returns>Texto traducido.</returns>
    public static string Estado(IStringLocalizer<RecursoWeb> l, EstadoMiembro estado) => l["Est_EstadoMiembro_" + estado].Value;

    /// <summary>Texto de un rol.</summary>
    /// <param name="l">Localizador.</param>
    /// <param name="rol">Rol.</param>
    /// <returns>Texto traducido.</returns>
    public static string Rol(IStringLocalizer<RecursoWeb> l, RolEstacion rol) => l["Est_RolNombre_" + rol].Value;

    /// <summary>Texto de un estado de invitacion.</summary>
    /// <param name="l">Localizador.</param>
    /// <param name="estado">Estado.</param>
    /// <returns>Texto traducido.</returns>
    public static string EstadoInvitacion(IStringLocalizer<RecursoWeb> l, RadioAficionado.Dominio.Estaciones.EstadoInvitacion estado) => l["Est_EstadoInv_" + estado].Value;
}
