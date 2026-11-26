using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Hubs;

namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Singleton que monitorea el estado del PTT por usuario.
/// Si un PTT lleva mas de 180 segundos activo, envia automaticamente
/// un comando CambiarPtt(false) al servicio local para proteger el equipo.
/// </summary>
public sealed class ControladorTimeoutPtt : IDisposable
{
    private readonly ConcurrentDictionary<string, DateTime> _pttActivos = new();
    private readonly IHubContext<HubTunelServicio, IClienteHubTunel> _hubTunel;
    private readonly RegistroServiciosConectados _registro;
    private readonly ILogger<ControladorTimeoutPtt> _logger;
    private readonly Timer _timerVerificacion;
    private readonly TimeProvider _reloj;
    private readonly int _timeoutSegundos;
    private bool _disposed;

    private const int TimeoutPttSegundos = 180;
    private const int IntervaloVerificacionSegundos = 5;

    /// <summary>
    /// Crea una nueva instancia del controlador de timeout de PTT.
    /// </summary>
    /// <param name="hubTunel">Contexto del hub de tunel (singleton) para enviar comandos al servicio local.</param>
    /// <param name="registro">Registro de servicios conectados (singleton) para resolver connection IDs.</param>
    /// <param name="logger">Logger para registrar eventos del controlador.</param>
    /// <param name="reloj">Reloj (por defecto el del sistema; las pruebas usan uno controlable).</param>
    /// <param name="timeoutSegundos">Limite de PTT en segundos (180 por defecto).</param>
    public ControladorTimeoutPtt(
        IHubContext<HubTunelServicio, IClienteHubTunel> hubTunel,
        RegistroServiciosConectados registro,
        ILogger<ControladorTimeoutPtt> logger,
        TimeProvider? reloj = null,
        int? timeoutSegundos = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _timeoutSegundos = timeoutSegundos ?? TimeoutPttSegundos;
        _hubTunel = hubTunel ?? throw new ArgumentNullException(nameof(hubTunel));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _timerVerificacion = new Timer(
            VerificarTimeoutsCallback,
            null,
            TimeSpan.FromSeconds(IntervaloVerificacionSegundos),
            TimeSpan.FromSeconds(IntervaloVerificacionSegundos));
    }

    /// <summary>
    /// Registra que un usuario ha activado el PTT.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    public void RegistrarPttActivo(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        _pttActivos[usuarioId] = _reloj.GetUtcNow().UtcDateTime;
        _logger.LogDebug("PTT activo registrado para usuario {UsuarioId}", usuarioId);
    }

    /// <summary>
    /// Registra que un usuario esta transmitiendo SIN reiniciar el contador si ya estaba registrado (lo usa el informe de estado
    /// del servicio local, para que el limite tambien cubra el PTT que no se pidio desde la web).
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    public void RegistrarPttActivoSiNoExiste(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        _pttActivos.TryAdd(usuarioId, _reloj.GetUtcNow().UtcDateTime);
    }

    /// <summary>
    /// Registra que un usuario ha desactivado el PTT.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    public void RegistrarPttInactivo(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        if (_pttActivos.TryRemove(usuarioId, out _))
        {
            _logger.LogDebug("PTT inactivo registrado para usuario {UsuarioId}", usuarioId);
        }
    }

    /// <summary>
    /// Verifica si hay PTTs que han excedido el timeout maximo y los desactiva.
    /// </summary>
    /// <remarks>Es la SEGUNDA barrera: la primera es el coordinador de PTT del servicio local, que tambien libera si cae el tunel.</remarks>
    public void VerificarTimeouts()
    {
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        List<string> usuariosExcedidos = new();

        foreach (KeyValuePair<string, DateTime> entrada in _pttActivos)
        {
            double segundosActivo = (ahora - entrada.Value).TotalSeconds;
            if (segundosActivo >= _timeoutSegundos)
            {
                usuariosExcedidos.Add(entrada.Key);
            }
        }

        foreach (string usuarioId in usuariosExcedidos)
        {
            if (_pttActivos.TryRemove(usuarioId, out DateTime inicio))
            {
                double duracion = (ahora - inicio).TotalSeconds;
                _logger.LogWarning(
                    "PTT timeout para usuario {UsuarioId}: activo durante {Duracion:F1} segundos. " +
                    "Enviando comando para desactivar PTT.",
                    usuarioId,
                    duracion);

                _ = EnviarDesactivarPttAsync(usuarioId);
            }
        }
    }

    /// <summary>
    /// Obtiene la cantidad de PTTs activos actualmente.
    /// </summary>
    public int CantidadPttActivos => _pttActivos.Count;

    /// <summary>
    /// Callback del timer que invoca la verificacion de timeouts.
    /// </summary>
    private void VerificarTimeoutsCallback(object? estado)
    {
        try
        {
            VerificarTimeouts();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al verificar timeouts de PTT");
        }
    }

    /// <summary>
    /// Envia el comando de desactivacion de PTT al servicio local del usuario a traves del hub de tunel.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario cuyo PTT se debe desactivar.</param>
    private async Task EnviarDesactivarPttAsync(string usuarioId)
    {
        try
        {
            string? connectionId = _registro.ObtenerConnectionId(usuarioId);
            if (string.IsNullOrWhiteSpace(connectionId))
            {
                _logger.LogWarning(
                    "No se pudo enviar desactivacion de PTT para usuario {UsuarioId}: servicio local no conectado.",
                    usuarioId);
                return;
            }

            ComandoRemotoRig comando = ComandoRemotoRig.Crear(
                TipoComandoRig.CambiarPtt,
                usuarioId,
                new Dictionary<string, string>
                {
                    ["valor"] = "false",
                    // El servicio local solo hace caso de "forzar" si lo anade el servidor web (el navegador no puede ponerlo).
                    ["forzar"] = "true",
                    ["clienteId"] = "web:limite-de-tiempo"
                });

            await _hubTunel.Clients.Client(connectionId).EjecutarComandoRig(comando);
            _logger.LogInformation(
                "Comando de desactivacion de PTT enviado al servicio local del usuario {UsuarioId} por timeout.",
                usuarioId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al enviar comando de desactivacion de PTT por timeout para usuario {UsuarioId}", usuarioId);
        }
    }

    /// <summary>
    /// Libera los recursos del controlador (timer de verificacion).
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _timerVerificacion.Dispose();
        _disposed = true;
    }
}
