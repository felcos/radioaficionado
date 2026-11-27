namespace RadioAficionado.Web.Servicios.Demo;

/// <summary>Registro en DI de la demostracion de la Web publica (PRP paridad web/app).</summary>
public static class ExtensionesDemoWeb
{
    /// <summary>
    /// Registra el proveedor de datos demo (singleton, en memoria, sin base de datos) y la regla "sin sesion = demo; con sesion = tus datos".
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <returns>La misma coleccion, para encadenar.</returns>
    public static IServiceCollection AgregarDatosDemoWeb(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddSingleton<IProveedorDatosDemoWeb>(proveedor => new ProveedorDatosDemoWeb(proveedor.GetService<TimeProvider>()));
        servicios.AddScoped<IServicioDatosWeb, ServicioDatosWeb>();
        return servicios;
    }
}
