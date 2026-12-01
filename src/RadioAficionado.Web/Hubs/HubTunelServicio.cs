using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Hubs;

/// <summary>
/// Hub de SignalR por el que se conecta el servicio local (RadioAficionado.Servicio).
/// Autenticado con clave de API. Recibe estado del rig y respuestas de comandos
/// desde el servicio y los reenvia al navegador del usuario via HubRelayRig.
/// </summary>
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.NombreEsquema)]
public class HubTunelServicio(
    RegistroServiciosConectados _registro,
    IHubContext<HubRelayRig, IClienteHubRelay> _hubRelay,
    ILogger<HubTunelServicio> _logger,
    ControladorTimeoutPtt? _timeoutPtt = null,
    RegistroSuscripciones? _suscripciones = null,
    RegistroInvitadosSdr? _invitadosSdr = null,
    IHubContext<HubRelaySdr, IClienteHubRelaySdr>? _hubSdr = null,
    RegistroEstacionesConectadas? _estaciones = null,
    ServicioEstacionCompartida? _servicioEstacion = null,
    ServicioRegistroActividad? _registroActividad = null,
    CacheEstadoEstacion? _cacheEstado = null,
    ServicioBuzonEmergenciasMovil? _buzonEmergencias = null) : Hub<IClienteHubTunel>
{
    /// <summary>
    /// Ultimo envio de linea de espectro por usuario (en ticks) para throttle a 10fps.
    /// El hub se instancia por invocacion, por lo que el estado de throttle debe ser
    /// estatico y, ademas, separado por usuario para no mezclar los flujos de distintos clientes.
    /// </summary>
    private static readonly ConcurrentDictionary<string, long> _ultimoEnvioEspectroPorUsuario = new();

    /// <summary>
    /// Se ejecuta cuando el servicio local se conecta al hub.
    /// Registra la conexion en el registro de servicios y notifica al navegador.
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            _logger.LogWarning("Conexion al hub de tunel sin UsuarioId valido. ConnectionId: {ConnectionId}", Context.ConnectionId);
            Context.Abort();
            return;
        }

        _registro.Registrar(usuarioId, Context.ConnectionId);

        _logger.LogInformation(
            "Servicio local conectado para usuario {UsuarioId}. ConnectionId: {ConnectionId}",
            usuarioId,
            Context.ConnectionId);

        // El servicio local solo acepta comandos de su propietario: se le comunica quien es.
        await Clients.Caller.RecibirPropietario(usuarioId);

        // Estacion compartida: la estacion de casa recupera su politica al conectarse (si las tablas no existen aun, no se rompe la conexion).
        await SincronizarPoliticaAlConectarAsync(usuarioId);

        // Buzon de emergencias del movil (ADR-043): se reenvian los mensajes que esperaban a que la estacion de casa se conectara.
        await EntregarBuzonEmergenciasAlConectarAsync(usuarioId);

        // Notificar al navegador del usuario que su servicio se conecto
        await _hubRelay.Clients.User(usuarioId).RecibirConexionServicio(true);

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Se ejecuta cuando el servicio local se desconecta del hub.
    /// Elimina el registro y notifica al navegador.
    /// </summary>
    /// <param name="exception">Excepcion que causo la desconexion, null si fue normal.</param>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!string.IsNullOrWhiteSpace(usuarioId))
        {
            _registro.Eliminar(usuarioId);
            _ultimoEnvioEspectroPorUsuario.TryRemove(usuarioId, out _);
            _ultimoEnvioEspectroPorUsuario.TryRemove(usuarioId + ":bajo", out _);

            // Sin servicio local no hay PTT que vigilar (el servicio suelta el PTT remoto al perder el tunel).
            _timeoutPtt?.RegistrarPttInactivo(usuarioId);

            _logger.LogInformation(
                "Servicio local desconectado para usuario {UsuarioId}. ConnectionId: {ConnectionId}",
                usuarioId,
                Context.ConnectionId);

            // Notificar al navegador del usuario que su servicio se desconecto
            await _hubRelay.Clients.User(usuarioId).RecibirConexionServicio(false);
        }

        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Recibe el estado actual del rig desde el servicio local y lo reenvia al navegador.
    /// </summary>
    /// <param name="estado">Estado actual del rig.</param>
    public async Task ReportarEstadoRig(EstadoRigRemotoDto estado)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        // Segunda barrera del limite de PTT: la web sigue el estado real de transmision que informa el servicio local.
        if (estado.Transmitiendo)
        {
            _timeoutPtt?.RegistrarPttActivoSiNoExiste(usuarioId);
        }
        else
        {
            _timeoutPtt?.RegistrarPttInactivo(usuarioId);
        }

        await _hubRelay.Clients.User(usuarioId).RecibirEstadoRig(estado);

        // Miembros de la estacion compartida con permiso de ver el estado (grupo de estacion, no Clients.User).
        if (_estaciones is not null)
        {
            await _hubRelay.Clients.Group(RegistroEstacionesConectadas.NombreGrupo(usuarioId, GrupoEstacion.Estado)).RecibirEstadoRig(estado);
        }
    }

    /// <summary>
    /// Recibe el estado del seguimiento de satelites del servicio local y lo reenvia al navegador del propietario (solo lectura).
    /// </summary>
    /// <param name="estado">Estado del seguimiento (azimut, elevacion y estado).</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarEstadoSeguimiento(EstadoSeguimientoRemotoDto estado)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId) || estado is null)
        {
            return;
        }

        await _hubRelay.Clients.User(usuarioId).RecibirEstadoSeguimiento(estado);
    }

    /// <summary>
    /// Recibe la respuesta de un comando desde el servicio local y la reenvia al navegador.
    /// </summary>
    /// <param name="respuesta">Respuesta del comando ejecutado.</param>
    public async Task ReportarRespuesta(RespuestaRemotoRig respuesta)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        // Estacion compartida: la respuesta de la orden de un tercero (o de una orden interna de la web) NO se entrega al propietario.
        if (_estaciones is not null && _estaciones.TomarComando(respuesta.ComandoId, out string destino))
        {
            if (!string.IsNullOrEmpty(destino) && _estaciones.EsDe(destino, usuarioId))
            {
                await _hubRelay.Clients.Client(destino).RecibirRespuestaComando(respuesta);
            }

            return;
        }

        await _hubRelay.Clients.User(usuarioId).RecibirRespuestaComando(respuesta);
    }

    /// <summary>
    /// Recibe una linea de espectro (waterfall) desde el servicio local y la reenvia al browser.
    /// Aplica throttle a 10fps (100ms) para no saturar el relay.
    /// </summary>
    /// <param name="linea">Linea de espectro comprimida.</param>
    public async Task ReportarLineaEspectro(LineaEspectroRemotaDto linea)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId)) { return; }

        if (_estaciones is not null && Pasa(usuarioId + ":estacion", 5, Stopwatch.GetTimestamp()))
        {
            await _hubRelay.Clients.Group(RegistroEstacionesConectadas.NombreGrupo(usuarioId, GrupoEstacion.Espectro)).RecibirLineaEspectro(linea);
        }

        if (_suscripciones is not null)
        {
            await ReenviarEspectroSuscritoAsync(usuarioId, linea);
            return;
        }

        // Throttle a 10fps por usuario
        long ahora = Stopwatch.GetTimestamp();
        long ultimo = _ultimoEnvioEspectroPorUsuario.GetValueOrDefault(usuarioId, 0);
        long intervaloMinimo = Stopwatch.Frequency / 10;

        if (ahora - ultimo < intervaloMinimo) { return; }

        _ultimoEnvioEspectroPorUsuario[usuarioId] = ahora;
        await _hubRelay.Clients.User(usuarioId).RecibirLineaEspectro(linea);
    }

    /// <summary>
    /// Reparte el espectro solo a las conexiones suscritas: navegadores (por defecto, 10 lineas/s) y moviles segun su nivel
    /// (bajo consumo: 2 lineas/s y resolucion reducida).
    /// </summary>
    private async Task ReenviarEspectroSuscritoAsync(string usuarioId, LineaEspectroRemotaDto linea)
    {
        long ahora = Stopwatch.GetTimestamp();

        IReadOnlyList<string> normales = _suscripciones!.ConexionesEspectro(usuarioId, bajoConsumo: false);
        if (normales.Count > 0 && Pasa(usuarioId, 10, ahora))
        {
            await _hubRelay.Clients.Clients(normales).RecibirLineaEspectro(linea);
        }

        IReadOnlyList<string> bajas = _suscripciones.ConexionesEspectro(usuarioId, bajoConsumo: true);
        if (bajas.Count > 0 && Pasa(usuarioId + ":bajo", 2, ahora))
        {
            await _hubRelay.Clients.Clients(bajas).RecibirLineaEspectro(ReductorEspectro.Reducir(linea));
        }
    }

    private static bool Pasa(string clave, int porSegundo, long ahora)
    {
        long ultimo = _ultimoEnvioEspectroPorUsuario.GetValueOrDefault(clave, 0);
        if (ahora - ultimo < Stopwatch.Frequency / porSegundo)
        {
            return false;
        }

        _ultimoEnvioEspectroPorUsuario[clave] = ahora;
        return true;
    }

    /// <summary>
    /// Recibe un mensaje decodificado desde el servicio local y lo reenvia al browser.
    /// </summary>
    /// <param name="mensaje">Mensaje decodificado.</param>
    public async Task ReportarMensajeDecodificado(MensajeDecodificadoRemotoDto mensaje)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId)) { return; }

        if (_estaciones is not null)
        {
            await _hubRelay.Clients.Group(RegistroEstacionesConectadas.NombreGrupo(usuarioId, GrupoEstacion.Decodificaciones)).RecibirMensajeDecodificado(mensaje);
        }

        if (_suscripciones is not null)
        {
            IReadOnlyList<string> suscritos = _suscripciones.ConexionesDecodificaciones(usuarioId);
            if (suscritos.Count > 0)
            {
                await _hubRelay.Clients.Clients(suscritos).RecibirMensajeDecodificado(mensaje);
            }

            return;
        }

        await _hubRelay.Clients.User(usuarioId).RecibirMensajeDecodificado(mensaje);
    }

    /// <summary>
    /// Recibe un spot del DX Cluster del servicio local y lo reenvia solo al propietario (relay de solo lectura).
    /// </summary>
    /// <param name="spot">Spot del cluster.</param>
    public async Task ReportarSpotDx(SpotDxRemotoDto spot)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId) || spot is null) { return; }

        if (spot.Dx is not { Length: > 0 and <= 20 } || spot.Spotteador is not { Length: <= 20 }
            || (spot.Comentario?.Length ?? 0) > 120 || spot.FrecuenciaHz is < 1 or > 1_000_000_000_000)
        {
            return;
        }

        await _hubRelay.Clients.User(usuarioId).RecibirSpotDx(spot);
    }

    /// <summary>
    /// Recibe señalizacion WebRTC desde el servicio local y la reenvia al browser.
    /// </summary>
    /// <param name="senalizacion">Mensaje de señalizacion WebRTC.</param>
    public async Task ReportarSenalizacion(SenalizacionWebRtc senalizacion)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(usuarioId)) { return; }

        await _hubRelay.Clients.User(usuarioId).RecibirSenalizacion(senalizacion);
    }

    /// <summary>
    /// El Servicio de casa entrega a un invitado de SDR el resultado de su union o de su comando. Solo se admite para conexiones
    /// de invitados que escuchan a ESTE propietario.
    /// </summary>
    /// <param name="resultado">Resultado.</param>
    public async Task ReportarResultadoSdr(ResultadoSdrDto resultado)
    {
        if (!EsInvitadoPropio(resultado.IdConexion) || _hubSdr is null) { return; }
        await _hubSdr.Clients.Client(resultado.IdConexion).Resultado(resultado);
    }

    /// <summary>El Servicio de casa entrega una linea de espectro filtrada a un invitado de SDR.</summary>
    /// <param name="linea">Linea.</param>
    public async Task ReportarEspectroSdr(EspectroSdrDto linea)
    {
        if (!EsInvitadoPropio(linea.IdConexion) || _hubSdr is null) { return; }
        await _hubSdr.Clients.Client(linea.IdConexion).Espectro(linea);
    }

    /// <summary>El Servicio de casa entrega audio a un invitado de SDR (respaldo por el relay).</summary>
    /// <param name="audio">Audio.</param>
    public async Task ReportarAudioSdr(AudioSdrDto audio)
    {
        if (!EsInvitadoPropio(audio.IdConexion) || _hubSdr is null) { return; }
        await _hubSdr.Clients.Client(audio.IdConexion).Audio(audio);
    }

    /// <summary>El Servicio de casa avisa de que cerro la sesion de un invitado de SDR.</summary>
    /// <param name="cierre">Cierre.</param>
    public async Task ReportarSesionCerradaSdr(SesionCerradaSdrDto cierre)
    {
        if (!EsInvitadoPropio(cierre.IdConexion) || _hubSdr is null) { return; }
        await _hubSdr.Clients.Client(cierre.IdConexion).SesionCerrada(cierre);
    }

    // ================================================================
    // Estacion compartida (PRP estacion-compartida-roles)
    // ================================================================

    private async Task SincronizarPoliticaAlConectarAsync(string usuarioId)
    {
        if (_servicioEstacion is null)
        {
            return;
        }

        try
        {
            await _servicioEstacion.SincronizarPoliticaAsync(usuarioId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo entregar la politica de la estacion compartida al conectarse el servicio local");
        }
    }

    /// <summary>
    /// La estacion de casa entrega por lotes los eventos de actividad (turnos, transmisiones, ordenes, cortes...) para el registro encadenado
    /// de ESTA estacion. Solo se anotan en el registro del propietario cuyo tunel envia.
    /// </summary>
    /// <param name="lote">Eventos (como mucho 500 por lote).</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarEventosEstacion(LoteEventosEstacionDto lote)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || lote?.Eventos is null || lote.Eventos.Count == 0 || lote.Eventos.Count > 500 || _servicioEstacion is null || _registroActividad is null)
        {
            return;
        }

        Guid? estacion = await _servicioEstacion.ObtenerEstacionIdAsync(propietario);
        if (estacion is null)
        {
            return;
        }

        foreach (EventoEstacionDto e in lote.Eventos)
        {
            if (!Enum.TryParse(e.Tipo, out TipoEventoEstacion tipo) || !Enum.IsDefined(tipo) || (e.UsuarioId is { Length: > 64 }))
            {
                continue;
            }

            await _registroActividad.AnotarAsync(estacion.Value, new EventoActividad(tipo, e.UsuarioId, e.Fecha, e.Banda, e.Modo, e.FrecuenciaHz, e.PotenciaW, e.DuracionS, e.Detalle));
        }
    }

    /// <summary>Aviso de la estacion para una persona (turno, cuota, proteccion...): solo llega a las conexiones de esa persona en ESTA estacion.</summary>
    /// <param name="aviso">Aviso.</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarAvisoEstacion(AvisoEstacionDto aviso)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || aviso is null || string.IsNullOrWhiteSpace(aviso.ActorId))
        {
            return;
        }

        if (string.Equals(aviso.ActorId, propietario, StringComparison.Ordinal))
        {
            await _hubRelay.Clients.User(propietario).RecibirAvisoEstacion(aviso);
            return;
        }

        IReadOnlyList<string> conexiones = _estaciones?.ConexionesDe(propietario, aviso.ActorId) ?? [];
        if (conexiones.Count > 0)
        {
            await _hubRelay.Clients.Clients(conexiones).RecibirAvisoEstacion(aviso);
        }
    }

    /// <summary>Estado del turno de la estacion: al propietario y a los miembros con permiso de ver el estado.</summary>
    /// <param name="estado">Estado.</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarEstadoEstacion(EstadoEstacionDto estado)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || estado is null)
        {
            return;
        }

        // La API REST del movil contesta con el ultimo estado comunicado por la estacion.
        _cacheEstado?.Guardar(propietario, estado);
        await _hubRelay.Clients.User(propietario).RecibirEstadoEstacion(estado);
        if (_estaciones is not null)
        {
            await _hubRelay.Clients.Group(RegistroEstacionesConectadas.NombreGrupo(propietario, GrupoEstacion.Estado)).RecibirEstadoEstacion(estado);
        }
    }

    /// <summary>
    /// El propietario aprobo a una persona en el PC de casa. Este metodo solo lo alcanza la estacion autenticada con la clave de API del
    /// propietario: la web y el movil no tienen ninguna orden de aprobar (en modo estricto la aprobacion es solo local).
    /// </summary>
    /// <param name="usuarioId">Persona aprobada.</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarAprobacionLocal(string usuarioId)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || string.IsNullOrWhiteSpace(usuarioId) || usuarioId.Length > 64 || _servicioEstacion is null)
        {
            return;
        }

        await _servicioEstacion.AprobarMiembroLocalAsync(propietario, usuarioId);
    }

    /// <summary>El propietario corto o levanto el corte en el PC de casa (sin internet): se sincroniza al recuperar la conexion.</summary>
    /// <param name="activo">True si hay corte.</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarCorteLocal(bool activo)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || _servicioEstacion is null)
        {
            return;
        }

        await _servicioEstacion.CorteGeneralAsync(propietario, activo, origenLocal: true);
    }

    /// <summary>Senalizacion WebRTC del gestor de pares de casa hacia la conexion de una persona de ESTA estacion.</summary>
    /// <param name="senalizacion">Senalizacion con actor y conexion.</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarSenalizacionEstacion(SenalizacionEstacionDto senalizacion)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || senalizacion is null || _estaciones is null || !_estaciones.EsDe(senalizacion.ConexionId, propietario))
        {
            return;
        }

        await _hubRelay.Clients.Client(senalizacion.ConexionId).RecibirSenalizacionEstacion(senalizacion);
    }

    // ================================================================
    // Buzon de emergencias del movil (ADR-043)
    // ================================================================

    private async Task EntregarBuzonEmergenciasAlConectarAsync(string usuarioId)
    {
        if (_buzonEmergencias is null)
        {
            return;
        }

        try
        {
            await _buzonEmergencias.EntregarPendientesAsync(usuarioId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin la tabla del buzon (migracion no aplicada) o con la BD caida: la conexion del tunel NO se rompe.
            _logger.LogWarning(ex, "No se pudo reenviar el buzon de emergencias al conectarse la estacion de casa");
        }
    }

    /// <summary>
    /// La estacion de casa acusa un mensaje de emergencia del buzon: lo tiene en su cola (entregado) o lo rechazo (descartado). Solo se aplica a
    /// mensajes del propietario cuya clave de API abrio este tunel.
    /// </summary>
    /// <param name="acuse">Acuse.</param>
    /// <returns>Tarea.</returns>
    public async Task ReportarEmergenciaMovilRecibida(AcuseEmergenciaMovilDto acuse)
    {
        string? propietario = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(propietario) || acuse is null || _buzonEmergencias is null)
        {
            return;
        }

        try
        {
            await _buzonEmergencias.RegistrarAcuseAsync(propietario, acuse);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo registrar el acuse de un mensaje de emergencia del buzon");
        }
    }

    private bool EsInvitadoPropio(string idConexion)
    {
        string? usuarioId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return !string.IsNullOrWhiteSpace(usuarioId) && _invitadosSdr is not null && _invitadosSdr.EsDe(idConexion, usuarioId);
    }
}
