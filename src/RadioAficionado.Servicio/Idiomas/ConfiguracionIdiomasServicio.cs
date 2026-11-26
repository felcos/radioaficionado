using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Servicio.Idiomas;

/// <summary>
/// Registro de la localizacion del Servicio local: recursos con respaldo al espanol, culturas soportadas y
/// restriccion de la ruta con prefijo de cultura derivadas del registro de idiomas (anadir un idioma no exige
/// tocar este codigo).
/// </summary>
public static class ConfiguracionIdiomasServicio
{
    /// <summary>
    /// Registra la localizacion. Sin <c>ResourcesPath</c> a proposito: el marcador <c>RecursoCompartido</c> ya vive en
    /// la carpeta <c>Resources</c> y su nombre coincide con el recurso incrustado (con <c>ResourcesPath</c> el
    /// localizador buscaba <c>...Resources.Resources.RecursoCompartido</c> y las vistas mostraban las claves).
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="esDesarrollo">Si es entorno de desarrollo (habilita los modos de depuracion de idioma).</param>
    /// <param name="configuracion">Configuracion (claves <c>Idiomas:ClavesVisibles</c> e <c>Idiomas:Pseudo</c>).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarLocalizacionServicio(this IServiceCollection servicios, bool esDesarrollo, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        servicios.AddLocalization();
        servicios.Replace(ServiceDescriptor.Singleton<IStringLocalizerFactory>(proveedor => new FabricaLocalizadorConRespaldo(
            ActivatorUtilities.CreateInstance<ResourceManagerStringLocalizerFactory>(proveedor),
            proveedor.GetRequiredService<RegistroIdiomas>(),
            proveedor.GetRequiredService<OpcionesDepuracionIdioma>(),
            proveedor.GetRequiredService<ILogger<FabricaLocalizadorConRespaldo>>())));
        servicios.AddSingleton(new OpcionesDepuracionIdioma(
            esDesarrollo && configuracion.GetValue<bool>("Idiomas:ClavesVisibles"),
            esDesarrollo && configuracion.GetValue<bool>("Idiomas:Pseudo")));
        servicios.AddSingleton(IdiomasDisponibles.Registro);
        return servicios;
    }

    /// <summary>
    /// Opciones de localizacion derivadas del registro: espanol por defecto, culturas soportadas y proveedor por ruta.
    /// </summary>
    /// <param name="registro">Registro de idiomas.</param>
    /// <returns>Opciones listas para <c>UseRequestLocalization</c>.</returns>
    public static RequestLocalizationOptions CrearOpciones(RegistroIdiomas registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        List<CultureInfo> culturas = registro.Culturas.ToList();
        RequestLocalizationOptions opciones = new()
        {
            DefaultRequestCulture = new RequestCulture(CultureInfo.GetCultureInfo(registro.CodigoPorDefecto)),
            SupportedCultures = culturas,
            SupportedUICultures = culturas
        };

        opciones.RequestCultureProviders.Insert(0, new RouteDataRequestCultureProvider
        {
            RouteDataStringKey = "cultura",
            UIRouteDataStringKey = "cultura"
        });

        return opciones;
    }
}
