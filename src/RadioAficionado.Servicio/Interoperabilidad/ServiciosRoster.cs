using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Interoperabilidad;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Protocolo;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>Clases de necesidad que la interfaz traduce a color, icono y texto (nunca solo color).</summary>
public static class ClasesNecesidad
{
    /// <summary>Devuelve la clase de mayor prioridad de una estacion ("" si no aporta nada ni esta trabajada).</summary>
    /// <param name="necesidad">Necesidades calculadas.</param>
    public static string De(NecesidadIndicativo necesidad)
    {
        ArgumentNullException.ThrowIfNull(necesidad);
        (CategoriaNecesidad Categoria, string Clase)[] orden =
        {
            (CategoriaNecesidad.EntidadNueva, "entidad-nueva"),
            (CategoriaNecesidad.EntidadNuevaEnBanda, "entidad-banda"),
            (CategoriaNecesidad.EntidadNuevaEnModo, "entidad-modo"),
            (CategoriaNecesidad.ZonaCqNueva, "zona-nueva"),
            (CategoriaNecesidad.CuadriculaNueva, "grid-nueva"),
            (CategoriaNecesidad.CuadriculaNuevaEnBanda, "grid-banda"),
            (CategoriaNecesidad.ContinenteNuevo, "continente-nuevo"),
            (CategoriaNecesidad.YaConfirmado, "confirmado"),
            (CategoriaNecesidad.YaTrabajado, "trabajado")
        };

        foreach ((CategoriaNecesidad categoria, string clase) in orden)
        {
            if (necesidad.Tiene(categoria))
            {
                return clase;
            }
        }

        return string.Empty;
    }
}

/// <summary>
/// Mantiene vivo el motor de necesidades: construye y actualiza el indice del logbook (al guardar, importar o borrar contactos),
/// alimenta el roster con las decodificaciones de los decodificadores propios, caduca las estaciones y aplica la tabla de
/// prefijos elegida por el usuario.
/// </summary>
public sealed class ServicioRosterEnVivo : BackgroundService
{
    private static readonly TimeSpan _intervaloMantenimiento = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _intervaloReconstruccion = TimeSpan.FromMinutes(5);

    private readonly RosterEnVivo _roster;
    private readonly IIndiceLogbook _indice;
    private readonly ProveedorResolutorEntidades _resolutor;
    private readonly ServicioTablaPrefijos _prefijos;
    private readonly IPublicadorQsoGuardado _publicador;
    private readonly IRegistroDecodificadores _decodificadores;
    private readonly ServicioEstadoOperacion _estado;
    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<ServicioRosterEnVivo> _logger;
    private readonly SemaphoreSlim _reconstruccion = new(1, 1);
    private readonly Channel<bool> _reevaluar = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Crea el servicio.</summary>
    public ServicioRosterEnVivo(
        RosterEnVivo roster,
        IIndiceLogbook indice,
        ProveedorResolutorEntidades resolutor,
        ServicioTablaPrefijos prefijos,
        IPublicadorQsoGuardado publicador,
        IRegistroDecodificadores decodificadores,
        ServicioEstadoOperacion estado,
        ProveedorAjustesInterop ajustes,
        IServiceScopeFactory ambitos,
        ILogger<ServicioRosterEnVivo> logger)
    {
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _indice = indice ?? throw new ArgumentNullException(nameof(indice));
        _resolutor = resolutor ?? throw new ArgumentNullException(nameof(resolutor));
        _prefijos = prefijos ?? throw new ArgumentNullException(nameof(prefijos));
        _publicador = publicador ?? throw new ArgumentNullException(nameof(publicador));
        _decodificadores = decodificadores ?? throw new ArgumentNullException(nameof(decodificadores));
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Reconstruye el indice del logbook desde la base de datos (contactos y confirmaciones reales).</summary>
    /// <param name="ct">Cancelacion.</param>
    public async Task ReconstruirIndiceAsync(CancellationToken ct)
    {
        await _reconstruccion.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using IServiceScope ambito = _ambitos.CreateScope();
            IRepositorioQso qsos = ambito.ServiceProvider.GetRequiredService<IRepositorioQso>();
            IReadOnlyList<Qso> todos = await qsos.ObtenerTodosAsync(ct).ConfigureAwait(false);

            HashSet<Guid> confirmados = new();
            bool disponibles = false;
            IRepositorioConfirmaciones? repositorioConfirmaciones = ambito.ServiceProvider.GetService<IRepositorioConfirmaciones>();
            if (repositorioConfirmaciones is not null)
            {
                IReadOnlyList<RegistroConfirmacion> registros = await repositorioConfirmaciones.ObtenerTodosAsync(ct).ConfigureAwait(false);
                disponibles = registros.Count > 0;
                // Solo cuenta la confirmacion real: nunca el indicador "sincronizado" del contacto.
                foreach (RadioAficionado.Dominio.Dxcc.ConfirmacionQso confirmacion in ConfirmacionesParaPremios.Desde(registros))
                {
                    confirmados.Add(confirmacion.QsoId);
                }
            }

            _indice.Reconstruir(todos, confirmados, disponibles);
            _roster.Reevaluar();
            _logger.LogInformation("Indice del logbook reconstruido con {Contactos} contactos.", todos.Count);
        }
        finally
        {
            _reconstruccion.Release();
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _ajustes.RecargarAsync(stoppingToken).ConfigureAwait(false);
        AplicarAjustes();
        await CargarPrefijosGuardadosAsync(stoppingToken).ConfigureAwait(false);

        try
        {
            await ReconstruirIndiceAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo construir el indice del logbook al arrancar; se reintentara.");
        }

        _ajustes.Cambiado += AlCambiarAjustes;
        _publicador.QsoGuardado += AlGuardarContacto;
        _publicador.QsoEliminado += AlEliminarContacto;
        _resolutor.Cambiado += AlCambiarResolutor;

        List<(IDecodificadorDigital, EventHandler<MensajeDecodificado>)> suscripciones = new();
        foreach (IDecodificadorDigital decodificador in _decodificadores.ObtenerTodos())
        {
            EventHandler<MensajeDecodificado> manejador = AlDecodificar;
            decodificador.MensajeDecodificadoRecibido += manejador;
            suscripciones.Add((decodificador, manejador));
        }

        try
        {
            DateTimeOffset ultimaReconstruccion = DateTimeOffset.UtcNow;
            Task reevaluacion = BucleReevaluacionAsync(stoppingToken);
            using PeriodicTimer temporizador = new(_intervaloMantenimiento);
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                _roster.PurgarCaducadas();
                if (DateTimeOffset.UtcNow - ultimaReconstruccion >= _intervaloReconstruccion)
                {
                    ultimaReconstruccion = DateTimeOffset.UtcNow;
                    try
                    {
                        await ReconstruirIndiceAsync(stoppingToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning(ex, "No se pudo reconstruir el indice del logbook.");
                    }
                }
            }

            await reevaluacion.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
        finally
        {
            _ajustes.Cambiado -= AlCambiarAjustes;
            _publicador.QsoGuardado -= AlGuardarContacto;
            _publicador.QsoEliminado -= AlEliminarContacto;
            _resolutor.Cambiado -= AlCambiarResolutor;
            foreach ((IDecodificadorDigital decodificador, EventHandler<MensajeDecodificado> manejador) in suscripciones)
            {
                decodificador.MensajeDecodificadoRecibido -= manejador;
            }
        }
    }

    private async Task BucleReevaluacionAsync(CancellationToken ct)
    {
        try
        {
            while (await _reevaluar.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                _reevaluar.Reader.TryRead(out _);
                // Se agrupan varios cambios seguidos (por ejemplo una importacion) en una sola reevaluacion.
                await Task.Delay(TimeSpan.FromMilliseconds(300), ct).ConfigureAwait(false);
                _roster.Reevaluar();
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
    }

    private void AplicarAjustes()
    {
        ConfiguracionInteroperabilidad ajustes = _ajustes.Interop;
        _roster.EstablecerCaducidad(ajustes.Roster.CaducidadMin);
        _roster.EstablecerLocalizadorPropio(_ajustes.LocalizadorPropio);
    }

    private async Task CargarPrefijosGuardadosAsync(CancellationToken ct)
    {
        string ruta = _ajustes.Interop.RutaFicheroPrefijos;
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return;
        }

        ResultadoCargaPrefijos resultado = await _prefijos.CargarAsync(ruta, ct).ConfigureAwait(false);
        if (resultado.Tabla is null)
        {
            _logger.LogWarning("No se pudo cargar la tabla de prefijos guardada: {Motivo}. Se usa el catalogo interno.", resultado.Error);
        }
    }

    private void AlCambiarAjustes(object? emisor, EventArgs argumentos)
    {
        AplicarAjustes();
    }

    private void AlGuardarContacto(object? emisor, QsoGuardadoArgs argumentos)
    {
        _indice.Registrar(argumentos.Qso, false);
        _reevaluar.Writer.TryWrite(true);
    }

    private void AlEliminarContacto(object? emisor, Guid id)
    {
        _indice.Eliminar(id);
        _reevaluar.Writer.TryWrite(true);
    }

    private void AlCambiarResolutor(object? emisor, EventArgs argumentos)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await ReconstruirIndiceAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo reconstruir el indice tras cambiar la tabla de prefijos.");
            }
        });
    }

    private void AlDecodificar(object? emisor, MensajeDecodificado mensaje)
    {
        try
        {
            MensajeAnalizado analizado = AnalizadorMensajeCq.Analizar(mensaje.Texto);
            string? indicativo = !string.IsNullOrWhiteSpace(mensaje.IndicativoEmisor) && AnalizadorMensajeCq.PareceIndicativo(mensaje.IndicativoEmisor)
                ? mensaje.IndicativoEmisor
                : analizado.Origen;
            if (indicativo is null)
            {
                return;
            }

            BandaRadio? banda = null;
            try
            {
                banda = Frecuencia.DesdeHz(_estado.FrecuenciaHz).ObtenerBanda();
            }
            catch (ArgumentException)
            {
                banda = null;
            }

            _roster.Registrar(new DecodificacionRoster(
                indicativo,
                mensaje.IndicativoDestinatario ?? analizado.Destinatario,
                mensaje.MarcaDeTiempo,
                mensaje.Texto,
                mensaje.Localizador ?? analizado.Cuadricula,
                mensaje.Snr,
                mensaje.DeltaTiempo,
                mensaje.FrecuenciaAudioHz,
                banda,
                mensaje.Modo,
                "local",
                analizado.Cq,
                null));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo registrar una decodificacion en el roster.");
        }
    }
}

/// <summary>Lleva el roster, los avisos y el monitor de UDP a los navegadores por SignalR y publica las decodificaciones recibidas por UDP.</summary>
public sealed class PuenteRosterSignalR : BackgroundService
{
    private readonly RosterEnVivo _roster;
    private readonly MonitorUdp _monitor;
    private readonly ProcesadorMensajesUdp _procesador;
    private readonly LimitadorAvisos _limitador;
    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IHubContext<HubRoster, IClienteHubRoster> _hub;
    private readonly IHubContext<HubDecodificaciones, IClienteHubDecodificaciones> _hubDecodificaciones;
    private readonly TimeProvider _reloj;
    private readonly ILogger<PuenteRosterSignalR> _logger;

    /// <summary>Crea el puente.</summary>
    public PuenteRosterSignalR(
        RosterEnVivo roster,
        MonitorUdp monitor,
        ProcesadorMensajesUdp procesador,
        LimitadorAvisos limitador,
        ProveedorAjustesInterop ajustes,
        IHubContext<HubRoster, IClienteHubRoster> hub,
        IHubContext<HubDecodificaciones, IClienteHubDecodificaciones> hubDecodificaciones,
        ILogger<PuenteRosterSignalR> logger,
        TimeProvider? reloj = null)
    {
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _procesador = procesador ?? throw new ArgumentNullException(nameof(procesador));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _hubDecodificaciones = hubDecodificaciones ?? throw new ArgumentNullException(nameof(hubDecodificaciones));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _roster.EstacionActualizada += AlActualizar;
        _roster.EstacionesCaducadas += AlCaducar;
        _roster.Limpiado += AlLimpiar;
        _monitor.EntradaRegistrada += AlRegistrarEntrada;
        _monitor.DiagnosticoCambiado += AlCambiarDiagnostico;
        _procesador.DecodificacionRecibida += AlRecibirDecodificacionUdp;
        _procesador.LimpiezaSolicitada += AlSolicitarLimpieza;
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
        finally
        {
            _roster.EstacionActualizada -= AlActualizar;
            _roster.EstacionesCaducadas -= AlCaducar;
            _roster.Limpiado -= AlLimpiar;
            _monitor.EntradaRegistrada -= AlRegistrarEntrada;
            _monitor.DiagnosticoCambiado -= AlCambiarDiagnostico;
            _procesador.DecodificacionRecibida -= AlRecibirDecodificacionUdp;
            _procesador.LimpiezaSolicitada -= AlSolicitarLimpieza;
        }
    }

    private void AlActualizar(object? emisor, (EstacionRoster Estacion, bool EsNueva) datos)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        Enviar(() => _hub.Clients.All.EstacionActualizada(EstacionRosterDto.Desde(datos.Estacion, ahora), datos.EsNueva));

        if (!datos.EsNueva)
        {
            return;
        }

        ConfiguracionAlertasRoster alertas = _ajustes.Interop.Roster.Alertas;
        string banda = ((BandaRadio?)datos.Estacion.Banda).ObtenerEtiqueta();
        if (_limitador.IntentarAvisar(datos.Estacion.Indicativo, banda, datos.Estacion.Necesidad.Categorias, alertas, ahora))
        {
            AvisoRosterDto aviso = new(datos.Estacion.Indicativo, banda, datos.Estacion.Necesidad.Categorias.Select(c => c.ToString()).ToList(), alertas.Sonido);
            Enviar(() => _hub.Clients.All.AvisoNecesidad(aviso));
        }
    }

    private void AlCaducar(object? emisor, IReadOnlyList<string> claves)
    {
        Enviar(() => _hub.Clients.All.EstacionesCaducadas(claves));
    }

    private void AlLimpiar(object? emisor, string motivo)
    {
        Enviar(() => _hub.Clients.All.RosterLimpiado(motivo));
    }

    private void AlSolicitarLimpieza(object? emisor, string motivo)
    {
        // Las decodificaciones del canal en vivo tambien se vacian: el navegador reacciona al mensaje con la clave "limpiar".
        Enviar(() => _hubDecodificaciones.Clients.All.RecibirMensaje(new MensajeDecodificadoDto(
            _reloj.GetUtcNow(), 0, 0, 0, string.Empty, "#LIMPIAR# " + motivo, null, null, null, null, string.Empty, "limpiar")));
    }

    private void AlRegistrarEntrada(object? emisor, EntradaMonitorUdp entrada)
    {
        Enviar(() => _hub.Clients.All.EntradaMonitor(EntradaMonitorDto.Desde(entrada)));
    }

    private void AlCambiarDiagnostico(object? emisor, DiagnosticoUdp diagnostico)
    {
        Enviar(() => _hub.Clients.All.DiagnosticoCambiado(diagnostico));
    }

    private void AlRecibirDecodificacionUdp(object? emisor, EstacionRoster estacion)
    {
        MensajeDecodificadoDto dto = new(
            estacion.UltimaVez,
            estacion.FrecuenciaAudioHz,
            estacion.Snr,
            estacion.DeltaTiempo,
            estacion.Modo?.ToString() ?? string.Empty,
            estacion.Mensaje,
            estacion.Indicativo,
            estacion.Destinatario,
            estacion.Necesidad.Cuadricula,
            null,
            string.Empty,
            ClasesNecesidad.De(estacion.Necesidad));
        Enviar(() => _hubDecodificaciones.Clients.All.RecibirMensaje(dto));
    }

    private void Enviar(Func<Task> envio)
    {
        try
        {
            Task tarea = envio();
            _ = tarea.ContinueWith(t => _logger.LogDebug(t.Exception, "No se pudo enviar un mensaje de SignalR."), TaskContinuationOptions.OnlyOnFaulted);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo enviar un mensaje de SignalR.");
        }
    }
}

/// <summary>Responde a una estacion desde el roster: con la decodificacion propia o enviando la peticion por UDP a la aplicacion de origen.</summary>
public sealed class ServicioRespuestaRoster
{
    private readonly RosterEnVivo _roster;
    private readonly IServicioOperacionDigital _operacion;
    private readonly ReceptorUdpWsjtx _receptor;
    private readonly MonitorUdp _monitor;

    /// <summary>Crea el servicio.</summary>
    public ServicioRespuestaRoster(RosterEnVivo roster, IServicioOperacionDigital operacion, ReceptorUdpWsjtx receptor, MonitorUdp monitor)
    {
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _operacion = operacion ?? throw new ArgumentNullException(nameof(operacion));
        _receptor = receptor ?? throw new ArgumentNullException(nameof(receptor));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
    }

    /// <summary>Resultado de intentar responder.</summary>
    /// <param name="Correcto">La respuesta se preparo o se envio.</param>
    /// <param name="Via">"local" o "udp".</param>
    /// <param name="Mensaje">Explicacion.</param>
    public sealed record Resultado(bool Correcto, string Via, string Mensaje);

    /// <summary>Responde a la estacion de la clave indicada.</summary>
    /// <param name="clave">Clave de la estacion en el roster.</param>
    /// <param name="ct">Cancelacion.</param>
    public async Task<Resultado?> ResponderAsync(string clave, CancellationToken ct)
    {
        EstacionRoster? estacion = _roster.Obtener(clave);
        if (estacion is null)
        {
            return null;
        }

        if (estacion.Udp is not null && IPEndPoint_TryParse(estacion.Udp.Remoto, out System.Net.IPEndPoint? destino))
        {
            uint esquema = _monitor.ObtenerCliente(estacion.Udp.IdCliente)?.Esquema ?? ProtocoloWsjtx.EsquemaMinimo;
            MensajeReply reply = new(estacion.Udp.IdCliente, estacion.Udp.TimeMs, estacion.Udp.Snr, estacion.Udp.DeltaTime, estacion.Udp.DeltaFrequency, estacion.Udp.ModoChar, estacion.Udp.Mensaje, false, 0);
            bool enviado = await _receptor.EnviarAsync(destino!, EscritorMensajeWsjtx.SerializarReply(reply, Math.Clamp(esquema, ProtocoloWsjtx.EsquemaMinimo, ProtocoloWsjtx.EsquemaMaximo)), "Reply", $"responder a {estacion.Indicativo}").ConfigureAwait(false);
            return new Resultado(enviado, "udp", enviado ? "peticion enviada" : "el receptor no esta escuchando: no se pudo enviar la peticion");
        }

        await _operacion.SeleccionarEstacionAsync(estacion.Indicativo, estacion.Necesidad.Cuadricula, estacion.Snr, ct).ConfigureAwait(false);
        return new Resultado(true, "local", "respuesta preparada");
    }

    private static bool IPEndPoint_TryParse(string texto, out System.Net.IPEndPoint? punto)
    {
        return System.Net.IPEndPoint.TryParse(texto, out punto);
    }
}

/// <summary>Una peticion manual de subida a Wavelog.</summary>
/// <param name="Desde">Inicio del rango de reenvio (null para subir solo pendientes).</param>
/// <param name="Hasta">Fin del rango.</param>
/// <param name="Forzar">Reenviar tambien los ya enviados.</param>
public sealed record SolicitudWavelog(DateOnly? Desde, DateOnly? Hasta, bool Forzar);

/// <summary>
/// Ejecuta en segundo plano la subida a Wavelog: la manual pedida desde el panel (que no bloquea la peticion HTTP) y la
/// automatica, que sube cada contacto guardado en menos de 60 s cuando el modo automatico esta activo. Con el modo automatico
/// desactivado no sube nada sin accion del usuario.
/// </summary>
public sealed class ServicioAutomatizacionWavelog : BackgroundService
{
    private static readonly TimeSpan _retrasoTrasGuardar = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _intervaloRevision = TimeSpan.FromSeconds(60);

    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IPublicadorQsoGuardado _publicador;
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<ServicioAutomatizacionWavelog> _logger;
    private readonly Channel<SolicitudWavelog?> _canal = Channel.CreateUnbounded<SolicitudWavelog?>();
    private readonly RadioAficionado.Dominio.Demo.IServicioModoDemo? _demo;
    private int _pendienteManual;
    private volatile bool _ejecutando;

    /// <summary>Crea el servicio.</summary>
    public ServicioAutomatizacionWavelog(ProveedorAjustesInterop ajustes, IPublicadorQsoGuardado publicador, IServiceScopeFactory ambitos, ILogger<ServicioAutomatizacionWavelog> logger, RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        _demo = demo;
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _publicador = publicador ?? throw new ArgumentNullException(nameof(publicador));
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Indica si hay una subida en curso o pedida.</summary>
    public bool Ocupado => _ejecutando || Volatile.Read(ref _pendienteManual) > 0;

    /// <summary>Pide una subida manual. Devuelve false si ya hay una en curso (el controlador responde 409).</summary>
    /// <param name="solicitud">Peticion.</param>
    public bool Solicitar(SolicitudWavelog solicitud)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        if (_ejecutando || Interlocked.CompareExchange(ref _pendienteManual, 1, 0) != 0)
        {
            return false;
        }

        _canal.Writer.TryWrite(solicitud);
        return true;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _ajustes.RecargarAsync(stoppingToken).ConfigureAwait(false);
        _publicador.QsoGuardado += AlGuardarContacto;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                SolicitudWavelog? solicitud = null;
                bool manual = false;
                using (CancellationTokenSource espera = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                {
                    espera.CancelAfter(_intervaloRevision);
                    try
                    {
                        solicitud = await _canal.Reader.ReadAsync(espera.Token).ConfigureAwait(false);
                        manual = solicitud is not null;
                    }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                    {
                        solicitud = null;
                    }
                }

                ConfiguracionWavelog config = _ajustes.Interop.Wavelog;
                if (_demo?.EsSimulado == true)
                {
                    // Modo demo o reproduccion: ningun contacto sale hacia servicios externos (tampoco por peticion manual).
                    if (manual)
                    {
                        Volatile.Write(ref _pendienteManual, 0);
                    }

                    continue;
                }

                if (!manual && !(config.Activo && config.ModoAutomatico))
                {
                    continue;
                }

                _ejecutando = true;
                try
                {
                    using IServiceScope ambito = _ambitos.CreateScope();
                    IServicioEntregaWavelog servicio = ambito.ServiceProvider.GetRequiredService<IServicioEntregaWavelog>();
                    ResumenEntrega resumen = solicitud is { Desde: not null, Hasta: not null }
                        ? await servicio.ReenviarRangoAsync(solicitud.Desde.Value, solicitud.Hasta.Value, solicitud.Forzar, stoppingToken).ConfigureAwait(false)
                        : await servicio.SubirPendientesAsync(stoppingToken).ConfigureAwait(false);
                    _logger.LogInformation("Wavelog: {Enviados} enviados, {Duplicados} duplicados, {Rechazados} rechazados, {Pendientes} pendientes.", resumen.Enviados, resumen.Duplicados, resumen.Rechazados, resumen.Pendientes);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Error en la subida a Wavelog.");
                }
                finally
                {
                    _ejecutando = false;
                    if (manual)
                    {
                        Volatile.Write(ref _pendienteManual, 0);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
        finally
        {
            _publicador.QsoGuardado -= AlGuardarContacto;
        }
    }

    private void AlGuardarContacto(object? emisor, QsoGuardadoArgs argumentos)
    {
        ConfiguracionWavelog config = _ajustes.Interop.Wavelog;
        if (!(config.Activo && config.ModoAutomatico))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(_retrasoTrasGuardar).ConfigureAwait(false);
            _canal.Writer.TryWrite(null);
        });
    }
}
