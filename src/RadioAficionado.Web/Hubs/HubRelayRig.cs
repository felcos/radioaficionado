using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Hubs;

/// <summary>
/// Hub de SignalR al que se conecta el navegador del usuario.
/// Autenticado con cookie de Identity (navegador) o con el ticket de un solo uso del movil. Recibe comandos del navegador
/// y los reenvia al servicio local a traves del HubTunelServicio.
/// </summary>
[Authorize(AuthenticationSchemes = ManejadoresMovil.EsquemasHub)]
public class HubRelayRig(
    RegistroServiciosConectados _registro,
    IHubContext<HubTunelServicio, IClienteHubTunel> _hubTunel,
    ILogger<HubRelayRig> _logger,
    ControladorTimeoutPtt? _timeoutPtt = null,
    ComprobadorVigenciaMovil? _vigencia = null,
    RegistroConexionesMovil? _conexionesMovil = null,
    RegistroSuscripciones? _suscripciones = null,
    RegistroDispositivosRevocados? _revocados = null,
    IServicioSesionMovil? _sesionMovil = null,
    RegistroEstacionesConectadas? _estaciones = null,
    ServicioEstacionCompartida? _servicioEstacion = null,
    RegistroPresenciaPropietario? _presencia = null) : Hub<IClienteHubRelay>
{
    /// <summary>
    /// Datos del payload que solo puede poner el servidor web (el navegador no puede suplantarlos): identidad del cliente remoto para
    /// el arbitro de PTT y orden de forzar la liberacion.
    /// </summary>
    private static readonly string[] _clavesReservadas = ["clienteId", "forzar"];

    /// <summary>
    /// Comandos que SOLO envia el servidor web a la estacion de casa a partir de la base de datos (politica, expulsiones, corte y presencia):
    /// un navegador o un movil nunca puede enviarlos por el relay.
    /// </summary>
    private static readonly TipoComandoRig[] _comandosSoloServidor =
    [
        TipoComandoRig.SincronizarPolitica, TipoComandoRig.ExpulsarMiembro, TipoComandoRig.CorteGeneral, TipoComandoRig.PresenciaPropietario
    ];

    /// <summary>Prefijo del identificador del cliente remoto ante el arbitro de PTT del servicio local.</summary>
    public const string PrefijoCliente = "web:";

    /// <summary>Prefijo del identificador del cliente movil ante el arbitro de PTT del servicio local.</summary>
    public const string PrefijoClienteMovil = "movil:";

    /// <summary>Identificador del dispositivo movil de la conexion, o null si es un navegador.</summary>
    private Guid? Dispositivo => ClaimsMovil.ObtenerDispositivo(Context.User);

    /// <summary>
    /// Para un movil comprueba en cada llamada que el dispositivo sigue vigente (no revocado, no caducado, sello vigente). Si no lo
    /// esta, cierra la conexion y rechaza la llamada.
    /// </summary>
    private async Task ComprobarDispositivoAsync()
    {
        Guid? dispositivo = Dispositivo;
        if (dispositivo is null)
        {
            return;
        }

        string usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
        bool vigente = !(_revocados?.EstaRevocado(dispositivo.Value) ?? false)
            && (_vigencia is null || await _vigencia.EstaVigenteAsync(dispositivo.Value, usuarioId, Context.User?.FindFirst(ClaimsMovil.Sello)?.Value));
        if (!vigente)
        {
            _logger.LogWarning("Dispositivo movil {DispositivoId} no vigente: se cierra la conexion", dispositivo);
            Context.Abort();
            throw new HubException("No autorizado.");
        }
    }

    /// <summary>Version del protocolo, version minima de la app y funciones del servidor.</summary>
    /// <returns>Informacion de version.</returns>
    public VersionProtocoloRelay ObtenerVersion()
    {
        return _sesionMovil?.ObtenerVersion()
            ?? new VersionProtocoloRelay(VersionProtocoloRelay.Actual, "1.0.0", ["espectro", "decodificaciones", "latido-ptt"], string.Empty);
    }

    /// <summary>Activa o desactiva el espectro de esta conexion y elige su tasa (los navegadores estan suscritos por defecto).</summary>
    /// <param name="peticion">Suscripcion pedida.</param>
    public async Task SuscribirEspectro(SuscripcionEspectro peticion)
    {
        await ComprobarDispositivoAsync();
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId) || peticion is null)
        {
            throw new HubException("No se pudo identificar al usuario.");
        }

        _suscripciones?.EstablecerEspectro(Context.ConnectionId, usuarioId, peticion);
    }

    /// <summary>Activa o desactiva las decodificaciones de esta conexion.</summary>
    /// <param name="activa">true para recibirlas.</param>
    public async Task SuscribirDecodificaciones(bool activa)
    {
        await ComprobarDispositivoAsync();
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            throw new HubException("No se pudo identificar al usuario.");
        }

        _suscripciones?.EstablecerDecodificaciones(Context.ConnectionId, usuarioId, activa);
    }

    /// <summary>
    /// Se ejecuta cuando el navegador del usuario se conecta al hub.
    /// Notifica al navegador si su servicio local esta conectado.
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        // M14: un navegador de otro origen no puede abrir el hub con la cookie del usuario.
        if (!ComprobadorOrigenHub.Permitido(Context.Features?.Get<Microsoft.AspNetCore.Http.Connections.Features.IHttpContextFeature>()?.HttpContext))
        {
            _logger.LogWarning("Conexion a HubRelayRig rechazada: origen no permitido.");
            Context.Abort();
            return;
        }

        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!string.IsNullOrWhiteSpace(usuarioId))
        {
            bool servicioConectado = _registro.EstaConectado(usuarioId);

            _logger.LogInformation(
                "Navegador conectado para usuario {UsuarioId}. Servicio local {Estado}. ConnectionId: {ConnectionId}",
                usuarioId,
                servicioConectado ? "conectado" : "desconectado",
                Context.ConnectionId);

            Guid? dispositivo = Dispositivo;
            if (dispositivo is not null)
            {
                await ComprobarDispositivoAsync();
                _conexionesMovil?.Registrar(dispositivo.Value, usuarioId, Context);
                _suscripciones?.SinSuscripciones(Context.ConnectionId, usuarioId);
            }
            else
            {
                _suscripciones?.SuscribirPorDefecto(Context.ConnectionId, usuarioId);
            }

            _presencia?.Conectar(usuarioId, Context.ConnectionId);
            await Clients.Caller.RecibirConexionServicio(servicioConectado);
        }

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Recibe un comando del navegador, valida que el usuario sea el propietario
    /// y lo reenvia al servicio local correspondiente.
    /// </summary>
    /// <param name="comando">Comando a enviar al rig.</param>
    /// <exception cref="HubException">Si el usuario no es el propietario del comando o el servicio no esta conectado.</exception>
    public async Task EnviarComando(ComandoRemotoRig comando)
    {
        await ComprobarDispositivoAsync();
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            throw new HubException("No se pudo identificar al usuario.");
        }

        if (_comandosSoloServidor.Contains(comando.Tipo))
        {
            _logger.LogWarning("Usuario {UsuarioId} intento enviar el comando reservado al servidor {Tipo}", usuarioId, comando.Tipo);
            throw new HubException("Comando no permitido.");
        }

        // Verificar que el comando pertenece al usuario autenticado
        if (!string.Equals(comando.UsuarioId, usuarioId, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Usuario {UsuarioId} intento enviar comando con UsuarioId {ComandoUsuarioId}",
                usuarioId,
                LimpiarParaLog(comando.UsuarioId));
            throw new HubException("No tienes permiso para enviar comandos a este rig.");
        }

        string? connectionIdServicio = _registro.ObtenerConnectionId(usuarioId);

        if (string.IsNullOrWhiteSpace(connectionIdServicio))
        {
            _logger.LogWarning(
                "Usuario {UsuarioId} intento enviar comando pero su servicio local no esta conectado",
                usuarioId);
            throw new HubException("Tu servicio local no esta conectado. Inicia RadioAficionado.Servicio en tu equipo.");
        }

        _logger.LogDebug(
            "Reenviando comando {TipoComando} (Id: {ComandoId}) de usuario {UsuarioId} al servicio local",
            comando.Tipo,
            comando.Id,
            usuarioId);

        ComandoRemotoRig saneado = SanearParaConexion(comando, usuarioId);
        SeguirPtt(saneado, usuarioId);

        await _hubTunel.Clients.Client(connectionIdServicio).EjecutarComandoRig(saneado);
    }

    /// <summary>
    /// Limpia un texto que viene del navegador antes de escribirlo en el log: sin caracteres de control (impide inyectar lineas falsas)
    /// y acortado (impide inundar el log).
    /// </summary>
    /// <param name="texto">Texto recibido del cliente.</param>
    /// <returns>Texto seguro para el log (maximo 64 caracteres).</returns>
    public static string LimpiarParaLog(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        string limpio = new(texto.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        limpio = limpio.Trim();
        return limpio.Length <= 64 ? limpio : limpio[..64];
    }

    /// <summary>
    /// Quita del payload las claves reservadas al servidor y pone la identidad del cliente (esta conexion del navegador), de modo que un
    /// navegador no puede hacerse pasar por otro cliente ni forzar la liberacion del PTT de otro.
    /// </summary>
    /// <param name="comando">Comando recibido del navegador.</param>
    /// <param name="usuarioId">Usuario autenticado.</param>
    /// <param name="connectionId">Conexion SignalR del navegador.</param>
    /// <returns>Comando saneado.</returns>
    public static ComandoRemotoRig Sanear(ComandoRemotoRig comando, string usuarioId, string connectionId)
    {
        return Sanear(comando, usuarioId, connectionId, PrefijoCliente);
    }

    /// <summary>Sanea el comando segun el origen: navegador (conexion) o movil (dispositivo).</summary>
    private ComandoRemotoRig SanearParaConexion(ComandoRemotoRig comando, string usuarioId)
    {
        Guid? dispositivo = Dispositivo;
        return dispositivo is null
            ? Sanear(comando, usuarioId, Context.ConnectionId, PrefijoCliente)
            : Sanear(comando, usuarioId, dispositivo.Value.ToString("N"), PrefijoClienteMovil);
    }

    /// <summary>
    /// Quita las claves reservadas y pone la identidad del cliente con el prefijo indicado (web: o movil:).
    /// </summary>
    /// <param name="comando">Comando recibido.</param>
    /// <param name="usuarioId">Usuario autenticado.</param>
    /// <param name="identidad">Conexion (navegador) o dispositivo (movil).</param>
    /// <param name="prefijo">Prefijo del cliente.</param>
    /// <returns>Comando saneado.</returns>
    public static ComandoRemotoRig Sanear(ComandoRemotoRig comando, string usuarioId, string identidad, string prefijo)
    {
        Dictionary<string, string> payload = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> par in comando.Payload ?? new Dictionary<string, string>())
        {
            if (!_clavesReservadas.Contains(par.Key, StringComparer.OrdinalIgnoreCase))
            {
                payload[par.Key] = par.Value;
            }
        }

        payload["clienteId"] = prefijo + identidad;
        // El actor y la estacion SOLO los fija el servidor (ver EnviarComandoEstacion): un cliente no puede hacerse pasar por otra persona.
        return comando with { Payload = payload, UsuarioId = usuarioId, ActorId = null, EstacionId = null };
    }

    /// <summary>
    /// Segunda barrera del limite de PTT: la web anota cuando un usuario pide o suelta el PTT y, si pasan 180 s, ordena soltarlo.
    /// </summary>
    private void SeguirPtt(ComandoRemotoRig comando, string usuarioId)
    {
        if (_timeoutPtt is null || comando.Tipo != TipoComandoRig.CambiarPtt)
        {
            return;
        }

        string clave = comando.Payload.ContainsKey("valor") ? "valor" : "Activar";
        if (!comando.Payload.TryGetValue(clave, out string? valor) || !bool.TryParse(valor, out bool activar))
        {
            return;
        }

        if (activar)
        {
            _timeoutPtt.RegistrarPttActivoSiNoExiste(usuarioId);
        }
        else
        {
            _timeoutPtt.RegistrarPttInactivo(usuarioId);
        }
    }

    /// <summary>
    /// Cuando el navegador se desconecta, avisa al servicio local para que suelte su PTT si lo mantenia.
    /// </summary>
    /// <param name="exception">Excepcion que causo la desconexion, null si fue normal.</param>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        _suscripciones?.Quitar(Context.ConnectionId);
        _conexionesMovil?.Quitar(Context.ConnectionId);
        if (!string.IsNullOrWhiteSpace(usuarioId))
        {
            _presencia?.Desconectar(usuarioId, Context.ConnectionId);
        }

        await AlDesconectarseMiembroAsync().ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(usuarioId))
        {
            string? connectionIdServicio = _registro.ObtenerConnectionId(usuarioId);
            if (!string.IsNullOrWhiteSpace(connectionIdServicio))
            {
                try
                {
                    ComandoRemotoRig aviso = ComandoRemotoRig.Crear(TipoComandoRig.ClienteDesconectado, usuarioId);
                    await _hubTunel.Clients.Client(connectionIdServicio)
                        .EjecutarComandoRig(SanearParaConexion(aviso, usuarioId));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "No se pudo avisar al servicio local de la desconexion del navegador del usuario {UsuarioId}", usuarioId);
                }
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Recibe señalizacion WebRTC del browser y la reenvia al servicio local.
    /// </summary>
    /// <param name="senalizacion">Mensaje de señalizacion WebRTC (SDP offer/answer o ICE candidate).</param>
    public async Task EnviarSenalizacion(SenalizacionWebRtc senalizacion)
    {
        await ComprobarDispositivoAsync();
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            throw new HubException("No se pudo identificar al usuario.");
        }

        string? connectionIdServicio = _registro.ObtenerConnectionId(usuarioId);
        if (string.IsNullOrWhiteSpace(connectionIdServicio))
        {
            throw new HubException("Tu servicio local no esta conectado.");
        }

        await _hubTunel.Clients.Client(connectionIdServicio).RecibirSenalizacion(senalizacion);
    }

    // ================================================================
    // Estacion compartida (PRP estacion-compartida-roles)
    // ================================================================

    private string? UsuarioActual => Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    /// <summary>
    /// Una persona entra a la estacion de un propietario: se comprueba su membresia activa y se la anade SOLO a los grupos de difusion que
    /// sus permisos permiten. Si no es miembro o la estacion no esta compartida, la respuesta es la misma (404 generico: no se revela si existe).
    /// </summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <returns>Rol, estado y permisos efectivos.</returns>
    public async Task<ResultadoUnirseEstacionDto> UnirseEstacion(string propietarioId)
    {
        await ComprobarDispositivoAsync();
        string? usuario = UsuarioActual;
        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(propietarioId) || propietarioId.Length > 64 || _servicioEstacion is null || _estaciones is null)
        {
            throw new HubException("No encontrado.");
        }

        AutorizacionEstacion? auth = await _servicioEstacion.AutorizarAsync(propietarioId, usuario);
        if (auth is null || auth.EsPropietario || !auth.EstacionDisponible)
        {
            throw new HubException("No encontrado.");
        }

        await QuitarGruposAsync(propietarioId);
        foreach ((PermisoEstacion permiso, GrupoEstacion grupo) in MapaGrupos)
        {
            if (auth.Puede(permiso))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, RegistroEstacionesConectadas.NombreGrupo(propietarioId, grupo));
            }
        }

        _estaciones.Registrar(Context.ConnectionId, propietarioId, usuario);
        await ReenviarComandoDeEstacionAsync(propietarioId, usuario, auth.EstacionId, TipoComandoRig.ObtenerEstadoEstacion, new Dictionary<string, string>(), null);
        return new ResultadoUnirseEstacionDto(auth.Rol.ToString(), auth.Estado.ToString(), auth.Permisos.Select(p => p.ToString()).OrderBy(p => p, StringComparer.Ordinal).ToList());
    }

    /// <summary>La persona sale de la estacion de un propietario.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <returns>Tarea.</returns>
    public async Task SalirEstacion(string propietarioId)
    {
        if (_estaciones?.Obtener(Context.ConnectionId) is { } c && c.PropietarioId == propietarioId)
        {
            await QuitarGruposAsync(propietarioId);
            _estaciones.Quitar(Context.ConnectionId);
            await AvisarDesconexionSiEraLaUltimaAsync(c);
        }
    }

    /// <summary>
    /// Una persona envia una orden a la estacion de otro propietario. La web comprueba la membresia activa y que el rol permita esa clase de
    /// orden, FIJA el actor con la sesion autenticada (no se acepta el del cliente) y reenvia; la estacion de casa decide en ultima instancia
    /// (politica firmada, turno, licencia y cuotas). La respuesta vuelve SOLO a esta conexion.
    /// </summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="comando">Comando (solo importan el tipo y los datos).</param>
    /// <returns>Tarea.</returns>
    public async Task EnviarComandoEstacion(string propietarioId, ComandoRemotoRig comando)
    {
        await ComprobarDispositivoAsync();
        string? usuario = UsuarioActual;
        if (string.IsNullOrWhiteSpace(usuario) || comando is null || _servicioEstacion is null || _estaciones is null || string.IsNullOrWhiteSpace(propietarioId) || propietarioId.Length > 64)
        {
            throw new HubException("No autorizado.");
        }

        if (!_estaciones.EsDe(Context.ConnectionId, propietarioId))
        {
            throw new HubException("No autorizado.");
        }

        AutorizacionEstacion? auth = await _servicioEstacion.AutorizarAsync(propietarioId, usuario);
        ClaseOrdenEstacion clase = MatrizPermisos.Clasificar(comando.Tipo);
        PermisoEstacion? permiso = MatrizPermisos.PermisoNecesario(clase);
        if (auth is null || auth.EsPropietario || !auth.EstacionDisponible || permiso is null || !auth.Permisos.Contains(permiso.Value) || _comandosSoloServidor.Contains(comando.Tipo))
        {
            _logger.LogWarning("Orden de estacion rechazada en la web: {Tipo} de {Usuario}", comando?.Tipo, LimpiarParaLog(usuario));
            throw new HubException("No autorizado.");
        }

        await ReenviarComandoDeEstacionAsync(propietarioId, usuario, auth.EstacionId, comando.Tipo, new Dictionary<string, string>(comando.Payload ?? new Dictionary<string, string>()), comando.Id);
    }

    /// <summary>Senalizacion WebRTC de una persona con permiso de escuchar audio hacia el gestor de pares de la estacion.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="senalizacion">Mensaje de senalizacion.</param>
    /// <returns>Tarea.</returns>
    public async Task EnviarSenalizacionEstacion(string propietarioId, SenalizacionWebRtc senalizacion)
    {
        await ComprobarDispositivoAsync();
        string? usuario = UsuarioActual;
        if (string.IsNullOrWhiteSpace(usuario) || senalizacion is null || _servicioEstacion is null || _estaciones is null || !_estaciones.EsDe(Context.ConnectionId, propietarioId))
        {
            throw new HubException("No autorizado.");
        }

        AutorizacionEstacion? auth = await _servicioEstacion.AutorizarAsync(propietarioId, usuario);
        if (auth is null || auth.EsPropietario || !auth.Puede(PermisoEstacion.EscucharAudio))
        {
            throw new HubException("No autorizado.");
        }

        string? servicio = _registro.ObtenerConnectionId(propietarioId);
        if (string.IsNullOrWhiteSpace(servicio))
        {
            throw new HubException("Estacion no disponible.");
        }

        await _hubTunel.Clients.Client(servicio).RecibirSenalizacionEstacion(new SenalizacionEstacionDto(usuario, Context.ConnectionId, senalizacion));
    }

    /// <summary>
    /// Corte general del propietario desde la web o el movil: libera el PTT y expulsa a todos los terceros en menos de 2 s, y bloquea las
    /// entradas hasta levantarlo. Solo el propietario de la estacion.
    /// </summary>
    /// <param name="activo">True para cortar, false para levantar el corte.</param>
    /// <returns>Tarea.</returns>
    public async Task CortarAcceso(bool activo)
    {
        await ComprobarDispositivoAsync();
        string? usuario = UsuarioActual;
        if (string.IsNullOrWhiteSpace(usuario) || _servicioEstacion is null)
        {
            throw new HubException("No autorizado.");
        }

        ResultadoEstacion r = await _servicioEstacion.CorteGeneralAsync(usuario, activo);
        if (!r.Exito)
        {
            throw new HubException("No autorizado.");
        }
    }

    private static readonly (PermisoEstacion Permiso, GrupoEstacion Grupo)[] MapaGrupos =
    [
        (PermisoEstacion.VerEstado, GrupoEstacion.Estado),
        (PermisoEstacion.VerEspectro, GrupoEstacion.Espectro),
        (PermisoEstacion.VerDecodificaciones, GrupoEstacion.Decodificaciones),
        (PermisoEstacion.EscucharAudio, GrupoEstacion.Audio)
    ];

    private async Task QuitarGruposAsync(string propietarioId)
    {
        foreach (GrupoEstacion grupo in Enum.GetValues<GrupoEstacion>())
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, RegistroEstacionesConectadas.NombreGrupo(propietarioId, grupo));
        }
    }

    private async Task ReenviarComandoDeEstacionAsync(string propietarioId, string actor, Guid estacionId, TipoComandoRig tipo, Dictionary<string, string> payload, Guid? id)
    {
        string? servicio = _registro.ObtenerConnectionId(propietarioId);
        if (string.IsNullOrWhiteSpace(servicio))
        {
            throw new HubException("Estacion no disponible.");
        }

        foreach (string reservada in _clavesReservadas)
        {
            payload.Remove(reservada);
        }

        payload["clienteId"] = PrefijoCliente + actor;
        ComandoRemotoRig saneado = new(id ?? Guid.NewGuid(), tipo, propietarioId, payload, DateTime.UtcNow) { ActorId = actor, EstacionId = estacionId };
        _estaciones?.RegistrarComando(saneado.Id, Context.ConnectionId, DateTimeOffset.UtcNow);
        await _hubTunel.Clients.Client(servicio).EjecutarComandoRig(saneado);
    }

    private async Task AlDesconectarseMiembroAsync()
    {
        ConexionMiembro? c = _estaciones?.Quitar(Context.ConnectionId);
        if (c is not null)
        {
            await AvisarDesconexionSiEraLaUltimaAsync(c);
        }
    }

    private async Task AvisarDesconexionSiEraLaUltimaAsync(ConexionMiembro c)
    {
        if (_estaciones is null || _estaciones.ConexionesDe(c.PropietarioId, c.UsuarioId).Count > 0)
        {
            return;
        }

        string? servicio = _registro.ObtenerConnectionId(c.PropietarioId);
        if (string.IsNullOrWhiteSpace(servicio))
        {
            return;
        }

        try
        {
            ComandoRemotoRig aviso = new(Guid.NewGuid(), TipoComandoRig.ClienteDesconectado, c.PropietarioId, new Dictionary<string, string> { ["clienteId"] = PrefijoCliente + c.UsuarioId }, DateTime.UtcNow) { ActorId = c.UsuarioId };
            _estaciones.RegistrarComando(aviso.Id, RegistroEstacionesConectadas.SinDestino, DateTimeOffset.UtcNow);
            await _hubTunel.Clients.Client(servicio).EjecutarComandoRig(aviso);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _logger.LogWarning(ex, "No se pudo avisar a la estacion de la salida de un miembro");
        }
    }
}

/// <summary>Resultado de entrar a una estacion compartida.</summary>
/// <param name="Rol">Rol de la persona.</param>
/// <param name="Estado">Estado del miembro (pendiente, activo...).</param>
/// <param name="Permisos">Permisos efectivos.</param>
public sealed record ResultadoUnirseEstacionDto(string Rol, string Estado, IReadOnlyList<string> Permisos);
