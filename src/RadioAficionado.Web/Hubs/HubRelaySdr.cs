using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Hubs;

/// <summary>Metodos que la web invoca en el navegador del invitado.</summary>
public interface IClienteHubRelaySdr
{
    /// <summary>Resultado de la union o de un comando.</summary>
    /// <param name="resultado">Resultado.</param>
    Task Resultado(ResultadoSdrDto resultado);

    /// <summary>Linea de espectro filtrada a las bandas del invitado.</summary>
    /// <param name="linea">Linea.</param>
    Task Espectro(EspectroSdrDto linea);

    /// <summary>Audio de su receptor virtual (respaldo por el relay).</summary>
    /// <param name="audio">Audio.</param>
    Task Audio(AudioSdrDto audio);

    /// <summary>La sesion se cerro (revocada, caducada, expulsada, cuota o estacion no disponible).</summary>
    /// <param name="cierre">Motivo.</param>
    Task SesionCerrada(SesionCerradaSdrDto cierre);
}

/// <summary>
/// Quien esta conectado como invitado de SDR: conexion del navegador, propietario al que escucha y contador de comandos. Solo vive en la
/// memoria de la web (la autoridad es el Servicio de casa); no guarda tokens.
/// </summary>
public sealed class RegistroInvitadosSdr
{
    private sealed class Entrada(string propietario)
    {
        public string Propietario { get; } = propietario;

        public Queue<long> Comandos { get; } = new();
    }

    private readonly ConcurrentDictionary<string, Entrada> _conexiones = new();

    /// <summary>Anota que una conexion escucha a un propietario.</summary>
    /// <param name="idConexion">Conexion del navegador.</param>
    /// <param name="propietarioId">Propietario.</param>
    public void Registrar(string idConexion, string propietarioId) => _conexiones[idConexion] = new Entrada(propietarioId);

    /// <summary>Quita una conexion.</summary>
    /// <param name="idConexion">Conexion.</param>
    /// <returns>Propietario al que escuchaba, o null.</returns>
    public string? Quitar(string idConexion) => _conexiones.TryRemove(idConexion, out Entrada? e) ? e.Propietario : null;

    /// <summary>Propietario de una conexion (null si no esta unida).</summary>
    /// <param name="idConexion">Conexion.</param>
    /// <returns>Propietario.</returns>
    public string? PropietarioDe(string idConexion) => _conexiones.TryGetValue(idConexion, out Entrada? e) ? e.Propietario : null;

    /// <summary>True si la conexion escucha a ese propietario (el Servicio solo puede dirigirse a sus propios invitados).</summary>
    /// <param name="idConexion">Conexion.</param>
    /// <param name="propietarioId">Propietario.</param>
    /// <returns>True si coincide.</returns>
    public bool EsDe(string idConexion, string propietarioId) => PropietarioDe(idConexion) == propietarioId;

    /// <summary>Cuenta un comando y dice si cabe en el limite por segundo.</summary>
    /// <param name="idConexion">Conexion.</param>
    /// <param name="maximoPorSegundo">Limite.</param>
    /// <param name="ahoraTicks">Instante en ticks de <see cref="Stopwatch"/>.</param>
    /// <returns>True si se admite; false si hay que limitar.</returns>
    public bool AdmitirComando(string idConexion, int maximoPorSegundo, long ahoraTicks)
    {
        if (!_conexiones.TryGetValue(idConexion, out Entrada? e))
        {
            return false;
        }

        lock (e.Comandos)
        {
            while (e.Comandos.Count > 0 && ahoraTicks - e.Comandos.Peek() >= Stopwatch.Frequency)
            {
                e.Comandos.Dequeue();
            }

            if (e.Comandos.Count >= maximoPorSegundo)
            {
                return false;
            }

            e.Comandos.Enqueue(ahoraTicks);
            return true;
        }
    }
}

/// <summary>
/// Hub por el que un invitado con sesion de Identity escucha el receptor SDR compartido de otro usuario. La web SOLO enruta (ADR-007):
/// no demodula, no valida tokens (los firma y valida el Servicio de casa) y no toca hardware. Comprueba origen, longitudes y el limite de
/// 20 comandos por segundo antes de reenviar nada al Servicio.
/// </summary>
[Authorize]
public class HubRelaySdr(
    RegistroInvitadosSdr _invitados,
    RegistroServiciosConectados _registro,
    IHubContext<HubTunelServicio, IClienteHubTunel> _hubTunel,
    ILogger<HubRelaySdr> _logger) : Hub<IClienteHubRelaySdr>
{
    /// <summary>Comandos por segundo que se admiten por invitado antes de limitar.</summary>
    public const int ComandosPorSegundo = 20;

    /// <summary>Longitud maxima admitida del token.</summary>
    public const int LongitudMaximaToken = 4096;

    /// <summary>Longitud maxima de un comando.</summary>
    public const int LongitudMaximaComando = 40;

    /// <inheritdoc />
    public override Task OnConnectedAsync()
    {
        HttpContext? http = Context.GetHttpContext();
        string? origen = http?.Request.Headers.Origin.ToString();
        if (http is not null && !string.IsNullOrEmpty(origen)
            && (!Uri.TryCreate(origen, UriKind.Absolute, out Uri? uri) || !string.Equals(uri.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase)))
        {
            _logger.LogWarning("Conexion a HubRelaySdr rechazada: origen no permitido.");
            Context.Abort();
            return Task.CompletedTask;
        }

        return base.OnConnectedAsync();
    }

    /// <summary>El invitado presenta su invitacion para escuchar la estacion de un propietario.</summary>
    /// <param name="propietarioId">Identificador del propietario de la estacion.</param>
    /// <param name="token">Token de la invitacion.</param>
    /// <param name="bajaTasa">True para el modo de baja tasa de datos.</param>
    public async Task Unirse(string propietarioId, string token, bool bajaTasa = false)
    {
        if (string.IsNullOrWhiteSpace(propietarioId) || string.IsNullOrWhiteSpace(token) || token.Length > LongitudMaximaToken)
        {
            await Clients.Caller.Resultado(new ResultadoSdrDto(Context.ConnectionId, null, 400, "Datos de union no validos.", null));
            return;
        }

        string? destino = _registro.ObtenerConnectionId(propietarioId);
        if (destino is null)
        {
            await Clients.Caller.Resultado(new ResultadoSdrDto(Context.ConnectionId, null, 503, "Estacion no disponible.", null));
            return;
        }

        // Una conexion escucha a un solo propietario: si ya estaba con otro, se avisa a su estacion de que sale (auditoria M5).
        string? anterior = _invitados.PropietarioDe(Context.ConnectionId);
        if (anterior is not null && !string.Equals(anterior, propietarioId, StringComparison.Ordinal))
        {
            await AvisarSalidaAsync();
        }

        _invitados.Registrar(Context.ConnectionId, propietarioId);
        await _hubTunel.Clients.Client(destino).UnirseSdr(new UnirseSdrDto(Context.ConnectionId, token, bajaTasa));
    }

    /// <summary>Un comando del invitado sobre su receptor virtual (lo valida el Servicio de casa).</summary>
    /// <param name="idSesion">Sesion asignada al unirse.</param>
    /// <param name="comando">Comando.</param>
    /// <param name="numero">Valor numerico.</param>
    /// <param name="texto">Valor de texto.</param>
    /// <param name="activo">Valor booleano.</param>
    public async Task EnviarComando(string idSesion, string comando, double? numero = null, string? texto = null, bool? activo = null)
    {
        string? propietario = _invitados.PropietarioDe(Context.ConnectionId);
        if (propietario is null)
        {
            await Clients.Caller.Resultado(new ResultadoSdrDto(Context.ConnectionId, null, 401, "No autorizado.", null));
            return;
        }

        if (string.IsNullOrWhiteSpace(comando) || comando.Length > LongitudMaximaComando || string.IsNullOrWhiteSpace(idSesion) || idSesion.Length > 64 || (texto?.Length ?? 0) > 64)
        {
            await Clients.Caller.Resultado(new ResultadoSdrDto(Context.ConnectionId, idSesion, 400, "Comando no valido.", null));
            return;
        }

        if (!_invitados.AdmitirComando(Context.ConnectionId, ComandosPorSegundo, Stopwatch.GetTimestamp()))
        {
            _logger.LogWarning("Invitado de SDR limitado: mas de {Limite} comandos por segundo.", ComandosPorSegundo);
            await Clients.Caller.Resultado(new ResultadoSdrDto(Context.ConnectionId, idSesion, 429, "Demasiados comandos.", null));
            return;
        }

        string? destino = _registro.ObtenerConnectionId(propietario);
        if (destino is null)
        {
            await Clients.Caller.Resultado(new ResultadoSdrDto(Context.ConnectionId, idSesion, 503, "Estacion no disponible.", null));
            return;
        }

        await _hubTunel.Clients.Client(destino).ComandoSdr(new ComandoSdrDto(Context.ConnectionId, idSesion, comando, numero, texto, activo));
    }

    /// <summary>El invitado deja la estacion.</summary>
    public async Task Salir()
    {
        await AvisarSalidaAsync();
    }

    /// <inheritdoc />
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await AvisarSalidaAsync();
        await base.OnDisconnectedAsync(exception);
    }

    private async Task AvisarSalidaAsync()
    {
        string? propietario = _invitados.Quitar(Context.ConnectionId);
        string? destino = propietario is null ? null : _registro.ObtenerConnectionId(propietario);
        if (destino is not null)
        {
            await _hubTunel.Clients.Client(destino).SalirSdr(Context.ConnectionId);
        }
    }
}
