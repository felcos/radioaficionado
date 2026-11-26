using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Nativo.Rig.Conexion;
using RadioAficionado.Nativo.Rig.Hamlib;
using RadioAficionado.Nativo.Rig.Migracion;
using RadioAficionado.Infraestructura.Ptt;
using RadioAficionado.Nativo.Rig.Ptt;
using RadioAficionado.Nativo.Rig.Puertos;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Seguridad;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Registro en DI del control de radio del Servicio: catalogo, motor Hamlib, perfiles, conexion unica y diagnostico.
/// </summary>
public static class ConfiguracionControlRig
{
    /// <summary>
    /// Registra los servicios del control de radio.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (seccion <c>ControlRig</c>: <c>CarpetaDatos</c> y <c>RutaConfiguracionEscritorio</c>).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarControlRigServicio(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.AddSingleton<ILocalizadorHamlib, LocalizadorHamlib>();
        servicios.AddSingleton<IProveedorSalidaHamlib, ProveedorSalidaHamlibProceso>();
        servicios.AddSingleton<ICatalogoRadios>(sp => new ServicioCatalogoRadios(
            sp.GetRequiredService<IProveedorSalidaHamlib>(),
            Path.Combine(carpeta, "catalogo-radios.json"),
            null,
            sp.GetService<ILogger<ServicioCatalogoRadios>>()));
        servicios.AddSingleton<IFabricaProcesoMotor, FabricaProcesoRigctld>();
        servicios.AddSingleton<IGestorMotorRig>(sp => new GestorProcesoRigctld(
            sp.GetRequiredService<ILocalizadorHamlib>(),
            sp.GetRequiredService<IFabricaProcesoMotor>(),
            sp.GetService<ILogger<GestorProcesoRigctld>>(),
            null,
            null,
            Path.Combine(carpeta, "rigctld.pid")));

        servicios.AddSingleton<RepositorioPerfilesRadioJson>(sp => new RepositorioPerfilesRadioJson(
            Path.Combine(carpeta, "perfiles-radio.json"),
            sp.GetService<ILogger<RepositorioPerfilesRadioJson>>()));
        servicios.AddSingleton<IRepositorioPerfilesRadio>(sp => sp.GetRequiredService<RepositorioPerfilesRadioJson>());
        servicios.AddSingleton<GestorPerfilesRadio>();

        servicios.AddSingleton<IEnumeradorPuertos, EnumeradorPuertosSistema>();
        servicios.AddSingleton<IComprobadorPuertoSerie, ComprobadorPuertoSerie>();
        servicios.AddSingleton<IFabricaClientesRig, FabricaClientesRig>();
        servicios.AddSingleton<RegistroDiagnosticoCat>();

        // Arbitro y vigilante de PTT (un titular, limite de 180 s, liberacion al perder al titular). Todo PTT entra por aqui.
        // Hardware propio de PTT (tarjetas CM108 por HID y pines de la placa), historial de transmisiones y modo bloqueo.
        servicios.AddSingleton<IProveedorHid, ProveedorHidSharp>();
        servicios.AddSingleton<IProveedorGpio>(sp => new ProveedorGpioSistema(null, sp.GetService<ILogger<ProveedorGpioSistema>>()));
        servicios.AddSingleton<ICatalogoDispositivosPtt>(sp => new CatalogoDispositivosHid(sp.GetRequiredService<IProveedorHid>()));
        servicios.AddSingleton<IFabricaControladoresPtt>(sp => new FabricaControladoresPtt(
            sp.GetRequiredService<IProveedorHid>(),
            sp.GetRequiredService<IProveedorGpio>(),
            null,
            sp.GetService<ILogger<FabricaControladoresPtt>>()));
        servicios.AddSingleton<IRegistroTransmisiones>(sp => new RegistroTransmisionesJsonl(
            Path.Combine(carpeta, "transmisiones.jsonl"),
            sp.GetService<ILogger<RegistroTransmisionesJsonl>>()));
        servicios.AddSingleton<IAlmacenBloqueoPtt>(sp => new AlmacenBloqueoPttJson(
            Path.Combine(carpeta, "bloqueo-ptt.json"),
            null,
            sp.GetService<ILogger<AlmacenBloqueoPttJson>>()));
        servicios.AddSingleton<ICoordinadorPtt>(sp => new CoordinadorPtt(
            null,
            sp.GetService<ILogger<CoordinadorPtt>>(),
            null,
            sp.GetService<IRegistroTransmisiones>(),
            sp.GetService<IAlmacenBloqueoPtt>()));
        servicios.AddSingleton<BufferAvisosPtt>(sp => new BufferAvisosPtt(sp.GetRequiredService<ICoordinadorPtt>()));
        servicios.AddSingleton<IFuenteEventosEnergia, FuenteEventosEnergiaSistema>();
        servicios.AddSingleton<ServicioConexionRig>();
        servicios.AddSingleton<IControlRig, ControlRigActivo>();

        // Seguridad de la ruta remota y local (Fase 4)
        servicios.AddSingleton<IAuditoriaRemota>(sp => new RegistroAuditoriaRemota(sp.GetService<ILogger<RegistroAuditoriaRemota>>()));
        servicios.AddSingleton<LimitadorComandosRemotos>(_ => new LimitadorComandosRemotos());
        servicios.AddSingleton<PropietarioEstacion>(_ =>
        {
            string? propietario = configuracion?["Remoto:UsuarioPropietarioId"];
            return new PropietarioEstacion(propietario, fijadoPorConfiguracion: !string.IsNullOrWhiteSpace(propietario));
        });
        servicios.AddSingleton<ServicioComandosRemotosRig>();
        servicios.AddSingleton<ServicioTokenSesionLocal>();
        servicios.AddSingleton<IValidadorCredencialLocal>(sp => sp.GetRequiredService<ServicioTokenSesionLocal>());

        // Radio compartido: proxy rigctl solo en loopback (desactivado por defecto; se activa desde la pantalla de radio)
        servicios.AddSingleton<ServidorProxyRigctl>(sp =>
        {
            string rutaAjustes = Path.Combine(carpeta, "ajustes-control-rig.json");
            AjustesProxyRigctl ajustes = AjustesProxyRigctl.Leer(rutaAjustes);
            if (bool.TryParse(configuracion?["ControlRig:ProxyRigctl:Habilitado"], out bool habilitado))
            {
                ajustes = ajustes with { Habilitado = habilitado };
            }

            if (int.TryParse(configuracion?["ControlRig:ProxyRigctl:Puerto"], out int puerto) && AjustesProxyRigctl.PuertoValido(puerto))
            {
                ajustes = ajustes with { Puerto = puerto };
            }

            ServicioConexionRig conexion = sp.GetRequiredService<ServicioConexionRig>();
            return new ServidorProxyRigctl(
                () => conexion.ControlRig,
                sp.GetRequiredService<ICoordinadorPtt>(),
                ajustes,
                rutaAjustes,
                sp.GetRequiredService<IAuditoriaRemota>(),
                sp.GetService<ILogger<ServidorProxyRigctl>>());
        });
        servicios.AddHostedService(sp => sp.GetRequiredService<ServidorProxyRigctl>());

        servicios.AddHostedService(sp => new InicializadorPerfilesRadio(
            sp.GetRequiredService<RepositorioPerfilesRadioJson>(),
            sp.GetService<ILogger<InicializadorPerfilesRadio>>(),
            ConstruirRutasHeredadas(configuracion)));

        servicios.AddHostedService<ActivadorBufferAvisosPtt>();

        // Estado seguro del PTT: libera al arrancar (antes de aceptar ordenes), al parar y al suspenderse el sistema.
        servicios.AddHostedService(sp => new ServicioEstadoSeguroPtt(
            sp.GetRequiredService<IRepositorioPerfilesRadio>(),
            sp.GetService<IFabricaControladoresPtt>(),
            sp.GetRequiredService<ICoordinadorPtt>(),
            sp.GetService<ILogger<ServicioEstadoSeguroPtt>>()));
        servicios.AddHostedService(sp => new VigilanteEnergiaPtt(
            sp.GetRequiredService<ICoordinadorPtt>(),
            sp.GetService<IFuenteEventosEnergia>(),
            null,
            sp.GetService<ILogger<VigilanteEnergiaPtt>>()));

        return servicios;
    }

    private static IReadOnlyList<(string Ruta, string Origen)> ConstruirRutasHeredadas(IConfiguration? configuracion)
    {
        List<(string, string)> rutas = new()
        {
            (Path.Combine(AppContext.BaseDirectory, "configuracion-rig.json"), "Servicio")
        };

        string? escritorio = configuracion?["ControlRig:RutaConfiguracionEscritorio"];
        if (!string.IsNullOrWhiteSpace(escritorio))
        {
            rutas.Add((escritorio, "Escritorio"));
        }

        return rutas;
    }
}

/// <summary>
/// Al arrancar el Servicio, si todavia no hay perfiles, convierte la configuracion de radio anterior (Servicio y, si se indica su ruta, Escritorio)
/// en perfiles. Solo ocurre una vez; ningun perfil queda activo.
/// </summary>
public sealed class InicializadorPerfilesRadio : IHostedService
{
    private readonly RepositorioPerfilesRadioJson _repositorio;
    private readonly ILogger<InicializadorPerfilesRadio>? _logger;
    private readonly IReadOnlyList<(string Ruta, string Origen)> _rutas;

    /// <summary>Crea el inicializador.</summary>
    /// <param name="repositorio">Repositorio de perfiles.</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="rutas">Archivos de configuracion anterior a migrar y su origen.</param>
    public InicializadorPerfilesRadio(
        RepositorioPerfilesRadioJson repositorio,
        ILogger<InicializadorPerfilesRadio>? logger,
        IReadOnlyList<(string Ruta, string Origen)> rutas)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _logger = logger;
        _rutas = rutas ?? throw new ArgumentNullException(nameof(rutas));
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await MigrarAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "No se pudo migrar la configuracion de radio anterior a perfiles.");
        }
    }

    /// <summary>
    /// Migra la configuracion anterior si no se hizo antes y no hay perfiles.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Perfiles creados (vacio si no habia nada que migrar o ya estaba hecho).</returns>
    public async Task<IReadOnlyList<PerfilRadio>> MigrarAsync(CancellationToken ct = default)
    {
        if (await _repositorio.MigracionRealizadaAsync(ct).ConfigureAwait(false))
        {
            return Array.Empty<PerfilRadio>();
        }

        List<ConfiguracionRigHeredada?> fuentes = _rutas
            .Select(r => LectorConfiguracionRigHeredada.Leer(r.Ruta, r.Origen))
            .ToList();

        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(fuentes);
        foreach (PerfilRadio perfil in resultado.Perfiles)
        {
            await _repositorio.GuardarAsync(perfil, ct).ConfigureAwait(false);
        }

        foreach (string aviso in resultado.Avisos)
        {
            _logger?.LogInformation("Migracion de configuracion de radio: {Aviso}", aviso);
        }

        await _repositorio.MarcarMigracionRealizadaAsync(ct).ConfigureAwait(false);
        return resultado.Perfiles;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
