using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Reloj;
using RadioAficionado.Nativo.Rotador;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Satelites;

/// <summary>
/// Registro en DI del seguimiento de satelites (PRP satelites-doppler-rotor): ajustes y resumenes en JSON local, proceso <c>rotctld</c> en
/// loopback, servicio de seguimiento, alertas de pasos, autodiagnostico, comprobador de hora y puente al hub local.
/// </summary>
public static class ConfiguracionSeguimientoServicio
{
    /// <summary>
    /// Registra los servicios del seguimiento de satelites.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (seccion <c>ControlRig:CarpetaDatos</c> para la carpeta de datos).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarSeguimientoSatelites(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.AddSingleton<IRepositorioAjustesSeguimiento>(sp =>
        {
            RepositorioAjustesSeguimientoJson repositorio = new(
                Path.Combine(carpeta, "seguimiento-satelites.json"),
                sp.GetService<ILogger<RepositorioAjustesSeguimientoJson>>());
            ConfiguracionSatelites satelites = sp.GetRequiredService<ConfiguracionSatelites>();
            satelites.DescargaAutomatica = repositorio.Actual.DescargaAutomaticaTle;
            repositorio.Cambiado += (_, _) => satelites.DescargaAutomatica = repositorio.Actual.DescargaAutomaticaTle;
            return repositorio;
        });
        servicios.AddSingleton<IRegistroPasosSeguidos>(_ => new RegistroPasosSeguidosJson(Path.Combine(carpeta, "pasos-seguidos.json")));

        servicios.AddSingleton<GestorProcesoRotctld>(sp => new GestorProcesoRotctld(
            null,
            null,
            Path.Combine(carpeta, "rotctld.pid"),
            sp.GetService<ILogger<GestorProcesoRotctld>>()));
        servicios.AddSingleton<ConexionRotorRotctld>();
        servicios.AddSingleton<IConexionRotor>(sp => sp.GetRequiredService<ConexionRotorRotctld>());
        servicios.AddSingleton<IContextoRadio>(sp => new ContextoRadioServicio(sp.GetRequiredService<ServicioConexionRig>()));

        servicios.AddSingleton<IComprobadorRelojSistema>(sp =>
        {
            IRepositorioAjustesSeguimiento ajustes = sp.GetRequiredService<IRepositorioAjustesSeguimiento>();
            return new ComprobadorRelojSistema(() => ajustes.Actual.ServidorHora, sp.GetService<TimeProvider>(), null, sp.GetService<ILogger<ComprobadorRelojSistema>>());
        });

        servicios.AddSingleton<ServicioSeguimientoSatelite>(sp => new ServicioSeguimientoSatelite(
            sp.GetRequiredService<IFuenteElementosOrbitales>(),
            sp.GetRequiredService<IServicioSatelites>(),
            sp.GetRequiredService<IServicioConfiguracion>(),
            sp.GetRequiredService<IRepositorioAjustesSeguimiento>(),
            sp.GetRequiredService<IRegistroPasosSeguidos>(),
            sp.GetRequiredService<IControlRig>(),
            sp.GetRequiredService<ICoordinadorPtt>(),
            sp.GetRequiredService<IConexionRotor>(),
            sp.GetRequiredService<IContextoRadio>(),
            sp.GetRequiredService<RegistroModoDemo>(),
            sp.GetRequiredService<IComprobadorRelojSistema>(),
            sp.GetService<IAuditoriaRemota>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<ServicioSeguimientoSatelite>>()));
        servicios.AddSingleton<IServicioSeguimientoSatelite>(sp => sp.GetRequiredService<ServicioSeguimientoSatelite>());
        servicios.AddSingleton<IControlSeguimientoRemoto>(sp => sp.GetRequiredService<ServicioSeguimientoSatelite>());
        servicios.AddHostedService(sp => sp.GetRequiredService<ServicioSeguimientoSatelite>());

        servicios.AddSingleton<AutodiagnosticoSeguimiento>(sp => new AutodiagnosticoSeguimiento(
            sp.GetRequiredService<IRepositorioAjustesSeguimiento>(),
            sp.GetRequiredService<IServicioConfiguracion>(),
            sp.GetRequiredService<IContextoRadio>(),
            sp.GetRequiredService<IFuenteElementosOrbitales>(),
            sp.GetRequiredService<IConexionRotor>(),
            sp.GetRequiredService<IComprobadorRelojSistema>(),
            null,
            sp.GetService<TimeProvider>()));

        servicios.AddSingleton<ServicioAlertasPasos>();
        servicios.AddHostedService(sp => sp.GetRequiredService<ServicioAlertasPasos>());
        servicios.AddHostedService<PuenteSeguimientoSignalR>();
        return servicios;
    }
}
