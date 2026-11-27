using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Registro de los servicios del panel de administracion.</summary>
public static class ConfiguracionAdminWeb
{
    /// <summary>
    /// Registra el almacen cifrado de ajustes, el proveedor de opciones efectivas, el registro en memoria y sustituye
    /// <c>IOptions&lt;OpcionesCorreo&gt;</c> por una version por peticion (lectura en caliente). Debe llamarse DESPUES de <c>Configure&lt;OpcionesCorreo&gt;</c>.
    /// </summary>
    /// <param name="servicios">Servicios.</param>
    /// <returns>Los servicios.</returns>
    public static IServiceCollection AgregarPanelAdministracion(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.TryAddSingleton(TimeProvider.System);
        servicios.AddSingleton<IAlmacenAjustesCorreo, AlmacenAjustesCorreo>();
        servicios.AddSingleton<IProveedorOpcionesCorreo, ProveedorOpcionesCorreo>();
        servicios.AddSingleton<RegistroPanelAdmin>();
        servicios.AddScoped<IOptions<OpcionesCorreo>, OpcionesCorreoEnCaliente>();
        return servicios;
    }
}
