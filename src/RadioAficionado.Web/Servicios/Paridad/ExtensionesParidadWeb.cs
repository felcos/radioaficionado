namespace RadioAficionado.Web.Servicios.Paridad;

/// <summary>Registro en DI de las paginas de paridad Web / app (DXCC, satelites, contest, activaciones y roster).</summary>
public static class ExtensionesParidadWeb
{
    /// <summary>
    /// Registra los servicios de las paginas de paridad. Requiere <c>AgregarDatosDemoWeb</c> (regla "sin sesion = demo").
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <returns>La misma coleccion, para encadenar.</returns>
    public static IServiceCollection AgregarParidadWeb(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IServicioActivacionesWeb, ServicioActivacionesWeb>();
        servicios.AddScoped<IServicioSatelitesWeb, ServicioSatelitesWeb>();
        servicios.AddScoped<IServicioRosterWeb, ServicioRosterWeb>();
        return servicios;
    }
}
