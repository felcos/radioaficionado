using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Infraestructura.Adif;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Interoperabilidad;

/// <summary>Resultado de la ultima subida a Wavelog, compartido entre las peticiones del panel y el proceso en segundo plano.</summary>
public sealed class EstadoEntregaWavelogEnMemoria
{
    private readonly object _candado = new();
    private string? _ultimoResumen;

    /// <summary>Ultimo resumen en texto.</summary>
    public string? UltimoResumen
    {
        get
        {
            lock (_candado)
            {
                return _ultimoResumen;
            }
        }
    }

    /// <summary>Guarda el ultimo resumen.</summary>
    /// <param name="resumen">Texto del resumen.</param>
    public void Guardar(string resumen)
    {
        lock (_candado)
        {
            _ultimoResumen = resumen;
        }
    }
}

/// <summary>
/// Entrega de contactos a Wavelog o Cloudlog con estado por contacto (<see cref="EntregaQso"/>), subida incremental e
/// idempotente, reintentos con espera creciente (por defecto 30 s duplicando hasta 15 min, maximo 8 intentos por tanda) y
/// disyuntor (Art. 19). La direccion y la clave estan en el almacen cifrado; nada de ello se escribe en los registros.
/// </summary>
public sealed class ServicioEntregaWavelog : IServicioEntregaWavelog
{
    /// <summary>Cuenta del almacen de credenciales en la que se guardan la direccion y la clave.</summary>
    public const string CuentaInstancia = "instancia";

    /// <summary>Nombre del secreto con la direccion.</summary>
    public const string SecretoDireccion = "url";

    /// <summary>Nombre del secreto con la clave de la API.</summary>
    public const string SecretoClave = "apikey";

    private const int FallosParaPausar = 5;
    private static readonly TimeSpan _pausa = TimeSpan.FromMinutes(15);

    private readonly IRepositorioQso _qsos;
    private readonly IRepositorioEntregas _entregas;
    private readonly IRepositorioCamposAdif _camposAdif;
    private readonly IUnidadDeTrabajo _unidadDeTrabajo;
    private readonly IClienteWavelog _cliente;
    private readonly IAlmacenCredenciales _almacen;
    private readonly IServicioConfiguracion _configuracion;
    private readonly ControlEnviosConfirmaciones _control;
    private readonly EstadoEntregaWavelogEnMemoria _estado;
    private readonly ILogger<ServicioEntregaWavelog> _logger;
    private readonly TimeProvider _reloj;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;

    /// <summary>Crea el servicio.</summary>
    public ServicioEntregaWavelog(
        IRepositorioQso qsos,
        IRepositorioEntregas entregas,
        IRepositorioCamposAdif camposAdif,
        IUnidadDeTrabajo unidadDeTrabajo,
        IClienteWavelog cliente,
        IAlmacenCredenciales almacen,
        IServicioConfiguracion configuracion,
        ControlEnviosConfirmaciones control,
        EstadoEntregaWavelogEnMemoria estado,
        ILogger<ServicioEntregaWavelog> logger,
        TimeProvider? reloj = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        _qsos = qsos ?? throw new ArgumentNullException(nameof(qsos));
        _entregas = entregas ?? throw new ArgumentNullException(nameof(entregas));
        _camposAdif = camposAdif ?? throw new ArgumentNullException(nameof(camposAdif));
        _unidadDeTrabajo = unidadDeTrabajo ?? throw new ArgumentNullException(nameof(unidadDeTrabajo));
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _control = control ?? throw new ArgumentNullException(nameof(control));
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
        _esperar = esperar ?? ((intervalo, ct) => Task.Delay(intervalo, ct));
    }

    /// <inheritdoc />
    public async Task<EstadoWavelog> ObtenerEstadoAsync(CancellationToken ct)
    {
        ConfiguracionWavelog config = (await _configuracion.CargarAsync(ct).ConfigureAwait(false)).Interoperabilidad.Wavelog;
        string? url = await _almacen.ObtenerAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoDireccion, ct).ConfigureAwait(false);
        string? clave = await _almacen.ObtenerAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoClave, ct).ConfigureAwait(false);
        IReadOnlyDictionary<EstadoEntrega, int> conteo = await _entregas.ContarPorEstadoAsync(DestinoEntrega.Wavelog, ct).ConfigureAwait(false);
        int total = await _qsos.ContarAsync(ct).ConfigureAwait(false);

        int enviados = conteo.GetValueOrDefault(EstadoEntrega.Enviado);
        int duplicados = conteo.GetValueOrDefault(EstadoEntrega.Duplicado);
        int rechazados = conteo.GetValueOrDefault(EstadoEntrega.Rechazado);
        int pendientes = Math.Max(0, total - enviados - duplicados - rechazados);
        bool pausado = _control.EstaPausado(ServicioExterno.Wavelog, out DateTimeOffset hasta);

        return new EstadoWavelog(
            !string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(clave),
            config.Activo,
            config.ModoAutomatico,
            pendientes,
            enviados,
            duplicados,
            rechazados,
            _control.EstaEnCurso(ServicioExterno.Wavelog),
            ClienteWavelog.Mostrar(url),
            _estado.UltimoResumen,
            pausado ? hasta : null);
    }

    /// <inheritdoc />
    public async Task GuardarCredencialesAsync(string urlBase, string? clave, CancellationToken ct)
    {
        Uri? uri = ClienteWavelog.NormalizarDireccion(urlBase);
        if (uri is null)
        {
            throw new ArgumentException("La direccion de la instancia no es valida (use http:// o https://).", nameof(urlBase));
        }

        await _almacen.GuardarAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoDireccion, uri.ToString().TrimEnd('/'), ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(clave))
        {
            await _almacen.GuardarAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoClave, clave.Trim(), ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task EliminarCredencialesAsync(CancellationToken ct)
    {
        await _almacen.EliminarAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoDireccion, ct).ConfigureAwait(false);
        await _almacen.EliminarAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoClave, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ResultadoWavelog> ProbarAsync(CancellationToken ct)
    {
        (string? url, string? clave) = await LeerCredencialesAsync(ct).ConfigureAwait(false);
        ConfiguracionWavelog config = (await _configuracion.CargarAsync(ct).ConfigureAwait(false)).Interoperabilidad.Wavelog;
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(clave))
        {
            return new ResultadoWavelog(TipoResultadoWavelog.Rechazado, "Falta la direccion o la clave de la instancia.", 0);
        }

        return await _cliente.ValidarAsync(url, clave, config.PerfilEstacion, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ResumenEntrega> SubirPendientesAsync(CancellationToken ct)
    {
        IReadOnlyList<Qso> todos = await _qsos.ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<EntregaQso> entregas = await _entregas.ObtenerPorDestinoAsync(DestinoEntrega.Wavelog, ct).ConfigureAwait(false);
        Dictionary<Guid, EntregaQso> porQso = entregas.ToDictionary(e => e.QsoId);

        List<Qso> pendientes = todos
            .Where(q => !porQso.TryGetValue(q.Id, out EntregaQso? e) || e.Estado == EstadoEntrega.Pendiente)
            .OrderBy(q => q.FechaHoraInicio)
            .ToList();

        return await EnviarAsync(pendientes, porQso, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ResumenEntrega> ReenviarRangoAsync(DateOnly desde, DateOnly hasta, bool forzar, CancellationToken ct)
    {
        if (hasta < desde)
        {
            return Resumen(0, 0, 0, 0, "El rango de fechas no es valido.", true);
        }

        DateTimeOffset inicio = new(desde.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        DateTimeOffset fin = new(hasta.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        IReadOnlyList<Qso> todos = await _qsos.ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<EntregaQso> entregas = await _entregas.ObtenerPorDestinoAsync(DestinoEntrega.Wavelog, ct).ConfigureAwait(false);
        Dictionary<Guid, EntregaQso> porQso = entregas.ToDictionary(e => e.QsoId);

        List<Qso> enRango = todos.Where(q => q.FechaHoraInicio >= inicio && q.FechaHoraInicio < fin).OrderBy(q => q.FechaHoraInicio).ToList();
        List<Qso> aEnviar = new();
        foreach (Qso qso in enRango)
        {
            if (porQso.TryGetValue(qso.Id, out EntregaQso? entrega))
            {
                bool hecho = entrega.Estado is EstadoEntrega.Enviado or EstadoEntrega.Duplicado;
                if (hecho && !forzar)
                {
                    continue;
                }

                entrega.Reabrir();
            }

            aEnviar.Add(qso);
        }

        return await EnviarAsync(aEnviar, porQso, ct).ConfigureAwait(false);
    }

    private async Task<ResumenEntrega> EnviarAsync(List<Qso> pendientes, Dictionary<Guid, EntregaQso> porQso, CancellationToken ct)
    {
        ConfiguracionWavelog config = (await _configuracion.CargarAsync(ct).ConfigureAwait(false)).Interoperabilidad.Wavelog;
        if (!config.Activo)
        {
            return Resumen(0, 0, 0, pendientes.Count, "La subida a Wavelog esta desactivada.", true);
        }

        (string? url, string? clave) = await LeerCredencialesAsync(ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(clave))
        {
            return Resumen(0, 0, 0, pendientes.Count, "Falta la direccion o la clave de la instancia.", true);
        }

        if (string.IsNullOrWhiteSpace(config.PerfilEstacion))
        {
            return Resumen(0, 0, 0, pendientes.Count, "Falta el identificador del perfil de estacion de Wavelog.", true);
        }

        if (_control.EstaPausado(ServicioExterno.Wavelog, out DateTimeOffset hasta))
        {
            return Resumen(0, 0, 0, pendientes.Count, $"Subida en pausa por fallos seguidos hasta las {hasta:HH:mm} UTC.", true);
        }

        if (!_control.IntentarIniciarEnvio(ServicioExterno.Wavelog))
        {
            return Resumen(0, 0, 0, pendientes.Count, "Subida en curso.", true);
        }

        int enviados = 0;
        int duplicados = 0;
        int rechazados = 0;
        string mensaje = pendientes.Count == 0 ? "No hay contactos pendientes." : string.Empty;
        bool detenido = false;

        try
        {
            string localizador = (await _configuracion.CargarAsync(ct).ConfigureAwait(false)).Estacion.Localizador;
            int tamano = Math.Clamp(config.TamanoLote, 1, 500);
            int posicion = 0;

            while (posicion < pendientes.Count)
            {
                ct.ThrowIfCancellationRequested();
                List<Qso> lote = pendientes.Skip(posicion).Take(tamano).ToList();
                ResultadoWavelog resultado = await SubirLoteConReintentosAsync(url, clave, config, lote, localizador, ct).ConfigureAwait(false);

                switch (resultado.Tipo)
                {
                    case TipoResultadoWavelog.Creado:
                        await MarcarAsync(lote, porQso, e => e.MarcarEnviado(_reloj.GetUtcNow()), ct).ConfigureAwait(false);
                        enviados += lote.Count;
                        _control.RegistrarExito(ServicioExterno.Wavelog);
                        break;

                    case TipoResultadoWavelog.Duplicado:
                    case TipoResultadoWavelog.Rechazado:
                    {
                        // Con varios contactos no se sabe cual causo el aborto: se aisla enviandolos de uno en uno.
                        (int e, int d, int r, ResultadoWavelog? corte) = await SubirUnoAUnoAsync(url, clave, config, lote, porQso, localizador, ct).ConfigureAwait(false);
                        enviados += e;
                        duplicados += d;
                        rechazados += r;
                        if (corte is not null)
                        {
                            mensaje = corte.Mensaje;
                            detenido = corte.Tipo is TipoResultadoWavelog.ClaveInvalida or TipoResultadoWavelog.SinPermisos;
                            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
                            return Cerrar(enviados, duplicados, rechazados, pendientes.Count - enviados - duplicados - rechazados, mensaje, detenido || corte.Tipo is TipoResultadoWavelog.SinRespuesta);
                        }

                        break;
                    }

                    case TipoResultadoWavelog.ClaveInvalida:
                    case TipoResultadoWavelog.SinPermisos:
                        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
                        return Cerrar(enviados, duplicados, rechazados, pendientes.Count - enviados - duplicados - rechazados, resultado.Mensaje, true);

                    default:
                        await MarcarAsync(lote, porQso, e => e.RegistrarFalloTransitorio(resultado.Mensaje), ct).ConfigureAwait(false);
                        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
                        return Cerrar(enviados, duplicados, rechazados, pendientes.Count - enviados - duplicados - rechazados, resultado.Mensaje + " Los contactos siguen pendientes y se reintentaran.", false);
                }

                await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
                posicion += lote.Count;
            }

            return Cerrar(enviados, duplicados, rechazados, 0, string.IsNullOrWhiteSpace(mensaje) ? "Subida completada." : mensaje, detenido);
        }
        finally
        {
            _control.FinalizarEnvio(ServicioExterno.Wavelog);
        }
    }

    private async Task<ResultadoWavelog> SubirLoteConReintentosAsync(string url, string clave, ConfiguracionWavelog config, List<Qso> lote, string localizador, CancellationToken ct)
    {
        string adif = await CrearAdifAsync(lote, localizador, ct).ConfigureAwait(false);
        TimeSpan espera = TimeSpan.FromSeconds(Math.Max(1, config.EsperaInicialSeg));
        TimeSpan tope = TimeSpan.FromSeconds(Math.Max(1, config.EsperaMaximaSeg));
        ResultadoWavelog resultado = new(TipoResultadoWavelog.SinRespuesta, "Sin intentos.", 0);

        for (int intento = 1; intento <= Math.Max(1, config.MaximoIntentos); intento++)
        {
            resultado = await _cliente.SubirAsync(url, clave, config.PerfilEstacion, adif, ct).ConfigureAwait(false);
            if (resultado.Tipo is not (TipoResultadoWavelog.SinRespuesta or TipoResultadoWavelog.LimiteExcedido))
            {
                return resultado;
            }

            if (_control.RegistrarFallo(ServicioExterno.Wavelog, FallosParaPausar, _pausa))
            {
                return resultado;
            }

            if (intento < config.MaximoIntentos)
            {
                _logger.LogInformation("Wavelog sin respuesta (intento {Intento}); se reintenta en {Espera} s.", intento, (int)espera.TotalSeconds);
                await _esperar(espera, ct).ConfigureAwait(false);
                espera = TimeSpan.FromTicks(Math.Min(tope.Ticks, espera.Ticks * 2));
            }
        }

        return resultado;
    }

    private async Task<(int Enviados, int Duplicados, int Rechazados, ResultadoWavelog? Corte)> SubirUnoAUnoAsync(
        string url, string clave, ConfiguracionWavelog config, List<Qso> lote, Dictionary<Guid, EntregaQso> porQso, string localizador, CancellationToken ct)
    {
        int enviados = 0;
        int duplicados = 0;
        int rechazados = 0;
        foreach (Qso qso in lote)
        {
            string adif = await CrearAdifAsync(new List<Qso> { qso }, localizador, ct).ConfigureAwait(false);
            ResultadoWavelog resultado = await _cliente.SubirAsync(url, clave, config.PerfilEstacion, adif, ct).ConfigureAwait(false);
            switch (resultado.Tipo)
            {
                case TipoResultadoWavelog.Creado:
                    await MarcarAsync(new List<Qso> { qso }, porQso, e => e.MarcarEnviado(_reloj.GetUtcNow()), ct).ConfigureAwait(false);
                    enviados++;
                    break;
                case TipoResultadoWavelog.Duplicado:
                    await MarcarAsync(new List<Qso> { qso }, porQso, e => e.MarcarDuplicado(_reloj.GetUtcNow()), ct).ConfigureAwait(false);
                    duplicados++;
                    break;
                case TipoResultadoWavelog.Rechazado:
                    await MarcarAsync(new List<Qso> { qso }, porQso, e => e.MarcarRechazado(_reloj.GetUtcNow(), resultado.Mensaje), ct).ConfigureAwait(false);
                    rechazados++;
                    break;
                default:
                    await MarcarAsync(new List<Qso> { qso }, porQso, e => e.RegistrarFalloTransitorio(resultado.Mensaje), ct).ConfigureAwait(false);
                    return (enviados, duplicados, rechazados, resultado);
            }
        }

        return (enviados, duplicados, rechazados, null);
    }

    private async Task MarcarAsync(List<Qso> lote, Dictionary<Guid, EntregaQso> porQso, Action<EntregaQso> accion, CancellationToken ct)
    {
        foreach (Qso qso in lote)
        {
            if (!porQso.TryGetValue(qso.Id, out EntregaQso? entrega))
            {
                entrega = EntregaQso.Crear(qso.Id, DestinoEntrega.Wavelog);
                await _entregas.AgregarAsync(entrega, ct).ConfigureAwait(false);
                porQso[qso.Id] = entrega;
            }

            accion(entrega);
        }
    }

    private async Task<string> CrearAdifAsync(List<Qso> lote, string localizador, CancellationToken ct)
    {
        IReadOnlyDictionary<Guid, string> extras = await _camposAdif.ObtenerVariosAsync(lote.Select(q => q.Id).ToList(), ct).ConfigureAwait(false);
        return ExportadorAdif.Exportar(lote, extras, PerfilesAdif.Generico, localizador);
    }

    private async Task<(string? Url, string? Clave)> LeerCredencialesAsync(CancellationToken ct)
    {
        string? url = await _almacen.ObtenerAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoDireccion, ct).ConfigureAwait(false);
        string? clave = await _almacen.ObtenerAsync(ServicioExterno.Wavelog, CuentaInstancia, SecretoClave, ct).ConfigureAwait(false);
        return (url, clave);
    }

    private ResumenEntrega Cerrar(int enviados, int duplicados, int rechazados, int pendientes, string mensaje, bool detenido)
    {
        ResumenEntrega resumen = Resumen(enviados, duplicados, rechazados, pendientes, mensaje, detenido);
        _estado.Guardar(string.Create(CultureInfo.InvariantCulture, $"{_reloj.GetUtcNow():yyyy-MM-dd HH:mm} UTC: {enviados} enviados, {duplicados} duplicados, {rechazados} rechazados, {pendientes} pendientes. {mensaje}"));
        return resumen;
    }

    private static ResumenEntrega Resumen(int enviados, int duplicados, int rechazados, int pendientes, string mensaje, bool detenido)
    {
        return new ResumenEntrega(enviados, duplicados, rechazados, pendientes, mensaje, detenido);
    }
}
