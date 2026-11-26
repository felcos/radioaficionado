using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Interfaz.Temas;

/// <summary>
/// Registro en inyeccion de dependencias de los servicios de temas de Avalonia (Escritorio y Movil).
/// </summary>
public static class RegistroTemas
{
    /// <summary>
    /// Registra <see cref="IServicioTemas"/> y sus adaptadores. Requiere que ya este registrado
    /// <c>IServicioConfiguracion</c> (lo aporta la capa de infraestructura).
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <returns>La misma coleccion (encadenable).</returns>
    public static IServiceCollection AgregarTemasAvalonia(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddSingleton<IAplicadorTema, AplicadorTemaAvalonia>();
        servicios.AddSingleton<IDetectorPreferenciasSistema, DetectorPreferenciasSistemaAvalonia>();
        servicios.AddSingleton<IAlmacenPreferenciaTema, AlmacenPreferenciaTemaConfiguracion>();
        servicios.AddSingleton<IServicioTemas, ServicioTemas>();
        return servicios;
    }
}
