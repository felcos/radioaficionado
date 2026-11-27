using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Emergencias;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Infraestructura.Sqlite;

namespace RadioAficionado.Servicio.Emergencias;

/// <summary>
/// Registro en DI del modulo de emergencias (EmComm). Todo lo que transmite arranca desactivado: los canales de Winlink y de APRS vienen apagados y la cola solo usa
/// los automaticos activados y disponibles; el acceso desde la red local viene desactivado. Los datos van a un contexto SOLO SQLite que nunca se registra en la Web.
/// </summary>
public static class ConfiguracionEmergenciasDi
{
    /// <summary>Registra repositorio, servicios, canales, cola, acceso por PIN y tareas de fondo del modulo de emergencias.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> para la carpeta de datos).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarEmergenciasServicio(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        string carpetaEmergencias = Path.Combine(carpeta, "emergencias");

        servicios.AgregarEmergenciasSqlite(Path.Combine(carpetaEmergencias, "emergencias.db"));
        servicios.AddSingleton(_ => new RepositorioConfiguracionEmergencias(Path.Combine(carpeta, "emergencias.json")));
        servicios.AddSingleton<IConfiguracionEmergencias>(sp => sp.GetRequiredService<RepositorioConfiguracionEmergencias>());

        // El componente de cifrado local es el MISMO que usa Winlink (un unico anillo exportable): solo se crea uno propio si Winlink no lo registro.
        servicios.TryAddSingleton<IProtectorDatosLocales>(_ => new ProtectorDatosLocales(Path.Combine(carpetaEmergencias, "seguridad")));
        servicios.AddSingleton<CifradorEmergencias>();
        servicios.AddSingleton<IRepositorioEmergencias, RepositorioEmergencias>();
        servicios.AddSingleton<ServicioFormularios>();
        servicios.AddSingleton<ServicioMensajesEmergencia>();
        servicios.AddSingleton<ServicioRedEmergencia>();
        servicios.AddSingleton<ServicioRetencion>();
        servicios.AddSingleton<IRegistradorContactoEmergencia, RegistradorContactoEmergencia>();
        servicios.AddSingleton<IControlTareasSecundarias, ControlTareasSecundarias>();
        servicios.AddSingleton<ServicioModoEmergencia>();
        servicios.AddSingleton<GestorPinDispositivos>();
        servicios.AddSingleton<ImportadorPaquete>();

        // Canales de salida. Los manuales solo se ofrecen; los automaticos solo salen si el usuario los activo y estan disponibles.
        servicios.AddSingleton<ICanalDeEnvio, CanalPaqueteFichero>();
        servicios.AddSingleton<ICanalDeEnvio, CanalImpresion>();
        servicios.AddSingleton<ICanalDeEnvio, CanalLecturaVoz>();
        servicios.AddSingleton<ICanalDeEnvio>(sp => new CanalWinlink(() => sp.GetService<IEncoladorCorreo>(), sp.GetRequiredService<IConfiguracionEmergencias>()));
        servicios.AddSingleton<ICanalDeEnvio>(sp =>
        {
            IPuenteAprsEmergencias? puente = null;
            bool resuelto = false;
            return new CanalAprs(
                () =>
                {
                    if (!resuelto)
                    {
                        GestorMensajesAprs? gestor = sp.GetService<GestorMensajesAprs>();
                        IControladorTransmision? controlador = sp.GetService<IControladorTransmision>();
                        IEnlaceTnc? enlace = sp.GetService<IEnlaceTnc>();
                        puente = gestor is not null && controlador is not null && enlace is not null ? new PuenteAprsEmergencias(gestor, controlador, enlace) : null;
                        resuelto = true;
                    }

                    return puente;
                },
                sp.GetRequiredService<IConfiguracionEmergencias>());
        });
        servicios.AddSingleton<ColaMensajes>();
        servicios.AddSingleton(sp => new RecepcionDesdeCorreo(() => sp.GetService<IRepositorioCorreo>(), sp.GetRequiredService<ServicioMensajesEmergencia>()));

        // Copia de seguridad: resolucion perezosa (si el contexto no esta registrado, la copia sigue funcionando sin esta fuente).
        servicios.AddSingleton<IFuenteBackup>(sp => new FuenteBackupEmergencias(
            () => sp.GetService<Microsoft.EntityFrameworkCore.IDbContextFactory<ContextoEmergencias>>(),
            () => sp.GetService<IConfiguracionEmergencias>()?.Actual ?? new ConfiguracionEmergencias()));

        servicios.AddSingleton(sp => new InicializadorEmergencias(
            sp.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<ContextoEmergencias>>(),
            sp.GetRequiredService<ServicioFormularios>(),
            sp.GetRequiredService<IRepositorioEmergencias>(),
            carpetaEmergencias,
            sp.GetRequiredService<ILogger<InicializadorEmergencias>>()));
        servicios.AddSingleton<ServicioReenvioEmergencias>();

        // Entrada de los mensajes que la Web deja en el buzon del movil (ADR-043): se meten en la cola de emergencias y se acusa a la Web.
        servicios.AddHostedService(sp => new RecepcionEmergenciasMovil(
            sp.GetRequiredService<ServicioMensajesEmergencia>(),
            sp.GetService<RadioAficionado.Servicio.Remoto.ClienteRelaySignalR>(),
            sp.GetService<ILogger<RecepcionEmergenciasMovil>>()));
        servicios.AddHostedService<ArranqueEmergencias>();
        return servicios;
    }
}
