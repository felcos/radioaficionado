using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Servicios;
using RadioAficionado.Servicio.Dtos;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>
/// Hub de SignalR para decodificaciones digitales.
/// Se suscribe a los decodificadores activos y emite MensajeDecodificadoDto con colores.
/// </summary>
public sealed class HubDecodificaciones : Hub<IClienteHubDecodificaciones>
{
    private readonly IRegistroDecodificadores _registroDecodificadores;
    private readonly IHubContext<HubDecodificaciones, IClienteHubDecodificaciones> _contextoHub;
    private readonly ILogger<HubDecodificaciones> _logger;

    private static bool _suscrito;
    private static IEvaluadorNecesidades? _evaluador;
    private static ServicioEstadoOperacion? _estadoOperacion;
    private static RadioAficionado.Dominio.Demo.IServicioModoDemo? _demo;
    private static bool _demoSuscrito;
    private static readonly object _lockSuscripcion = new();

    /// <summary>
    /// Crea el hub de decodificaciones.
    /// </summary>
    public HubDecodificaciones(
        IRegistroDecodificadores registroDecodificadores,
        IHubContext<HubDecodificaciones, IClienteHubDecodificaciones> contextoHub,
        ILogger<HubDecodificaciones> logger,
        IEvaluadorNecesidades? evaluador = null,
        ServicioEstadoOperacion? estadoOperacion = null,
        RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        _demo ??= demo;
        _evaluador ??= evaluador;
        _estadoOperacion ??= estadoOperacion;
        _registroDecodificadores = registroDecodificadores ?? throw new ArgumentNullException(nameof(registroDecodificadores));
        _contextoHub = contextoHub ?? throw new ArgumentNullException(nameof(contextoHub));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Al conectar, suscribirse a los decodificadores.</summary>
    public override Task OnConnectedAsync()
    {
        SuscribirSiNecesario();
        return base.OnConnectedAsync();
    }

    private void SuscribirSiNecesario()
    {
        lock (_lockSuscripcion)
        {
            if (_suscrito) { return; }

            foreach (IDecodificadorDigital decodificador in _registroDecodificadores.ObtenerTodos())
            {
                decodificador.MensajeDecodificadoRecibido += AlRecibirMensajeDecodificado;
            }

            if (_demo is not null && !_demoSuscrito)
            {
                // Decodificaciones simuladas del modo demo y de la reproduccion: llegan al panel igual que las reales.
                _demo.DecodificacionGenerada += AlRecibirMensajeDecodificado;
                _demoSuscrito = true;
            }

            _suscrito = true;
            _logger.LogInformation("Suscrito a {Cantidad} decodificadores para distribucion SignalR.",
                _registroDecodificadores.ObtenerTodos().Count);
        }
    }

    private void AlRecibirMensajeDecodificado(object? sender, MensajeDecodificado mensaje)
    {
        // Color por defecto — el ColoreadorIndicativos se integrara en Fase C
        string color = DeterminarColorBasico(mensaje);

        MensajeDecodificadoDto dto = new(
            mensaje.MarcaDeTiempo,
            mensaje.FrecuenciaAudioHz,
            mensaje.Snr,
            mensaje.DeltaTiempo,
            mensaje.Modo.ToString(),
            mensaje.Texto,
            mensaje.IndicativoEmisor,
            mensaje.IndicativoDestinatario,
            mensaje.Localizador,
            mensaje.ReporteSenal,
            color,
            CalcularClaseNecesidad(mensaje));

        _ = _contextoHub.Clients.All.RecibirMensaje(dto);
    }

    /// <summary>Determina un color basico segun el tipo de mensaje.</summary>
    private static string DeterminarColorBasico(MensajeDecodificado mensaje)
    {
        if (mensaje.Texto.StartsWith("CQ ", StringComparison.OrdinalIgnoreCase))
        {
            return "#ff4444"; // Rojo para CQ
        }

        return "#ffffff"; // Blanco por defecto
    }

    /// <summary>
    /// Calcula la clase de necesidad del emisor contra el logbook (entidad nueva, nueva en banda, ya trabajado...). La interfaz la
    /// traduce a color, icono y texto con los temas, de modo que el estado nunca depende solo del color.
    /// </summary>
    private static string? CalcularClaseNecesidad(MensajeDecodificado mensaje)
    {
        IEvaluadorNecesidades? evaluador = _evaluador;
        if (evaluador is null || string.IsNullOrWhiteSpace(mensaje.IndicativoEmisor))
        {
            return null;
        }

        try
        {
            BandaRadio? banda = _estadoOperacion is null ? null : Frecuencia.DesdeHz(_estadoOperacion.FrecuenciaHz).ObtenerBanda();
            return ClasesNecesidad.De(evaluador.Evaluar(mensaje.IndicativoEmisor, mensaje.Localizador, banda, mensaje.Modo));
        }
        catch (Exception)
        {
            return null;
        }
    }
}
