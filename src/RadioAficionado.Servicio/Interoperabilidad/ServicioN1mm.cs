using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Interoperabilidad;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>Guarda el estado de entrega de un contacto a un destino externo (emision UDP de N1MM+ o de ADIF).</summary>
public sealed class RegistradorEntregas
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<RegistradorEntregas> _logger;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el registrador.</summary>
    public RegistradorEntregas(IServiceScopeFactory ambitos, ILogger<RegistradorEntregas> logger, TimeProvider? reloj = null)
    {
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Anota el resultado de entregar un contacto.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="destino">Destino.</param>
    /// <param name="correcto">La entrega salio bien.</param>
    /// <param name="motivo">Causa del fallo.</param>
    public async Task RegistrarAsync(Guid qsoId, DestinoEntrega destino, bool correcto, string? motivo = null)
    {
        try
        {
            using IServiceScope ambito = _ambitos.CreateScope();
            IRepositorioEntregas repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioEntregas>();
            IUnidadDeTrabajo unidad = ambito.ServiceProvider.GetRequiredService<IUnidadDeTrabajo>();
            EntregaQso? entrega = await repositorio.ObtenerAsync(qsoId, destino, CancellationToken.None).ConfigureAwait(false);
            if (entrega is null)
            {
                entrega = EntregaQso.Crear(qsoId, destino);
                await repositorio.AgregarAsync(entrega, CancellationToken.None).ConfigureAwait(false);
            }

            if (correcto)
            {
                entrega.MarcarEnviado(_reloj.GetUtcNow());
            }
            else
            {
                entrega.RegistrarFalloTransitorio(motivo ?? "fallo de entrega");
            }

            await unidad.GuardarCambiosAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "No se pudo guardar el estado de entrega del contacto a {Destino}.", destino);
        }
    }
}

/// <summary>
/// Intercambio en vivo con N1MM Logger+: emite el mensaje de contacto al guardar un contacto y acepta los mensajes de contacto,
/// reemplazo, borrado, consulta y radio que emite N1MM+. Todo desactivado por defecto; la escucha es solo del propio equipo salvo
/// decision explicita. El XML se interpreta de forma segura. Un contacto borrado o editado en N1MM+ nunca se elimina del log:
/// se marca con una nota.
/// </summary>
public sealed class ServicioN1mm : BackgroundService
{
    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IPublicadorQsoGuardado _publicador;
    private readonly MonitorUdp _monitor;
    private readonly IServiceScopeFactory _ambitos;
    private readonly RosterEnVivo _roster;
    private readonly RegistradorEntregas _registrador;
    private readonly RegistroModoDemo _demo;
    private readonly ILogger<ServicioN1mm> _logger;
    private readonly LimitadorFrecuencia _limitador = new();
    private readonly object _candado = new();
    private CancellationTokenSource? _espera;
    private UdpClient? _clienteEmision;

    /// <summary>Crea el servicio.</summary>
    public ServicioN1mm(
        ProveedorAjustesInterop ajustes,
        IPublicadorQsoGuardado publicador,
        MonitorUdp monitor,
        IServiceScopeFactory ambitos,
        RosterEnVivo roster,
        RegistradorEntregas registrador,
        RegistroModoDemo demo,
        ILogger<ServicioN1mm> logger)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _publicador = publicador ?? throw new ArgumentNullException(nameof(publicador));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _registrador = registrador ?? throw new ArgumentNullException(nameof(registrador));
        _demo = demo ?? throw new ArgumentNullException(nameof(demo));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Procesa un datagrama de N1MM+ ya recibido (publico para poder probarlo sin red).</summary>
    /// <param name="datos">Bytes del datagrama.</param>
    /// <param name="remoto">Origen.</param>
    /// <param name="ct">Cancelacion.</param>
    public async Task ProcesarDatagramaAsync(byte[] datos, IPEndPoint remoto, CancellationToken ct)
    {
        ConfiguracionN1mm config = _ajustes.Interop.N1mm;
        _monitor.ContarRecibido();

        if (!_limitador.Permitir(config.MaxDatagramasPorSegundo))
        {
            _monitor.ContarDescarteFrecuencia();
            return;
        }

        ResultadoN1mm resultado = ParserN1mmXml.Analizar(datos, config.MaxBytes);
        if (!resultado.Valido)
        {
            _monitor.ContarDescarteMalformado();
            _monitor.Registrar("in", "N1MM descartado", remoto.ToString(), datos.Length, resultado.Motivo ?? "invalido");
            return;
        }

        _monitor.ContarProcesado();

        try
        {
            if (resultado.Radio is not null)
            {
                _monitor.Registrar("in", "N1MM radio", remoto.ToString(), datos.Length, $"radio {resultado.Radio.NumeroRadio} {resultado.Radio.FrecuenciaHz} Hz {resultado.Radio.Modo}");
                return;
            }

            ContactoN1mm contacto = resultado.Contacto!;
            _monitor.Registrar("in", "N1MM " + contacto.Tipo, remoto.ToString(), datos.Length, $"{contacto.Indicativo} {contacto.Modo}");
            switch (contacto.Tipo)
            {
                case TipoMensajeN1mm.Contacto:
                    await ImportarAsync(contacto, ct).ConfigureAwait(false);
                    break;
                case TipoMensajeN1mm.Reemplazo:
                    await ReemplazarAsync(contacto, ct).ConfigureAwait(false);
                    break;
                case TipoMensajeN1mm.Borrado:
                    await MarcarAsync(contacto.Indicativo, contacto.Marca, $"[borrado en N1MM+ {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC]", ct).ConfigureAwait(false);
                    break;
                case TipoMensajeN1mm.Consulta:
                    _roster.Resaltar(contacto.Indicativo, true);
                    break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Error al tratar un mensaje de N1MM+.");
        }
    }

    private async Task ImportarAsync(ContactoN1mm contacto, CancellationToken ct)
    {
        using IServiceScope ambito = _ambitos.CreateScope();
        IServicioImportacionContactos importador = ambito.ServiceProvider.GetRequiredService<IServicioImportacionContactos>();
        ContactoEntrante entrante = new(
            contacto.Indicativo,
            contacto.IndicativoPropio,
            contacto.Marca,
            null,
            contacto.FrecuenciaHz,
            contacto.Modo,
            contacto.Enviado,
            contacto.Recibido,
            contacto.Localizador,
            double.TryParse(contacto.Potencia, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double vatios) && vatios > 0 ? vatios : null,
            string.IsNullOrWhiteSpace(contacto.Comentario) ? null : contacto.Comentario,
            "n1mm");
        DetalleContactoEntrante detalle = await importador.ImportarContactoAsync(entrante, TimeSpan.FromMinutes(_ajustes.Interop.Udp.ToleranciaDuplicadoMin), ct).ConfigureAwait(false);
        _monitor.Registrar("info", "contacto", string.Empty, 0, $"N1MM+ {contacto.Indicativo}: {detalle.Resultado}{(detalle.Motivo is null ? string.Empty : " (" + detalle.Motivo + ")")}");
    }

    private async Task ReemplazarAsync(ContactoN1mm contacto, CancellationToken ct)
    {
        string anterior = contacto.IndicativoAnterior ?? contacto.Indicativo;
        DateTimeOffset marcaAnterior = contacto.MarcaAnterior ?? contacto.Marca;
        bool cambioClave = !string.Equals(anterior, contacto.Indicativo, StringComparison.OrdinalIgnoreCase) || marcaAnterior != contacto.Marca;

        bool marcado = await MarcarAsync(anterior, marcaAnterior, $"[editado en N1MM+ {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC{(cambioClave ? ": reemplazado por " + contacto.Indicativo : "; los cambios de campos no se aplican al log")}]", ct).ConfigureAwait(false);
        if (cambioClave || !marcado)
        {
            await ImportarAsync(contacto, ct).ConfigureAwait(false);
        }
    }

    private async Task<bool> MarcarAsync(string indicativo, DateTimeOffset marca, string nota, CancellationToken ct)
    {
        if (!AnalizadorMensajeCq.PareceIndicativo(indicativo))
        {
            return false;
        }

        using IServiceScope ambito = _ambitos.CreateScope();
        IRepositorioQso repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioQso>();
        IUnidadDeTrabajo unidad = ambito.ServiceProvider.GetRequiredService<IUnidadDeTrabajo>();
        IReadOnlyList<Qso> candidatos = await repositorio.BuscarPorIndicativoAsync(new Indicativo(indicativo), ct).ConfigureAwait(false);
        Qso? encontrado = candidatos
            .Where(q => string.Equals(q.IndicativoContacto.Valor, indicativo, StringComparison.OrdinalIgnoreCase) && (q.FechaHoraInicio - marca).Duration() <= TimeSpan.FromSeconds(90))
            .OrderBy(q => (q.FechaHoraInicio - marca).Duration())
            .FirstOrDefault();
        if (encontrado is null)
        {
            _monitor.Registrar("info", "contacto", string.Empty, 0, $"N1MM+: no se encontro el contacto de {indicativo} para marcarlo");
            return false;
        }

        encontrado.AnadirNota(nota);
        await repositorio.ActualizarAsync(encontrado, ct).ConfigureAwait(false);
        await unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _ajustes.RecargarAsync(stoppingToken).ConfigureAwait(false);
        _publicador.QsoGuardado += AlGuardarContacto;
        _ajustes.Cambiado += AlCambiar;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    ConfiguracionN1mm config = _ajustes.Interop.N1mm;
                    _monitor.FijarDiagnostico("n1mm", config.EmisionActiva || config.RecepcionActiva ? "correcto" : "desactivado",
                        config.EmisionActiva || config.RecepcionActiva
                            ? $"Emision {(config.EmisionActiva ? "activa hacia " + config.DestinoEmision : "desactivada")}; recepcion {(config.RecepcionActiva ? "activa en el puerto " + config.PuertoRecepcion : "desactivada")}."
                            : "La integracion con N1MM+ esta desactivada.",
                        config.EmisionActiva || config.RecepcionActiva ? string.Empty : "Activala en Interoperabilidad > N1MM+.");

                    if (!config.RecepcionActiva)
                    {
                        await EsperarAsync(Timeout.InfiniteTimeSpan, stoppingToken).ConfigureAwait(false);
                        continue;
                    }

                    await EscucharAsync(config, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    // Cambio de configuracion.
                }
                catch (SocketException ex)
                {
                    string causa = ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied
                        ? $"El puerto {_ajustes.Interop.N1mm.PuertoRecepcion} esta ocupado por otra aplicacion."
                        : "Fallo de red: " + ex.SocketErrorCode;
                    _monitor.FijarDiagnostico("n1mm", "error", causa, "Cambia el puerto de recepcion en Interoperabilidad > N1MM+ y en la configuracion de N1MM+. Se reintenta cada 30 s.");
                    await EsperarAsync(TimeSpan.FromSeconds(30), stoppingToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _publicador.QsoGuardado -= AlGuardarContacto;
            _ajustes.Cambiado -= AlCambiar;
            _clienteEmision?.Dispose();
        }
    }

    private async Task EscucharAsync(ConfiguracionN1mm config, CancellationToken ct)
    {
        // N1MM+ recomienda abrir el puerto de forma NO exclusiva (SO_REUSEADDR y SO_BROADCAST) para compartirlo con otros programas.
        using UdpClient udp = new(AddressFamily.InterNetwork);
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.EnableBroadcast = true;
        udp.Client.Bind(new IPEndPoint(config.EscucharEnRed ? IPAddress.Any : IPAddress.Loopback, config.PuertoRecepcion));

        string huella = ProveedorAjustesInterop.Huella(config);
        using CancellationTokenSource sesion = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void AlCambiarSesion(object? emisor, EventArgs argumentos)
        {
            if (ProveedorAjustesInterop.Huella(_ajustes.Interop.N1mm) != huella)
            {
                sesion.Cancel();
            }
        }

        _ajustes.Cambiado += AlCambiarSesion;
        try
        {
            while (!sesion.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult resultado = await udp.ReceiveAsync(sesion.Token).ConfigureAwait(false);
                    await ProcesarDatagramaAsync(resultado.Buffer, resultado.RemoteEndPoint, sesion.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize)
                {
                    _monitor.Registrar("info", "error", string.Empty, 0, "error de socket ignorado: " + ex.SocketErrorCode);
                }
            }
        }
        finally
        {
            _ajustes.Cambiado -= AlCambiarSesion;
        }

        ct.ThrowIfCancellationRequested();
    }

    private void AlGuardarContacto(object? emisor, QsoGuardadoArgs argumentos)
    {
        ConfiguracionN1mm config = _ajustes.Interop.N1mm;
        if (!config.EmisionActiva || argumentos.Origen == "n1mm" || (_demo.Activo && !_ajustes.Interop.Udp.PermitirEmisionDeDemo))
        {
            return;
        }

        _ = EmitirContactoAsync(argumentos.Qso, config);
    }

    private async Task EmitirContactoAsync(Qso qso, ConfiguracionN1mm config)
    {
        try
        {
            if (!DestinoUdp.IntentarAnalizar(config.DestinoEmision, out IPEndPoint destino))
            {
                await _registrador.RegistrarAsync(qso.Id, DestinoEntrega.N1mm, false, "destino de N1MM+ no valido").ConfigureAwait(false);
                return;
            }

            string xml = FormateadorN1mm.CrearContacto(qso, Environment.MachineName);
            byte[] datos = Encoding.UTF8.GetBytes(xml);
            UdpClient cliente;
            lock (_candado)
            {
                _clienteEmision ??= new UdpClient(new IPEndPoint(IPAddress.IsLoopback(destino.Address) ? IPAddress.Loopback : IPAddress.Any, 0)) { EnableBroadcast = true };
                cliente = _clienteEmision;
            }

            await cliente.SendAsync(datos, datos.Length, destino).ConfigureAwait(false);
            _monitor.Registrar("out", "N1MM contactinfo", destino.ToString(), datos.Length, $"{qso.IndicativoContacto.Valor} {qso.Modo}", datos);
            await _registrador.RegistrarAsync(qso.Id, DestinoEntrega.N1mm, true).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            _monitor.Registrar("info", "error", config.DestinoEmision, 0, "fallo al emitir el contacto a N1MM+: " + ex.GetType().Name);
            await _registrador.RegistrarAsync(qso.Id, DestinoEntrega.N1mm, false, "fallo de red").ConfigureAwait(false);
        }
    }

    private void AlCambiar(object? emisor, EventArgs argumentos)
    {
        CancellationTokenSource? espera;
        lock (_candado)
        {
            espera = _espera;
        }

        try
        {
            espera?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La espera ya termino.
        }
    }

    private async Task EsperarAsync(TimeSpan duracion, CancellationToken ct)
    {
        using CancellationTokenSource enlazado = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_candado)
        {
            _espera = enlazado;
        }

        try
        {
            await Task.Delay(duracion, enlazado.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Cambio de configuracion.
        }
        finally
        {
            lock (_candado)
            {
                _espera = null;
            }
        }
    }
}
