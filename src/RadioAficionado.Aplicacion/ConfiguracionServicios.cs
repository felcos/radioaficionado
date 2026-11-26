using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Aplicacion;

/// <summary>
/// Extensiones para registrar los servicios de la capa de aplicación.
/// </summary>
public static class ConfiguracionServicios
{
    /// <summary>
    /// Registra MediatR handlers y validadores de FluentValidation.
    /// </summary>
    public static IServiceCollection AgregarCapaDeAplicacion(this IServiceCollection servicios)
    {
        Assembly ensamblado = typeof(ConfiguracionServicios).Assembly;

        servicios.AddMediatR(configuracion =>
        {
            configuracion.RegisterServicesFromAssembly(ensamblado);
        });

        servicios.AddValidatorsFromAssembly(ensamblado);

        // Interoperabilidad del log (PRP interoperabilidad-log): resolucion de entidades, indice del logbook,
        // evaluador de necesidades, roster en vivo y aviso de contactos guardados.
        servicios.TryAddSingleton(TimeProvider.System);
        servicios.AddSingleton<ProveedorResolutorEntidades>();
        servicios.AddSingleton<IResolutorEntidades>(proveedor => proveedor.GetRequiredService<ProveedorResolutorEntidades>());
        servicios.AddSingleton<IIndiceLogbook, IndiceLogbook>();
        servicios.AddSingleton<IEvaluadorNecesidades, EvaluadorNecesidades>();
        servicios.AddSingleton<RosterEnVivo>();
        servicios.AddSingleton<LimitadorAvisos>();
        servicios.AddSingleton<IPublicadorQsoGuardado, PublicadorQsoGuardado>();
        servicios.AddScoped<IDetectorDuplicados, DetectorDuplicados>();

        return servicios;
    }
}
