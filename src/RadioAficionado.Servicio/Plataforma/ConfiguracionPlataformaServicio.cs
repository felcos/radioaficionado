using Microsoft.AspNetCore.Mvc.ApiExplorer;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Backup;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Servicio.Plataforma;

/// <summary>Registro en DI de la plataforma: paquetes, copias con restaurar, credenciales locales, diagnostico, extensiones, actualizador, telemetria y webhooks.</summary>
public static class ConfiguracionPlataformaServicio
{
    /// <summary>
    /// Registra los servicios de plataforma. Todo lo que sale a la red (actualizador, telemetria, webhooks) arranca DESACTIVADO y sin destino.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> fija la carpeta de datos, como el resto de servicios).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarPlataforma(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string? configurada = configuracion?["ControlRig:CarpetaDatos"];
        string carpeta = configurada is { Length: > 0 }
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        bool carpetaPropia = configurada is { Length: > 0 };

        servicios.AddSingleton(new ServicioAjustesPlataforma(carpeta));
        servicios.AddSingleton<IRegistroAuditoriaConfig>(_ => new RegistroAuditoriaConfig(carpeta));
        servicios.AddSingleton<IAlmacenCredencialesLocales>(sp => new AlmacenCredencialesLocales(carpeta, null, sp.GetRequiredService<IRegistroAuditoriaConfig>()));

        // Copias: si la carpeta de datos esta fijada por configuracion (pruebas, instalaciones especiales) se usa un servicio de copias propio para esa carpeta;
        // si no, el mismo ServicioBackup que ya usa el resto de la aplicacion.
        servicios.AddSingleton<IRestauradorBackup>(sp => carpetaPropia
            ? new ServicioBackup(carpeta, Path.Combine(carpeta, "backups"), sp.GetRequiredService<ILogger<ServicioBackup>>(), null, sp.GetRequiredService<IRegistroAuditoriaConfig>())
            : (IRestauradorBackup)sp.GetRequiredService<IServicioBackup>());
        servicios.AddSingleton(sp => new PlanificadorBackups(
            sp.GetRequiredService<IRestauradorBackup>(),
            sp.GetRequiredService<ServicioAjustesPlataforma>(),
            carpeta,
            sp.GetRequiredService<ILogger<PlanificadorBackups>>(),
            null,
            sp.GetRequiredService<IRegistroAuditoriaConfig>()));

        servicios.AddSingleton<IFuenteSecretosPaquete>(sp => new FuenteSecretosClaveLocal(sp.GetRequiredService<IProtectorDatosLocales>()));
        servicios.AddSingleton<IFuenteSecretosPaquete>(_ => new FuenteSecretosFicheros("webhooks", carpeta, [EmisorWebhooks.NombreFichero]));
        servicios.AddSingleton<IServicioPaquetes>(sp => new ServicioPaquetes(carpeta, sp.GetServices<IFuenteSecretosPaquete>(), sp.GetRequiredService<IRegistroAuditoriaConfig>()));

        servicios.AddSingleton(sp => new EmisorWebhooks(carpeta, sp.GetRequiredService<IProtectorDatosLocales>(), null, null, null, null, sp.GetRequiredService<IRegistroAuditoriaConfig>(), sp.GetService<RadioAficionado.Dominio.Demo.IServicioModoDemo>()));
        servicios.AddSingleton<IEmisorWebhooks>(sp => sp.GetRequiredService<EmisorWebhooks>());

        servicios.AddSingleton<IServicioDiagnostico>(sp => new ServicioDiagnostico(
            carpeta,
            Path.Combine(AppContext.BaseDirectory, "logs"),
            () => sp.GetRequiredService<EmisorWebhooks>().SecretosEnClaro(),
            sp.GetRequiredService<IAlmacenCredencialesLocales>(),
            sp.GetRequiredService<IRegistroAuditoriaConfig>()));
        servicios.AddSingleton<IGestorExtensiones>(sp => new GestorExtensiones(carpeta, sp.GetRequiredService<IAlmacenCredencialesLocales>(), sp.GetRequiredService<IRegistroAuditoriaConfig>()));

        servicios.AddSingleton<IFuenteActualizaciones>(sp => new FuenteActualizacionesAjustes(sp.GetRequiredService<ServicioAjustesPlataforma>()));
        servicios.AddSingleton<IServicioActualizaciones>(sp => new ServicioActualizaciones(
            AppContext.BaseDirectory,
            sp.GetRequiredService<ServicioAjustesPlataforma>(),
            sp.GetRequiredService<IFuenteActualizaciones>(),
            () => typeof(ConfiguracionPlataformaServicio).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
            sp.GetRequiredService<ILogger<ServicioActualizaciones>>(),
            null,
            sp.GetRequiredService<IRegistroAuditoriaConfig>(),
            sp.GetService<RadioAficionado.Dominio.Demo.IServicioModoDemo>()));

        servicios.AddSingleton<IDestinoTelemetria>(_ => new DestinoTelemetriaHttp());
        servicios.AddSingleton<IServicioTelemetria>(sp => new ServicioTelemetria(carpeta, sp.GetRequiredService<IDestinoTelemetria>(), null, null, sp.GetService<RadioAficionado.Dominio.Demo.IServicioModoDemo>()));

        servicios.AddSingleton(sp => new GeneradorOpenApi(sp.GetRequiredService<IApiDescriptionGroupCollectionProvider>()));
        // En pruebas (entorno Testing) sin carpeta de datos propia, las tareas que escriben solas en disco no arrancan: no deben tocar los datos reales del usuario.
        bool Habilitada(IServiceProvider sp) => carpetaPropia || !string.Equals(sp.GetRequiredService<IHostEnvironment>().EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase);
        servicios.AddHostedService(sp => new ServicioPlanificadorBackups(sp.GetRequiredService<PlanificadorBackups>(), sp.GetRequiredService<IServicioConfiguracion>(), sp.GetRequiredService<ILogger<ServicioPlanificadorBackups>>(), Habilitada(sp)));
        servicios.AddHostedService<ServicioWebhooksEventos>();
        servicios.AddHostedService(sp => new ServicioSesionLocal(sp.GetRequiredService<IAlmacenCredencialesLocales>(), carpeta, sp.GetRequiredService<ILogger<ServicioSesionLocal>>(), Habilitada(sp)));
        return servicios;
    }
}
