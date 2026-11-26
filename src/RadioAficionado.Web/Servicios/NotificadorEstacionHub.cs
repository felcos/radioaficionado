using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Hubs;

namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Entrega a la estacion de casa la politica y las ordenes de corte o expulsion, y reordena los grupos de difusion de los hubs cuando
/// cambian los permisos de alguien. La web SOLO identifica y reenvia: la estacion decide y aplica.
/// </summary>
public sealed class NotificadorEstacionHub : INotificadorEstacion
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private readonly IHubContext<HubTunelServicio, IClienteHubTunel> _tunel;
    private readonly IHubContext<HubRelayRig, IClienteHubRelay> _relay;
    private readonly RegistroServiciosConectados _servicios;
    private readonly RegistroEstacionesConectadas _conectadas;
    private readonly IServiceScopeFactory _ambitos;
    private readonly TimeProvider _reloj;
    private readonly ILogger<NotificadorEstacionHub> _logger;

    /// <summary>Crea el notificador.</summary>
    /// <param name="tunel">Contexto del hub de la estacion de casa.</param>
    /// <param name="relay">Contexto del hub de los navegadores.</param>
    /// <param name="servicios">Registro de estaciones de casa conectadas.</param>
    /// <param name="conectadas">Registro de conexiones de miembros.</param>
    /// <param name="ambitos">Fabrica de ambitos (para comprobar la membresia al reordenar grupos).</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro tecnico.</param>
    public NotificadorEstacionHub(
        IHubContext<HubTunelServicio, IClienteHubTunel> tunel,
        IHubContext<HubRelayRig, IClienteHubRelay> relay,
        RegistroServiciosConectados servicios,
        RegistroEstacionesConectadas conectadas,
        IServiceScopeFactory ambitos,
        TimeProvider reloj,
        ILogger<NotificadorEstacionHub> logger)
    {
        _tunel = tunel;
        _relay = relay;
        _servicios = servicios;
        _conectadas = conectadas;
        _ambitos = ambitos;
        _reloj = reloj;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task PoliticaCambiadaAsync(string propietarioId, PoliticaEstacionDto politica, CancellationToken ct = default)
    {
        await EnviarComandoInternoAsync(propietarioId, TipoComandoRig.SincronizarPolitica, new Dictionary<string, string> { ["politica"] = JsonSerializer.Serialize(politica, _json) }).ConfigureAwait(false);
        await ReordenarGruposAsync(propietarioId, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ExpulsarAsync(string propietarioId, string usuarioId, string codigo, CancellationToken ct = default)
    {
        await EnviarComandoInternoAsync(propietarioId, TipoComandoRig.ExpulsarMiembro, new Dictionary<string, string> { ["miembroId"] = usuarioId }).ConfigureAwait(false);
        foreach (string conexion in _conectadas.ConexionesDe(propietarioId, usuarioId))
        {
            await QuitarDeGruposAsync(conexion, propietarioId).ConfigureAwait(false);
            await _relay.Clients.Client(conexion).RecibirExpulsion(codigo).ConfigureAwait(false);
            _conectadas.Quitar(conexion);
        }
    }

    /// <inheritdoc />
    public async Task CorteAsync(string propietarioId, bool activo, CancellationToken ct = default)
    {
        await EnviarComandoInternoAsync(propietarioId, TipoComandoRig.CorteGeneral, new Dictionary<string, string> { ["activo"] = activo ? "true" : "false" }).ConfigureAwait(false);
        if (!activo)
        {
            return;
        }

        foreach (ConexionMiembro c in _conectadas.ConexionesDeEstacion(propietarioId))
        {
            await QuitarDeGruposAsync(c.ConexionId, propietarioId).ConfigureAwait(false);
            await _relay.Clients.Client(c.ConexionId).RecibirExpulsion("corte").ConfigureAwait(false);
            _conectadas.Quitar(c.ConexionId);
        }
    }

    /// <inheritdoc />
    public Task AvisarPropietarioAsync(string propietarioId, string codigo, IReadOnlyDictionary<string, string>? datos = null, CancellationToken ct = default)
        => _relay.Clients.User(propietarioId).RecibirAvisoEstacion(new AvisoEstacionDto(propietarioId, codigo, datos));

    /// <summary>Envia a la estacion de casa un comando propio de la web (no tiene destinatario: su respuesta se descarta).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="tipo">Tipo de comando.</param>
    /// <param name="payload">Datos.</param>
    /// <returns>Tarea.</returns>
    public async Task EnviarComandoInternoAsync(string propietarioId, TipoComandoRig tipo, Dictionary<string, string> payload)
    {
        string? conexion = _servicios.ObtenerConnectionId(propietarioId);
        if (string.IsNullOrWhiteSpace(conexion))
        {
            return;
        }

        ComandoRemotoRig comando = new(Guid.NewGuid(), tipo, propietarioId, payload, DateTime.UtcNow);
        _conectadas.RegistrarComando(comando.Id, RegistroEstacionesConectadas.SinDestino, _reloj.GetUtcNow());
        try
        {
            await _tunel.Clients.Client(conexion).EjecutarComandoRig(comando).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _logger.LogWarning(ex, "No se pudo entregar {Tipo} a la estacion de casa de {Propietario}", tipo, LimpiarId(propietarioId));
        }
    }

    /// <summary>Vuelve a calcular los grupos de cada conexion de miembro de una estacion segun sus permisos actuales.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task ReordenarGruposAsync(string propietarioId, CancellationToken ct = default)
    {
        IReadOnlyList<ConexionMiembro> conexiones = _conectadas.ConexionesDeEstacion(propietarioId);
        if (conexiones.Count == 0)
        {
            return;
        }

        try
        {
            using IServiceScope ambito = _ambitos.CreateScope();
            ServicioEstacionCompartida servicio = ambito.ServiceProvider.GetRequiredService<ServicioEstacionCompartida>();
            foreach (ConexionMiembro c in conexiones)
            {
                AutorizacionEstacion? auth = await servicio.AutorizarAsync(propietarioId, c.UsuarioId, ct).ConfigureAwait(false);
                await QuitarDeGruposAsync(c.ConexionId, propietarioId).ConfigureAwait(false);
                if (auth is null || !auth.EstacionDisponible)
                {
                    continue;
                }

                await AnadirAGruposAsync(c.ConexionId, propietarioId, auth).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Ante cualquier duda se retira a todos de los grupos (nunca se deja a nadie con acceso de mas).
            _logger.LogWarning(ex, "No se pudieron reordenar los grupos de la estacion de {Propietario}: se retira a los miembros", LimpiarId(propietarioId));
            foreach (ConexionMiembro c in conexiones)
            {
                await QuitarDeGruposAsync(c.ConexionId, propietarioId).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Anade una conexion a los grupos que sus permisos permiten.</summary>
    /// <param name="conexionId">Conexion.</param>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="auth">Autorizacion de la persona.</param>
    /// <returns>Tarea.</returns>
    public async Task AnadirAGruposAsync(string conexionId, string propietarioId, AutorizacionEstacion auth)
    {
        (PermisoEstacion Permiso, GrupoEstacion Grupo)[] mapa =
        [
            (PermisoEstacion.VerEstado, GrupoEstacion.Estado),
            (PermisoEstacion.VerEspectro, GrupoEstacion.Espectro),
            (PermisoEstacion.VerDecodificaciones, GrupoEstacion.Decodificaciones),
            (PermisoEstacion.EscucharAudio, GrupoEstacion.Audio)
        ];
        foreach ((PermisoEstacion permiso, GrupoEstacion grupo) in mapa)
        {
            if (auth.Puede(permiso))
            {
                await _relay.Groups.AddToGroupAsync(conexionId, RegistroEstacionesConectadas.NombreGrupo(propietarioId, grupo)).ConfigureAwait(false);
            }
        }
    }

    private async Task QuitarDeGruposAsync(string conexionId, string propietarioId)
    {
        foreach (GrupoEstacion grupo in Enum.GetValues<GrupoEstacion>())
        {
            await _relay.Groups.RemoveFromGroupAsync(conexionId, RegistroEstacionesConectadas.NombreGrupo(propietarioId, grupo)).ConfigureAwait(false);
        }
    }

    private static string LimpiarId(string id) => HubRelayRig.LimpiarParaLog(id);
}

/// <summary>
/// Envia al Servicio de casa la senal de presencia del propietario mientras tiene algun navegador o movil abierto y la estacion esta
/// compartida (el modo estricto suspende a los terceros si pasan mas de 60 s sin ella). Tambien la envia la pantalla local del PC de casa.
/// </summary>
public sealed class ServicioPresenciaPropietario : BackgroundService
{
    /// <summary>Cada cuanto se envia la senal (la estacion exige una cada 60 s como maximo).</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(15);

    private readonly RegistroPresenciaPropietario _presencia;
    private readonly NotificadorEstacionHub _notificador;
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<ServicioPresenciaPropietario> _logger;

    /// <summary>Crea el servicio.</summary>
    /// <param name="presencia">Registro de propietarios con alguna conexion abierta.</param>
    /// <param name="notificador">Notificador.</param>
    /// <param name="ambitos">Fabrica de ambitos.</param>
    /// <param name="logger">Registro tecnico.</param>
    public ServicioPresenciaPropietario(RegistroPresenciaPropietario presencia, NotificadorEstacionHub notificador, IServiceScopeFactory ambitos, ILogger<ServicioPresenciaPropietario> logger)
    {
        _presencia = presencia;
        _notificador = notificador;
        _ambitos = ambitos;
        _logger = logger;
    }

    /// <summary>Un ciclo: envia la presencia de cada propietario conectado cuya estacion esta compartida.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Numero de senales enviadas.</returns>
    public async Task<int> EjecutarCicloAsync(CancellationToken ct = default)
    {
        int enviadas = 0;
        foreach (string propietario in _presencia.Conectados())
        {
            try
            {
                using IServiceScope ambito = _ambitos.CreateScope();
                ServicioEstacionCompartida servicio = ambito.ServiceProvider.GetRequiredService<ServicioEstacionCompartida>();
                if (await servicio.EstaHabilitadaAsync(propietario, ct).ConfigureAwait(false))
                {
                    await _notificador.EnviarComandoInternoAsync(propietario, TipoComandoRig.PresenciaPropietario, new Dictionary<string, string>()).ConfigureAwait(false);
                    enviadas++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "No se pudo enviar la presencia del propietario");
            }
        }

        return enviadas;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer t = new(Intervalo);
        try
        {
            while (await t.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await EjecutarCicloAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Parada ordenada.
        }
    }
}

/// <summary>Propietarios con al menos una conexion abierta al relay (navegador o movil): base de la presencia en modo estricto.</summary>
public sealed class RegistroPresenciaPropietario
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, HashSet<string>> _conexiones = new(StringComparer.Ordinal);

    /// <summary>Anota una conexion del propietario.</summary>
    /// <param name="usuarioId">Propietario.</param>
    /// <param name="conexionId">Conexion.</param>
    public void Conectar(string usuarioId, string conexionId)
    {
        HashSet<string> conjunto = _conexiones.GetOrAdd(usuarioId, _ => new HashSet<string>(StringComparer.Ordinal));
        lock (conjunto)
        {
            conjunto.Add(conexionId);
        }
    }

    /// <summary>Quita una conexion.</summary>
    /// <param name="usuarioId">Propietario.</param>
    /// <param name="conexionId">Conexion.</param>
    public void Desconectar(string usuarioId, string conexionId)
    {
        if (_conexiones.TryGetValue(usuarioId, out HashSet<string>? conjunto))
        {
            lock (conjunto)
            {
                conjunto.Remove(conexionId);
                if (conjunto.Count == 0)
                {
                    _conexiones.TryRemove(usuarioId, out _);
                }
            }
        }
    }

    /// <summary>Propietarios con alguna conexion abierta.</summary>
    /// <returns>Identificadores.</returns>
    public IReadOnlyList<string> Conectados() => _conexiones.Keys.ToList();
}

/// <summary>Registro en DI de la estacion compartida en la Web.</summary>
public static class ConfiguracionEstacionWeb
{
    /// <summary>Registra repositorio EF, registro de conexiones, notificador por hubs, presencia del propietario y los servicios de Aplicacion.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarEstacionCompartidaWeb(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddSingleton(TimeProvider.System);
        servicios.AddScoped<RadioAficionado.Dominio.Estaciones.IRepositorioEstacionCompartida, RepositorioEstacionCompartidaEf>();
        servicios.AddScoped<RadioAficionado.Aplicacion.Estaciones.IProveedorDatosUsuarioEstacion, ProveedorDatosUsuarioEstacion>();
        servicios.AddSingleton<RegistroEstacionesConectadas>();
        servicios.AddSingleton<RegistroPresenciaPropietario>();
        servicios.AddSingleton<NotificadorEstacionHub>();
        servicios.AddSingleton<RadioAficionado.Aplicacion.Estaciones.INotificadorEstacion>(sp => sp.GetRequiredService<NotificadorEstacionHub>());
        servicios.AddHostedService<ServicioPresenciaPropietario>();
        servicios.AddHostedService<ServicioMantenimientoEstacion>();
        RadioAficionado.Aplicacion.Estaciones.ConfiguracionEstacionCompartida.AgregarEstacionCompartidaAplicacion(servicios);
        return servicios;
    }
}
