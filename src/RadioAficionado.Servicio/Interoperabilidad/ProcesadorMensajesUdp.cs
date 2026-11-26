using System.Globalization;
using System.Net;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Protocolo;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>De donde viene un datagrama, que decide como se interpreta.</summary>
public enum FuenteDatagrama
{
    /// <summary>Llega al socket del emisor: una aplicacion (GridTracker, JTAlert...) manda ordenes a la app como si fuera WSJT-X.</summary>
    Emisor,

    /// <summary>Llega al socket del receptor: WSJT-X, JTDX o MSHV envian decodificaciones, estado y contactos a la app.</summary>
    Receptor,

    /// <summary>Procede de una grabacion reproducida (sigue el mismo camino que el receptor aunque este desactivado).</summary>
    Reproduccion
}

/// <summary>
/// Interpreta y reparte los datagramas UDP validos de WSJT-X: las decodificaciones van al roster, los contactos al logbook
/// (sin duplicados) y las ordenes de las aplicaciones conectadas tienen efecto real, con las ordenes que transmiten sujetas
/// a la comprobacion del origen. Nunca ejecuta nada a partir del contenido de un datagrama.
/// </summary>
public sealed class ProcesadorMensajesUdp
{
    private readonly RosterEnVivo _roster;
    private readonly IServicioOperacionDigital _operacion;
    private readonly MonitorUdp _monitor;
    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IServiceScopeFactory _ambitos;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ProcesadorMensajesUdp> _logger;
    private readonly RadioAficionado.Dominio.Demo.IServicioModoDemo? _demo;

    /// <summary>Se produce al llegar una decodificacion por UDP (ya registrada en el roster).</summary>
    public event EventHandler<EstacionRoster>? DecodificacionRecibida;

    /// <summary>Se produce cuando una aplicacion pide repetir las decodificaciones (mensaje Replay).</summary>
    public event EventHandler? ReplaySolicitado;

    /// <summary>Se produce cuando una aplicacion pide limpiar las ventanas de decodificaciones (mensaje Clear).</summary>
    public event EventHandler<string>? LimpiezaSolicitada;

    /// <summary>Crea el procesador.</summary>
    public ProcesadorMensajesUdp(
        RosterEnVivo roster,
        IServicioOperacionDigital operacion,
        MonitorUdp monitor,
        ProveedorAjustesInterop ajustes,
        IServiceScopeFactory ambitos,
        ILogger<ProcesadorMensajesUdp> logger,
        TimeProvider? reloj = null,
        RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        _demo = demo;
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _operacion = operacion ?? throw new ArgumentNullException(nameof(operacion));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>
    /// Comprueba el tamano y la frecuencia de un datagrama antes de analizarlo. Cuenta los descartes.
    /// </summary>
    /// <param name="datos">Bytes del datagrama.</param>
    /// <param name="maximoBytes">Tamano maximo.</param>
    /// <param name="maximoPorSegundo">Limite de datagramas por segundo.</param>
    /// <param name="limitador">Limitador de la entrada.</param>
    /// <param name="remoto">Origen para el monitor.</param>
    public bool Admitir(byte[] datos, int maximoBytes, int maximoPorSegundo, LimitadorFrecuencia limitador, IPEndPoint remoto)
    {
        _monitor.ContarRecibido();
        if (!limitador.Permitir(maximoPorSegundo))
        {
            _monitor.ContarDescarteFrecuencia();
            return false;
        }

        if (datos.Length > maximoBytes)
        {
            _monitor.ContarDescarteTamano();
            _monitor.Registrar("in", "descartado", remoto.ToString(), datos.Length, $"supera el tamano maximo ({maximoBytes} bytes)");
            return false;
        }

        return true;
    }

    /// <summary>Indica si un origen puede dar ordenes que transmiten.</summary>
    /// <param name="remoto">Origen del datagrama.</param>
    public bool EsOrigenAutorizado(IPEndPoint remoto)
    {
        ConfiguracionUdpWsjtx udp = _ajustes.Interop.Udp;
        return IPAddress.IsLoopback(remoto.Address) ? udp.PermitirOrdenesTransmisionLocales : udp.PermitirOrdenesTransmisionDesdeRed;
    }

    /// <summary>Analiza un datagrama y lo reparte segun su fuente.</summary>
    /// <param name="datos">Bytes del datagrama.</param>
    /// <param name="remoto">Origen.</param>
    /// <param name="fuente">Socket por el que llego.</param>
    /// <param name="ct">Cancelacion.</param>
    public async Task ProcesarAsync(byte[] datos, IPEndPoint remoto, FuenteDatagrama fuente, CancellationToken ct)
    {
        ResultadoAnalisisWsjtx analisis = AnalizadorMensajesWsjtx.Analizar(datos);
        string origen = remoto.ToString();

        if (analisis.Estado == EstadoAnalisisWsjtx.Malformado)
        {
            _monitor.ContarDescarteMalformado();
            _monitor.Registrar("in", "malformado", origen, datos.Length, analisis.Motivo ?? "formato invalido", datos);
            return;
        }

        if (analisis.Estado == EstadoAnalisisWsjtx.TipoDesconocido || analisis.Mensaje is null)
        {
            _monitor.ContarTipoDesconocido();
            _monitor.Registrar("in", "desconocido", origen, datos.Length, analisis.Motivo ?? "tipo desconocido", datos);
            return;
        }

        MensajeWsjtxRecibido mensaje = analisis.Mensaje;
        _monitor.ContarProcesado();
        _monitor.Registrar("in", mensaje.Tipo.ToString(), origen, datos.Length, Resumir(mensaje), datos);

        if (_demo?.EsSimulado == true)
        {
            // Modo demo o reproduccion: los contactos y las ordenes que envie un programa externo se ignoran (no llegan al libro ni a la radio).
            _monitor.Registrar("in", "ignorado_demo", origen, datos.Length, "modo demo activo");
            return;
        }

        try
        {
            if (fuente == FuenteDatagrama.Emisor)
            {
                await AtenderOrdenAsync(mensaje, remoto, ct).ConfigureAwait(false);
            }
            else
            {
                await AtenderDatosAsync(mensaje, remoto, fuente, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Un fallo al tratar un mensaje nunca debe tumbar la escucha.
            _logger.LogWarning(ex, "Error al tratar un mensaje UDP de tipo {Tipo}.", mensaje.Tipo);
            _monitor.Registrar("info", "error", origen, 0, $"error al tratar el mensaje {mensaje.Tipo}");
        }
    }

    private async Task AtenderDatosAsync(MensajeWsjtxRecibido mensaje, IPEndPoint remoto, FuenteDatagrama fuente, CancellationToken ct)
    {
        switch (mensaje.Carga)
        {
            case MensajeHeartbeat heartbeat:
                ActualizarCliente(mensaje, remoto, c => c with { Version = heartbeat.Version, Esquema = Math.Min(heartbeat.MaxSchemaVersion, mensaje.Esquema) });
                break;

            case MensajeStatus status:
                ActualizarCliente(mensaje, remoto, c => c with
                {
                    FrecuenciaDialHz = (long)Math.Min(status.FrecuenciaDialHz, long.MaxValue),
                    Modo = status.Modo,
                    IndicativoPropio = status.DeCall,
                    LocalizadorPropio = status.DeGrid,
                    Transmitiendo = status.Transmitting
                });
                break;

            case MensajeDecode decode:
                RegistrarDecodificacion(mensaje, decode, remoto);
                break;

            case MensajeClear:
                _roster.Limpiar($"Clear de {mensaje.Id}");
                LimpiezaSolicitada?.Invoke(this, $"Clear de {mensaje.Id}");
                break;

            case MensajeQsoLogged qso:
                if (fuente == FuenteDatagrama.Reproduccion)
                {
                    // Una grabacion reproducida sirve para probar y demostrar: nunca escribe contactos en el logbook real.
                    _monitor.Registrar("info", "contacto", string.Empty, 0, "contacto de la grabacion no guardado en el logbook");
                    break;
                }

                await ImportarQsoLoggedAsync(qso, ct).ConfigureAwait(false);
                break;

            case MensajeLoggedAdif adif:
                if (fuente == FuenteDatagrama.Reproduccion)
                {
                    _monitor.Registrar("info", "contacto", string.Empty, 0, "ADIF de la grabacion no guardado en el logbook");
                    break;
                }

                await ImportarAdifAsync(adif, ct).ConfigureAwait(false);
                break;

            case MensajeClose:
                _monitor.QuitarCliente(mensaje.Id);
                break;
        }
    }

    private async Task AtenderOrdenAsync(MensajeWsjtxRecibido mensaje, IPEndPoint remoto, CancellationToken ct)
    {
        bool autorizado = EsOrigenAutorizado(remoto);
        string origen = remoto.ToString();

        switch (mensaje.Carga)
        {
            case MensajeClear orden:
                _roster.Limpiar($"orden Clear de {origen} (ventana {orden.Window})");
                LimpiezaSolicitada?.Invoke(this, $"orden Clear de {origen}");
                _monitor.Registrar("info", "orden", origen, 0, "Clear: se vaciaron el roster y la ventana de decodificaciones");
                break;

            case MensajeReplay:
                ReplaySolicitado?.Invoke(this, EventArgs.Empty);
                _monitor.Registrar("info", "orden", origen, 0, "Replay: se reemiten las decodificaciones de la ventana");
                break;

            case MensajeHaltTx:
                await _operacion.DetenerTxAsync(ct).ConfigureAwait(false);
                _monitor.Registrar("info", "orden", origen, 0, "HaltTx: transmision detenida");
                break;

            case MensajeHighlightCallsign resalte:
                _roster.Resaltar(resalte.Callsign, resalte.Fondo.Valido && resalte.Texto.Valido);
                _monitor.Registrar("info", "orden", origen, 0, $"HighlightCallsign: {Acotar(resalte.Callsign, 20)}");
                break;

            case MensajeFreeText texto:
                if (texto.Send && !autorizado)
                {
                    Rechazar(origen, "FreeText");
                    break;
                }

                if (!string.IsNullOrWhiteSpace(texto.Text))
                {
                    await _operacion.SeleccionarMensajeTxAsync(5, Acotar(texto.Text, 40), ct).ConfigureAwait(false);
                    _monitor.Registrar("info", "orden", origen, 0, "FreeText: texto libre preparado (la transmision sigue sujeta a las comprobaciones de seguridad)");
                }

                break;

            case MensajeReply respuesta:
                if (!autorizado)
                {
                    Rechazar(origen, "Reply");
                    break;
                }

                MensajeAnalizado analizado = AnalizadorMensajeCq.Analizar(respuesta.Message);
                if (analizado.Origen is null)
                {
                    _monitor.Registrar("info", "orden", origen, 0, "Reply ignorado: el mensaje no tiene un indicativo identificable");
                    break;
                }

                await _operacion.SeleccionarEstacionAsync(analizado.Origen, analizado.Cuadricula, respuesta.Snr, ct).ConfigureAwait(false);
                _monitor.Registrar("info", "orden", origen, 0, $"Reply: se preparo la respuesta a {analizado.Origen}");
                break;

            case MensajeHeartbeat:
            case MensajeClose:
                break;

            default:
                _monitor.Registrar("info", "orden", origen, 0, $"{mensaje.Tipo}: no soportado, se ignora");
                break;
        }
    }

    private void Rechazar(string origen, string tipo)
    {
        _monitor.ContarOrdenRechazada();
        _monitor.Registrar("info", "rechazo", origen, 0, $"orden {tipo} rechazada: el origen no esta autorizado a transmitir");
        _logger.LogWarning("Orden UDP {Tipo} rechazada: origen no autorizado ({Origen}).", tipo, origen);
    }

    private void ActualizarCliente(MensajeWsjtxRecibido mensaje, IPEndPoint remoto, Func<ClienteUdp, ClienteUdp> cambio)
    {
        ClienteUdp actual = _monitor.ObtenerCliente(mensaje.Id)
            ?? new ClienteUdp(mensaje.Id, remoto.ToString(), string.Empty, mensaje.Esquema, _reloj.GetUtcNow(), 0, string.Empty, string.Empty, string.Empty, false);
        ClienteUdp nuevo = cambio(actual) with { Remoto = remoto.ToString(), UltimoLatido = _reloj.GetUtcNow() };
        _monitor.ActualizarCliente(nuevo);
    }

    private void RegistrarDecodificacion(MensajeWsjtxRecibido mensaje, MensajeDecode decode, IPEndPoint remoto)
    {
        if (decode.OffAir)
        {
            return;
        }

        MensajeAnalizado analizado = AnalizadorMensajeCq.Analizar(decode.Message);
        if (analizado.Origen is null)
        {
            return;
        }

        ClienteUdp? cliente = _monitor.ObtenerCliente(mensaje.Id);
        BandaRadio? banda = null;
        if (cliente is { FrecuenciaDialHz: > 0 })
        {
            try
            {
                banda = Frecuencia.DesdeHz(cliente.FrecuenciaDialHz).ObtenerBanda();
            }
            catch (ArgumentException)
            {
                banda = null;
            }
        }

        ModoOperacion? modo = MapaModosWsjtx.AModo(cliente?.Modo) ?? MapaModosWsjtx.AModo(decode.Mode);

        DecodificacionRoster entrada = new(
            analizado.Origen,
            analizado.Destinatario,
            HoraDeDecodificacion(decode.TimeMs),
            decode.Message,
            analizado.Cuadricula,
            decode.Snr,
            decode.DeltaTime,
            (int)Math.Min(decode.DeltaFrequency, int.MaxValue),
            banda,
            modo,
            mensaje.Id,
            analizado.Cq,
            new OrigenUdpDecodificacion(mensaje.Id, remoto.ToString(), decode.TimeMs, decode.Snr, decode.DeltaTime, decode.DeltaFrequency, decode.Mode, decode.Message));

        EstacionRoster estacion = _roster.Registrar(entrada);
        DecodificacionRecibida?.Invoke(this, estacion);
    }

    private DateTimeOffset HoraDeDecodificacion(uint milisegundos)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        DateTimeOffset candidata = new DateTimeOffset(ahora.UtcDateTime.Date, TimeSpan.Zero).AddMilliseconds(milisegundos);
        return candidata > ahora.AddMinutes(5) ? candidata.AddDays(-1) : candidata;
    }

    private async Task ImportarQsoLoggedAsync(MensajeQsoLogged qso, CancellationToken ct)
    {
        ConfiguracionUdpWsjtx udp = _ajustes.Interop.Udp;
        if (!udp.GuardarContactosRecibidos)
        {
            _monitor.Registrar("info", "contacto", string.Empty, 0, "contacto recibido y no guardado (la opcion esta desactivada)");
            return;
        }

        double? potencia = double.TryParse(qso.TxPower, NumberStyles.Float, CultureInfo.InvariantCulture, out double vatios) && vatios > 0 ? vatios : null;
        string propio = !string.IsNullOrWhiteSpace(qso.MyCall) ? qso.MyCall : qso.OperatorCall;
        string? notas = string.IsNullOrWhiteSpace(qso.Comments) ? null : qso.Comments;

        ContactoEntrante contacto = new(
            qso.DxCall.Trim().ToUpperInvariant(),
            propio.Trim().ToUpperInvariant(),
            new DateTimeOffset(DateTime.SpecifyKind(qso.DateTimeOn, DateTimeKind.Utc)),
            new DateTimeOffset(DateTime.SpecifyKind(qso.DateTimeOff, DateTimeKind.Utc)),
            (long)Math.Min(qso.TxFrequencyHz, long.MaxValue),
            qso.Mode,
            qso.ReportSent,
            qso.ReportReceived,
            qso.DxGrid,
            potencia,
            notas,
            "udp");

        using IServiceScope ambito = _ambitos.CreateScope();
        IServicioImportacionContactos importador = ambito.ServiceProvider.GetRequiredService<IServicioImportacionContactos>();
        DetalleContactoEntrante resultado = await importador.ImportarContactoAsync(contacto, TimeSpan.FromMinutes(udp.ToleranciaDuplicadoMin), ct).ConfigureAwait(false);
        _monitor.Registrar("info", "contacto", string.Empty, 0, $"{Acotar(contacto.Indicativo, 20)}: {resultado.Resultado}{(resultado.Motivo is null ? string.Empty : " (" + resultado.Motivo + ")")}");
    }

    private async Task ImportarAdifAsync(MensajeLoggedAdif adif, CancellationToken ct)
    {
        ConfiguracionUdpWsjtx udp = _ajustes.Interop.Udp;
        if (!udp.GuardarContactosRecibidos)
        {
            return;
        }

        using IServiceScope ambito = _ambitos.CreateScope();
        IServicioImportacionContactos importador = ambito.ServiceProvider.GetRequiredService<IServicioImportacionContactos>();
        ResumenImportacion resumen = await importador.ImportarAdifAsync(adif.Adif, "udp", "wsjtx", TimeSpan.FromMinutes(udp.ToleranciaDuplicadoMin), ct).ConfigureAwait(false);
        _monitor.Registrar("info", "contacto", string.Empty, 0, $"ADIF recibido: {resumen.Nuevos} nuevos, {resumen.Duplicados} duplicados, {resumen.Rechazados} rechazados");
    }

    private static string Resumir(MensajeWsjtxRecibido mensaje)
    {
        return mensaje.Carga switch
        {
            MensajeHeartbeat h => $"{Acotar(mensaje.Id, 30)} v{Acotar(h.Version, 20)} esquema max {h.MaxSchemaVersion}",
            MensajeStatus s => $"{Acotar(mensaje.Id, 30)} {s.FrecuenciaDialHz} Hz {Acotar(s.Modo, 10)} DX {Acotar(s.DxCall, 15)}{(s.Transmitting ? " TX" : string.Empty)}",
            MensajeDecode d => $"{d.Snr} dB {Acotar(d.Message, 60)}",
            MensajeQsoLogged q => $"{Acotar(q.DxCall, 15)} {Acotar(q.Mode, 10)}",
            MensajeLoggedAdif a => $"ADIF de {a.Adif.Length} caracteres",
            MensajeReply r => $"Reply a {Acotar(r.Message, 60)}",
            MensajeFreeText f => $"texto libre ({f.Text.Length} caracteres){(f.Send ? " con envio" : string.Empty)}",
            MensajeHighlightCallsign h => $"resaltar {Acotar(h.Callsign, 20)}",
            _ => Acotar(mensaje.Id, 30)
        };
    }

    private static string Acotar(string texto, int maximo)
    {
        return texto.Length <= maximo ? texto : texto[..maximo];
    }
}
