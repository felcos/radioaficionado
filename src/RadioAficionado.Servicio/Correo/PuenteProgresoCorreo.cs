using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Servicio.Hubs;

namespace RadioAficionado.Servicio.Correo;

/// <summary>Lleva el progreso de las sesiones y los mensajes nuevos al navegador por el hub del correo.</summary>
public sealed class PuenteProgresoCorreo : IHostedService
{
    private readonly ServicioSesionCorreo _sesiones;
    private readonly IHubContext<HubCorreo, IClienteHubCorreo> _hub;
    private readonly ILogger<PuenteProgresoCorreo> _logger;

    /// <summary>Crea el puente.</summary>
    /// <param name="sesiones">Servicio de sesiones.</param>
    /// <param name="hub">Contexto del hub.</param>
    /// <param name="logger">Registro.</param>
    public PuenteProgresoCorreo(ServicioSesionCorreo sesiones, IHubContext<HubCorreo, IClienteHubCorreo> hub, ILogger<PuenteProgresoCorreo> logger)
    {
        _sesiones = sesiones;
        _hub = hub;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sesiones.Progreso += AlProgreso;
        _sesiones.MensajesNuevos += AlLlegarMensajes;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sesiones.Progreso -= AlProgreso;
        _sesiones.MensajesNuevos -= AlLlegarMensajes;
        return Task.CompletedTask;
    }

    private void AlProgreso(ProgresoSesionCorreo progreso)
    {
        object carga = new
        {
            fase = progreso.Fase,
            texto = progreso.Texto,
            resultado = progreso.Sesion?.Resultado.ToString(),
            causa = progreso.Sesion?.Causa,
            enviados = progreso.Sesion?.Enviados,
            recibidos = progreso.Sesion?.Recibidos
        };
        _ = Emitir(() => _hub.Clients.All.Sesion(carga));
    }

    private void AlLlegarMensajes(IReadOnlyList<MensajeCorreo> nuevos)
    {
        object carga = new
        {
            cantidad = nuevos.Count,
            mensajes = nuevos.Take(5).Select(m => new { de = m.Origen, asunto = m.Asunto }).ToList()
        };
        _ = Emitir(() => _hub.Clients.All.MensajesNuevos(carga));
    }

    private async Task Emitir(Func<Task> envio)
    {
        try
        {
            await envio().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug("No se pudo emitir el progreso del correo: {Motivo}", ex.Message);
        }
    }
}
