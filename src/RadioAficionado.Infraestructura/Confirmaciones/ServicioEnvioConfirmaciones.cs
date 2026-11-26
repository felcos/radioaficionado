using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Envío incremental e idempotente de contactos a LoTW, eQSL y Club Log.
/// </summary>
/// <remarks>
/// <para>Pendiente = contacto sin registro Enviado ni Confirmado en ese servicio. El estado se guarda tras cada lote,
/// de modo que una interrupción a medias no provoca reenvíos de lo ya enviado. El índice único (QsoId, Servicio)
/// impide registros duplicados.</para>
/// <para>Resiliencia (Art. 19): ante fallos transitorios reintenta con espera exponencial con tope; tras N fallos seguidos
/// se abre el disyuntor y se pausan los envíos. Los contactos con errores de datos se marcan como Rechazados
/// localmente, con el motivo, sin enviarlos.</para>
/// <para>Limitación conocida: si el proceso muere entre la subida correcta y el guardado del estado, el lote se
/// reenviará; los servicios descartan por su cuenta los contactos repetidos.</para>
/// </remarks>
public sealed class ServicioEnvioConfirmaciones : IServicioEnvioConfirmaciones
{
    private readonly IRepositorioQso _repositorioQso;
    private readonly IRepositorioConfirmaciones _repositorioConfirmaciones;
    private readonly IUnidadDeTrabajo _unidadDeTrabajo;
    private readonly IServicioConfirmaciones _servicioConfirmaciones;
    private readonly ConfiguracionLoTW _configuracionLoTW;
    private readonly ConfiguracionConfirmaciones _ajustes;
    private readonly ControlEnviosConfirmaciones _control;
    private readonly TimeProvider _tiempo;
    private readonly ILogger<ServicioEnvioConfirmaciones> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;

    /// <summary>
    /// Inicializa el servicio de envío.
    /// </summary>
    /// <param name="repositorioQso">Repositorio de contactos.</param>
    /// <param name="repositorioConfirmaciones">Repositorio de estado de confirmaciones.</param>
    /// <param name="unidadDeTrabajo">Unidad de trabajo.</param>
    /// <param name="servicioConfirmaciones">Servicio que sube a cada servicio externo.</param>
    /// <param name="configuracionLoTW">Configuración de LoTW (ubicaciones por indicativo).</param>
    /// <param name="ajustes">Ajustes de envío (lote, reintentos, disyuntor).</param>
    /// <param name="control">Control compartido de envíos en curso y disyuntor.</param>
    /// <param name="tiempo">Proveedor de hora.</param>
    /// <param name="logger">Logger (sin credenciales ni contenido ADIF).</param>
    /// <param name="esperar">Función de espera entre reintentos; por defecto <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
    public ServicioEnvioConfirmaciones(
        IRepositorioQso repositorioQso,
        IRepositorioConfirmaciones repositorioConfirmaciones,
        IUnidadDeTrabajo unidadDeTrabajo,
        IServicioConfirmaciones servicioConfirmaciones,
        ConfiguracionLoTW configuracionLoTW,
        ConfiguracionConfirmaciones ajustes,
        ControlEnviosConfirmaciones control,
        TimeProvider tiempo,
        ILogger<ServicioEnvioConfirmaciones> logger,
        Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        ArgumentNullException.ThrowIfNull(repositorioQso);
        ArgumentNullException.ThrowIfNull(repositorioConfirmaciones);
        ArgumentNullException.ThrowIfNull(unidadDeTrabajo);
        ArgumentNullException.ThrowIfNull(servicioConfirmaciones);
        ArgumentNullException.ThrowIfNull(configuracionLoTW);
        ArgumentNullException.ThrowIfNull(ajustes);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(tiempo);
        ArgumentNullException.ThrowIfNull(logger);

        _repositorioQso = repositorioQso;
        _repositorioConfirmaciones = repositorioConfirmaciones;
        _unidadDeTrabajo = unidadDeTrabajo;
        _servicioConfirmaciones = servicioConfirmaciones;
        _configuracionLoTW = configuracionLoTW;
        _ajustes = ajustes;
        _control = control;
        _tiempo = tiempo;
        _logger = logger;
        _esperar = esperar ?? Task.Delay;
    }

    /// <inheritdoc />
    public async Task<VistaPreviaEnvio> PrepararVistaPreviaAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        PlanEnvio plan = await CalcularPlanAsync(servicio, ct).ConfigureAwait(false);
        return plan.Vista;
    }

    /// <inheritdoc />
    public async Task<ResumenEnvio> EnviarPendientesAsync(ServicioExterno servicio, CancellationToken ct = default)
    {
        if (!EsServicioEnLinea(servicio))
        {
            return Resumen(servicio, 0, 0, 0, false, false, $"El medio {servicio} no admite envío automático.", Array.Empty<IncidenciaEnvio>());
        }

        if (!_control.IntentarIniciarEnvio(servicio))
        {
            return Resumen(servicio, 0, 0, 0, false, true, "Ya hay un envío en curso para este servicio. Espera a que termine.", Array.Empty<IncidenciaEnvio>());
        }

        try
        {
            return await EnviarInternoAsync(servicio, ct).ConfigureAwait(false);
        }
        finally
        {
            _control.FinalizarEnvio(servicio);
        }
    }

    private async Task<ResumenEnvio> EnviarInternoAsync(ServicioExterno servicio, CancellationToken ct)
    {
        PlanEnvio plan = await CalcularPlanAsync(servicio, ct).ConfigureAwait(false);
        Dictionary<Guid, RegistroConfirmacion> registros = plan.Registros;
        DateTimeOffset ahora = _tiempo.GetUtcNow();

        // 1) Contactos con errores de datos: rechazo local con motivo, sin enviar.
        int rechazados = 0;
        foreach (IncidenciaEnvio incidencia in plan.Vista.Incidencias)
        {
            RegistroConfirmacion registro = await ObtenerOCrearAsync(registros, incidencia.QsoId, servicio, ct).ConfigureAwait(false);
            registro.MarcarRechazado(incidencia.Mensaje);
            rechazados++;
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        if (_control.EstaPausado(servicio, out DateTimeOffset hasta))
        {
            return Resumen(
                servicio, 0, rechazados, plan.ParaEnviar.Count, true, false,
                $"Los envíos a {servicio} están en pausa por fallos repetidos hasta las {hasta.ToLocalTime():HH:mm}. Los contactos siguen sin enviar.",
                plan.Vista.Incidencias);
        }

        // 2) Envío por lotes; LoTW se agrupa por indicativo propio (cada uno con su certificado y ubicación).
        int enviados = 0;
        int pendientes = 0;
        bool pausado = false;
        string? ultimoMensaje = null;
        int rechazadosPorServicioSinDetalle = 0;

        IEnumerable<IGrouping<string, Qso>> grupos = servicio == ServicioExterno.LoTW
            ? plan.ParaEnviar.GroupBy(q => q.IndicativoPropio.Valor, StringComparer.OrdinalIgnoreCase)
            : plan.ParaEnviar.GroupBy(_ => string.Empty);

        foreach (IGrouping<string, Qso> grupo in grupos)
        {
            string? indicativo = servicio == ServicioExterno.LoTW ? grupo.Key : null;
            List<Qso> contactos = grupo.OrderBy(q => q.FechaHoraInicio.UtcDateTime).ToList();

            for (int inicio = 0; inicio < contactos.Count; inicio += Math.Max(1, _ajustes.TamanoLote))
            {
                List<Qso> lote = contactos.Skip(inicio).Take(Math.Max(1, _ajustes.TamanoLote)).ToList();

                if (pausado)
                {
                    pendientes += lote.Count;
                    continue;
                }

                ResultadoLote resultado = await EnviarLoteConReintentosAsync(servicio, indicativo, lote, ct).ConfigureAwait(false);
                ultimoMensaje = resultado.Mensaje ?? ultimoMensaje;
                pausado = resultado.Pausado;

                switch (resultado.Estado)
                {
                    case EstadoLote.Enviado:
                        foreach (Qso qso in lote)
                        {
                            RegistroConfirmacion registro = await ObtenerOCrearAsync(registros, qso.Id, servicio, ct).ConfigureAwait(false);
                            registro.MarcarEnviado(ahora);
                        }

                        enviados += lote.Count;
                        rechazadosPorServicioSinDetalle += resultado.RechazadosSinDetalle;
                        break;

                    case EstadoLote.Rechazado:
                        foreach (Qso qso in lote)
                        {
                            RegistroConfirmacion registro = await ObtenerOCrearAsync(registros, qso.Id, servicio, ct).ConfigureAwait(false);
                            registro.MarcarRechazado(resultado.Mensaje ?? "El servicio rechazó el envío.");
                        }

                        rechazados += lote.Count;
                        break;

                    default:
                        pendientes += lote.Count;
                        break;
                }

                // El estado se guarda tras cada lote: una interrupción no reenvía lo ya enviado.
                await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }
        }

        string mensaje = ComponerMensaje(servicio, enviados, rechazados, pendientes, pausado, ultimoMensaje, rechazadosPorServicioSinDetalle);
        _logger.LogInformation(
            "Envío a {Servicio}: {Enviados} enviados, {Rechazados} rechazados, {Pendientes} pendientes, pausado={Pausado}.",
            servicio, enviados, rechazados, pendientes, pausado);

        return Resumen(servicio, enviados, rechazados, pendientes, pausado, false, mensaje, plan.Vista.Incidencias);
    }

    private enum EstadoLote
    {
        Enviado,
        Rechazado,
        Pendiente
    }

    private sealed record ResultadoLote(EstadoLote Estado, string? Mensaje, bool Pausado, int RechazadosSinDetalle);

    private async Task<ResultadoLote> EnviarLoteConReintentosAsync(ServicioExterno servicio, string? indicativo, List<Qso> lote, CancellationToken ct)
    {
        int maximoIntentos = Math.Max(1, _ajustes.MaximoIntentos);
        TimeSpan pausa = TimeSpan.FromMinutes(Math.Max(1, _ajustes.PausaMinutos));
        string? ultimoMensaje = null;

        for (int intento = 1; intento <= maximoIntentos; intento++)
        {
            if (_control.EstaPausado(servicio, out DateTimeOffset _))
            {
                return new ResultadoLote(EstadoLote.Pendiente, ultimoMensaje, true, 0);
            }

            ResultadoSubida resultado = indicativo is null
                ? await _servicioConfirmaciones.SubirQsosAsync(lote, servicio, ct).ConfigureAwait(false)
                : await _servicioConfirmaciones.SubirQsosDeIndicativoAsync(lote, servicio, indicativo, ct).ConfigureAwait(false);

            ultimoMensaje = resultado.Mensaje;

            if (resultado.Exitoso)
            {
                _control.RegistrarExito(servicio);

                bool todosRechazados = resultado.QsosSubidos == 0 && resultado.QsosRechazados >= lote.Count;
                return todosRechazados
                    ? new ResultadoLote(EstadoLote.Rechazado, resultado.Mensaje, false, 0)
                    : new ResultadoLote(EstadoLote.Enviado, resultado.Mensaje, false, resultado.QsosRechazados);
            }

            if (resultado.NoSeEnvioNada)
            {
                // Problema local (firma, certificado, configuración): no cuenta como fallo del servicio.
                return new ResultadoLote(EstadoLote.Pendiente, resultado.Mensaje, false, 0);
            }

            if (!resultado.EsFalloTransitorio)
            {
                // El servicio respondió con un error definitivo (credenciales, formato...): no se reintenta.
                return new ResultadoLote(EstadoLote.Rechazado, resultado.Mensaje, false, 0);
            }

            bool abierto = _control.RegistrarFallo(servicio, _ajustes.FallosSeguidosParaPausar, pausa);
            if (abierto)
            {
                return new ResultadoLote(EstadoLote.Pendiente, resultado.Mensaje, true, 0);
            }

            if (intento < maximoIntentos)
            {
                await _esperar(CalcularEspera(intento), ct).ConfigureAwait(false);
            }
        }

        return new ResultadoLote(EstadoLote.Pendiente, ultimoMensaje, false, 0);
    }

    /// <summary>
    /// Calcula la espera antes del siguiente reintento: base por 2 elevado al intento previo, con tope.
    /// </summary>
    /// <param name="intentoFallido">Número del intento que acaba de fallar (1 = primero).</param>
    /// <returns>Espera exponencial acotada.</returns>
    internal TimeSpan CalcularEspera(int intentoFallido)
    {
        double segundos = _ajustes.EsperaBaseSegundos * Math.Pow(2, Math.Max(0, intentoFallido - 1));
        return TimeSpan.FromSeconds(Math.Min(segundos, _ajustes.EsperaMaximaSegundos));
    }

    private sealed record PlanEnvio(
        VistaPreviaEnvio Vista,
        IReadOnlyList<Qso> ParaEnviar,
        Dictionary<Guid, RegistroConfirmacion> Registros);

    private async Task<PlanEnvio> CalcularPlanAsync(ServicioExterno servicio, CancellationToken ct)
    {
        if (!EsServicioEnLinea(servicio))
        {
            throw new ArgumentException($"El medio {servicio} no admite envío automático.", nameof(servicio));
        }

        IReadOnlyList<Qso> todos = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<RegistroConfirmacion> existentes = await _repositorioConfirmaciones.ObtenerPorServicioAsync(servicio, ct).ConfigureAwait(false);
        Dictionary<Guid, RegistroConfirmacion> registros = existentes.ToDictionary(r => r.QsoId);

        HashSet<Guid> yaEnviados = registros.Values
            .Where(r => r.Estado is EstadoConfirmacion.Enviado or EstadoConfirmacion.Confirmado)
            .Select(r => r.QsoId)
            .ToHashSet();

        List<Qso> pendientes = todos.Where(q => !yaEnviados.Contains(q.Id)).ToList();
        List<Qso> referencia = todos.Where(q => yaEnviados.Contains(q.Id)).ToList();

        ResultadoValidacionEnvio validacion = ValidadorContactosEnvio.Validar(
            pendientes,
            referencia,
            servicio,
            _configuracionLoTW,
            _tiempo.GetUtcNow(),
            TimeSpan.FromMinutes(Math.Max(0, _ajustes.ToleranciaDuplicadosMinutos)));

        Dictionary<string, int> porIndicativo = validacion.Validos
            .GroupBy(q => q.IndicativoPropio.Valor, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        VistaPreviaEnvio vista = new(
            servicio,
            todos.Count,
            yaEnviados.Count,
            validacion.Validos.Select(q => q.Id).ToList(),
            validacion.Incidencias,
            porIndicativo);

        return new PlanEnvio(vista, validacion.Validos, registros);
    }

    private async Task<RegistroConfirmacion> ObtenerOCrearAsync(
        Dictionary<Guid, RegistroConfirmacion> registros,
        Guid qsoId,
        ServicioExterno servicio,
        CancellationToken ct)
    {
        if (registros.TryGetValue(qsoId, out RegistroConfirmacion? existente))
        {
            return existente;
        }

        RegistroConfirmacion nuevo = RegistroConfirmacion.Crear(qsoId, servicio);
        await _repositorioConfirmaciones.AgregarAsync(nuevo, ct).ConfigureAwait(false);
        registros[qsoId] = nuevo;
        return nuevo;
    }

    private static bool EsServicioEnLinea(ServicioExterno servicio)
    {
        return servicio is ServicioExterno.LoTW or ServicioExterno.EQsl or ServicioExterno.ClubLog;
    }

    private static string ComponerMensaje(
        ServicioExterno servicio,
        int enviados,
        int rechazados,
        int pendientes,
        bool pausado,
        string? ultimoMensaje,
        int rechazadosSinDetalle)
    {
        List<string> partes = new() { $"{servicio}: {enviados} enviados, {rechazados} rechazados, {pendientes} pendientes." };

        if (rechazadosSinDetalle > 0)
        {
            partes.Add($"El servicio informó {rechazadosSinDetalle} contactos rechazados sin indicar cuáles; revisa la respuesta del servicio.");
        }

        if (pausado)
        {
            partes.Add("Se pausaron los envíos por fallos repetidos; se reintentará más tarde.");
        }
        else if (pendientes > 0 && !string.IsNullOrWhiteSpace(ultimoMensaje))
        {
            partes.Add($"Motivo: {ultimoMensaje} Los contactos siguen sin enviar y se reintentarán.");
        }
        else if (rechazados > 0 && !string.IsNullOrWhiteSpace(ultimoMensaje) && enviados == 0)
        {
            partes.Add($"Motivo: {ultimoMensaje}");
        }

        return string.Join(" ", partes);
    }

    private static ResumenEnvio Resumen(
        ServicioExterno servicio,
        int enviados,
        int rechazados,
        int pendientes,
        bool pausado,
        bool enCurso,
        string? mensaje,
        IReadOnlyList<IncidenciaEnvio> incidencias)
    {
        return new ResumenEnvio(servicio, enviados, rechazados, pendientes, pausado, enCurso, mensaje, incidencias);
    }
}
