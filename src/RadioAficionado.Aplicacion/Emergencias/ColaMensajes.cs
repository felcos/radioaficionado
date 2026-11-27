using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>Estado de un canal para la pantalla.</summary>
/// <param name="Id">Identificador del canal.</param>
/// <param name="Tipo">Automatico o manual.</param>
/// <param name="EsReal">Si sale del equipo.</param>
/// <param name="Activo">Si el usuario lo activo en la configuracion.</param>
/// <param name="Disponible">Si se puede usar ahora.</param>
/// <param name="Pausado">Si la cola lo pauso por fallos seguidos.</param>
/// <param name="Causa">Causa si no esta disponible.</param>
/// <param name="Accion">Accion recomendada.</param>
/// <param name="FallosSeguidos">Fallos seguidos.</param>
public sealed record EstadoCanalCola(string Id, TipoCanalEnvio Tipo, bool EsReal, bool Activo, bool Disponible, bool Pausado, string? Causa, string? Accion, int FallosSeguidos);

/// <summary>Resumen de una pasada de la cola.</summary>
/// <param name="Enviados">Mensajes aceptados por un canal en esta pasada.</param>
/// <param name="Entregados">Mensajes confirmados como entregados en esta pasada.</param>
/// <param name="Fallos">Intentos fallidos en esta pasada.</param>
/// <param name="CanalesPausados">Canales que se pausaron en esta pasada.</param>
public sealed record ResultadoPasadaCola(int Enviados, int Entregados, int Fallos, IReadOnlyList<string> CanalesPausados);

/// <summary>Aviso de la cola a la interfaz.</summary>
/// <param name="Tipo"><c>mensaje</c> (cambio de estado), <c>canal</c> (pausa o reanudacion) o <c>cola</c>.</param>
/// <param name="MensajeId">Mensaje afectado, si lo hay.</param>
/// <param name="Canal">Canal afectado, si lo hay.</param>
/// <param name="Codigo">Codigo del suceso (<c>entregado</c>, <c>fallo</c>, <c>canal_pausado</c>...).</param>
public sealed record AvisoCola(string Tipo, Guid? MensajeId, string? Canal, string Codigo);

/// <summary>
/// Cola de mensajes con reenvio. La cola usa SOLA los canales automaticos (Winlink, APRS) y solo cuando estan disponibles; los canales manuales (fichero,
/// impresion, voz) se ofrecen y la entrega la confirma el operador. Un mensaje solo pasa a "entregado" con la confirmacion del canal o del operador, nunca
/// por haberlo intentado. Reintenta con espera creciente y con tope, pausa un canal tras varios fallos seguidos y no pierde nunca un mensaje.
/// </summary>
public sealed class ColaMensajes
{
    private readonly IRepositorioEmergencias _repositorio;
    private readonly ServicioFormularios _formularios;
    private readonly IReadOnlyList<ICanalDeEnvio> _canales;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ColaMensajes>? _logger;
    private readonly object _cerrojo = new();
    private readonly Dictionary<string, (int Fallos, bool Pausado)> _circuitos = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _pasada = new(1, 1);
    private readonly Dictionary<string, long> _reanudadoEn = new(StringComparer.Ordinal);
    private long _secuenciaReanudaciones;
    private long _secuenciaAlIniciarPasada;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, AceptacionSinPersistir> _aceptacionesSinPersistir = new();

    /// <summary>Un mensaje que un canal real YA acepto pero cuyo registro en la base de datos no se pudo completar (se reintenta, nunca se reenvia).</summary>
    private sealed record AceptacionSinPersistir(string Canal, string Referencia, DateTimeOffset Fecha, bool EntregaRegistrada);

    /// <summary>Crea la cola.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="formularios">Servicio de formularios.</param>
    /// <param name="canales">Canales registrados.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro (nunca recibe contenido de mensajes).</param>
    public ColaMensajes(
        IRepositorioEmergencias repositorio,
        ServicioFormularios formularios,
        IEnumerable<ICanalDeEnvio> canales,
        IConfiguracionEmergencias configuracion,
        TimeProvider? reloj = null,
        ILogger<ColaMensajes>? logger = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _formularios = formularios ?? throw new ArgumentNullException(nameof(formularios));
        _canales = (canales ?? throw new ArgumentNullException(nameof(canales))).ToList();
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>Se dispara cuando cambia algo que la interfaz debe refrescar.</summary>
    public event Action<AvisoCola>? Aviso;

    /// <summary>Espera que corresponde tras el fallo numero <paramref name="intentos"/>: base por 2 elevado a (intentos - 1), con tope.</summary>
    /// <param name="intentos">Numero de fallos acumulados en el canal (1 o mas).</param>
    /// <param name="baseSegundos">Espera base.</param>
    /// <param name="maximoSegundos">Espera maxima.</param>
    /// <returns>Espera.</returns>
    public static TimeSpan Espera(int intentos, int baseSegundos, int maximoSegundos)
    {
        int exponente = Math.Clamp(intentos - 1, 0, 20);
        double segundos = Math.Min((double)baseSegundos * Math.Pow(2, exponente), maximoSegundos);
        return TimeSpan.FromSeconds(Math.Max(0, segundos));
    }

    /// <summary>Estado de todos los canales.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Un estado por canal.</returns>
    public async Task<IReadOnlyList<EstadoCanalCola>> EstadoCanalesAsync(CancellationToken ct = default)
    {
        ConfiguracionEmergencias config = _configuracion.Actual;
        List<EstadoCanalCola> lista = new();
        foreach (ICanalDeEnvio canal in _canales)
        {
            bool activo = config.CanalesActivos.TryGetValue(canal.Id, out bool a) && a;
            DisponibilidadCanal disp = await ConsultarSeguroAsync(canal, ct).ConfigureAwait(false);
            (int fallos, bool pausado) = Circuito(canal.Id);
            if (!activo && canal.Tipo == TipoCanalEnvio.Automatico)
            {
                disp = new DisponibilidadCanal(false, "canal_desactivado", "activar_canal");
            }

            lista.Add(new EstadoCanalCola(canal.Id, canal.Tipo, canal.EsReal, activo, disp.Disponible && !pausado, pausado, pausado ? "canal_pausado" : disp.Causa, pausado ? "reanudar_canal" : disp.Accion, fallos));
        }

        return lista;
    }

    /// <summary>Hace una pasada: confirma los mensajes en curso y envia los pendientes por el primer canal automatico disponible.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen.</returns>
    public async Task<ResultadoPasadaCola> ProcesarAsync(CancellationToken ct = default)
    {
        await _pasada.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_cerrojo)
            {
                _secuenciaAlIniciarPasada = _secuenciaReanudaciones;
            }

            int enviados = 0;
            int entregados = 0;
            int fallos = 0;
            List<string> pausados = new();
            ConfiguracionEmergencias config = _configuracion.Actual;

            foreach (Guid id in await _repositorio.ListarIdsPorEstadoAsync(EstadoMensajeEmergencia.Enviando, ct).ConfigureAwait(false))
            {
                (bool entregado, bool fallo) = await ConfirmarEnCursoAsync(id, config, pausados, ct).ConfigureAwait(false);
                entregados += entregado ? 1 : 0;
                fallos += fallo ? 1 : 0;
            }

            List<ICanalDeEnvio> candidatos = new();
            foreach (string idCanal in config.OrdenCanalesAutomaticos)
            {
                ICanalDeEnvio? canal = _canales.FirstOrDefault(c => c.Id == idCanal && c.Tipo == TipoCanalEnvio.Automatico);
                if (canal is null || !(config.CanalesActivos.TryGetValue(canal.Id, out bool activo) && activo) || Circuito(canal.Id).Pausado)
                {
                    continue;
                }

                if ((await ConsultarSeguroAsync(canal, ct).ConfigureAwait(false)).Disponible)
                {
                    candidatos.Add(canal);
                }
            }

            if (candidatos.Count > 0)
            {
                foreach (Guid id in await _repositorio.ListarIdsPorEstadoAsync(EstadoMensajeEmergencia.Pendiente, ct).ConfigureAwait(false))
                {
                    ct.ThrowIfCancellationRequested();
                    (bool aceptado, bool fallo) = await EnviarPendienteAsync(id, candidatos, config, pausados, ct).ConfigureAwait(false);
                    enviados += aceptado ? 1 : 0;
                    fallos += fallo ? 1 : 0;
                }
            }

            return new ResultadoPasadaCola(enviados, entregados, fallos, pausados);
        }
        finally
        {
            _pasada.Release();
        }
    }

    /// <summary>Prepara la salida de un canal manual (paquete de fichero, hoja para imprimir, texto de voz). El mensaje sigue pendiente hasta que el operador lo confirme.</summary>
    /// <param name="mensajeId">Mensaje.</param>
    /// <param name="canalId">Canal manual.</param>
    /// <param name="idioma">Idioma del texto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Salida generada.</returns>
    public async Task<SalidaManual> PrepararSalidaManualAsync(Guid mensajeId, string canalId, string idioma, CancellationToken ct = default)
    {
        ICanalDeEnvio canal = ObtenerCanal(canalId);
        if (canal.Tipo != TipoCanalEnvio.Manual)
        {
            throw new ErrorEmergenciasException("canal_no_manual", "Solo los canales manuales preparan una salida.", canalId);
        }

        (MensajeEmergencia mensaje, DefinicionFormulario? definicion) = await CargarAsync(mensajeId, ct).ConfigureAwait(false);
        string texto = definicion is null ? string.Empty : ServicioFormularios.Formatear(definicion, mensaje, idioma);
        ResultadoEnvioCanal resultado = await canal.EnviarAsync(new SolicitudEnvioCanal(mensaje, definicion, texto, idioma), ct).ConfigureAwait(false);
        if (resultado.Resultado == ResultadoEnvio.Fallo || resultado.Salida is null)
        {
            throw new ErrorEmergenciasException("canal_fallo", "El canal no pudo preparar la salida.", resultado.Motivo);
        }

        await _repositorio.RegistrarEntregaAsync(new EntregaMensaje
        {
            MensajeId = mensaje.Id,
            Canal = canalId,
            Estado = EntregaMensaje.EstadoPreparada,
            Fecha = _reloj.GetUtcNow(),
            Referencia = resultado.Referencia
        }, ct).ConfigureAwait(false);
        return resultado.Salida;
    }

    /// <summary>El operador confirma que entrego el mensaje por un canal manual: pasa a "entregado" y queda marcado como confirmado por el operador.</summary>
    /// <param name="mensajeId">Mensaje.</param>
    /// <param name="canalId">Canal manual por el que se entrego.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task ConfirmarManualAsync(Guid mensajeId, string canalId, CancellationToken ct = default)
    {
        ICanalDeEnvio canal = ObtenerCanal(canalId);
        if (canal.Tipo != TipoCanalEnvio.Manual)
        {
            throw new ErrorEmergenciasException("canal_no_manual", "Solo se confirma a mano la entrega por un canal manual.", canalId);
        }

        // Serializado con la pasada de la cola: sin esto, una pasada que ya cargo el mensaje pisaba el "Entregado" puesto a mano.
        await EsperarPasadaAsync(ct).ConfigureAwait(false);
        try
        {
            await ConfirmarManualSerializadoAsync(mensajeId, canalId, ct).ConfigureAwait(false);
        }
        finally
        {
            _pasada.Release();
        }
    }

    /// <summary>Espera de la accion manual a que termine la pasada de la cola (M7, auditoria 2026-11-27).</summary>
    public TimeSpan EsperaMaximaAccionManual { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Toma el turno de la pasada con un tope: una accion manual del operador no debe quedar bloqueada tras envios por red, ni interbloquearse
    /// si se invoca desde dentro de una pasada (el semaforo no es reentrante). Al agotarse el tope avisa de que la cola esta ocupada.
    /// </summary>
    private async Task EsperarPasadaAsync(CancellationToken ct)
    {
        if (!await _pasada.WaitAsync(EsperaMaximaAccionManual, ct).ConfigureAwait(false))
        {
            throw new ErrorEmergenciasException("cola_ocupada", "La cola esta enviando mensajes; reintenta en unos segundos.");
        }
    }

    private async Task ConfirmarManualSerializadoAsync(Guid mensajeId, string canalId, CancellationToken ct)
    {
        MensajeEmergencia mensaje = await _repositorio.ObtenerMensajeAsync(mensajeId, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Mensaje no encontrado.");
        if (mensaje.Direccion != DireccionMensaje.Saliente || mensaje.Estado is not (EstadoMensajeEmergencia.Pendiente or EstadoMensajeEmergencia.Enviando or EstadoMensajeEmergencia.Fallido))
        {
            throw new ErrorEmergenciasException("estado_invalido", "Este mensaje no esta esperando entrega.", mensaje.Estado.ToString());
        }

        mensaje.Estado = EstadoMensajeEmergencia.Entregado;
        mensaje.ConfirmadoPorOperador = true;
        mensaje.Canal = canalId;
        mensaje.Actualizado = _reloj.GetUtcNow();
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = mensajeId, Canal = canalId, Estado = EntregaMensaje.EstadoConfirmada, Fecha = _reloj.GetUtcNow(), Motivo = "operador" }, ct).ConfigureAwait(false);
        Avisar(new AvisoCola("mensaje", mensajeId, canalId, "entregado"));
    }

    /// <summary>El operador confirma de forma expresa que un mensaje de ejercicio puede salir por un canal real.</summary>
    /// <param name="mensajeId">Mensaje de ejercicio.</param>
    /// <param name="canalId">Canal real.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task ConfirmarEnvioRealDeEjercicioAsync(Guid mensajeId, string canalId, CancellationToken ct = default)
    {
        ICanalDeEnvio canal = ObtenerCanal(canalId);
        MensajeEmergencia mensaje = await _repositorio.ObtenerMensajeAsync(mensajeId, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Mensaje no encontrado.");
        if (!mensaje.Ejercicio || !canal.EsReal)
        {
            throw new ErrorEmergenciasException("confirmacion_innecesaria", "Solo los mensajes de ejercicio por un canal real necesitan esta confirmacion.");
        }

        await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = mensajeId, Canal = canalId, Estado = EntregaMensaje.EstadoEjercicioConfirmado, Fecha = _reloj.GetUtcNow(), Motivo = "operador" }, ct).ConfigureAwait(false);
    }

    /// <summary>Devuelve a la cola un mensaje fallido (los fallos anteriores dejan de contar).</summary>
    /// <param name="mensajeId">Mensaje.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task ReintentarAsync(Guid mensajeId, CancellationToken ct = default)
    {
        // Serializado con la pasada de la cola (ver ConfirmarManualAsync).
        await EsperarPasadaAsync(ct).ConfigureAwait(false);
        try
        {
            await ReintentarSerializadoAsync(mensajeId, ct).ConfigureAwait(false);
        }
        finally
        {
            _pasada.Release();
        }
    }

    private async Task ReintentarSerializadoAsync(Guid mensajeId, CancellationToken ct)
    {
        MensajeEmergencia mensaje = await _repositorio.ObtenerMensajeAsync(mensajeId, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Mensaje no encontrado.");
        if (mensaje.Direccion != DireccionMensaje.Saliente || mensaje.Estado != EstadoMensajeEmergencia.Fallido)
        {
            throw new ErrorEmergenciasException("estado_invalido", "Solo un mensaje fallido se puede reintentar.", mensaje.Estado.ToString());
        }

        mensaje.Estado = EstadoMensajeEmergencia.Pendiente;
        mensaje.Actualizado = _reloj.GetUtcNow();
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = mensajeId, Canal = string.Empty, Estado = EntregaMensaje.EstadoReinicio, Fecha = _reloj.GetUtcNow() }, ct).ConfigureAwait(false);
        Avisar(new AvisoCola("mensaje", mensajeId, null, "reintento"));
    }

    /// <summary>Reanuda un canal que la cola pauso por fallos seguidos.</summary>
    /// <param name="canalId">Canal.</param>
    public void ReanudarCanal(string canalId)
    {
        lock (_cerrojo)
        {
            _circuitos[canalId] = (0, false);
            // Si hay una pasada en curso, sus fallos anteriores a esta orden no deben volver a pausar el canal (actualizacion perdida).
            _reanudadoEn[canalId] = ++_secuenciaReanudaciones;
        }

        Avisar(new AvisoCola("canal", null, canalId, "canal_reanudado"));
    }

    private async Task<(bool Entregado, bool Fallo)> ConfirmarEnCursoAsync(Guid id, ConfiguracionEmergencias config, List<string> pausados, CancellationToken ct)
    {
        MensajeEmergencia? mensaje = await _repositorio.ObtenerMensajeAsync(id, ct).ConfigureAwait(false);
        if (mensaje is null)
        {
            return (false, false);
        }

        if (_aceptacionesSinPersistir.TryGetValue(id, out AceptacionSinPersistir? sinPersistir))
        {
            // El canal ya acepto este mensaje: se completa el registro pendiente, no se trata como referencia perdida.
            await PersistirAceptacionAsync(mensaje, sinPersistir.Canal, sinPersistir.Referencia, sinPersistir.Fecha, config, sinPersistir.EntregaRegistrada).ConfigureAwait(false);
            return (false, false);
        }

        IReadOnlyList<EntregaMensaje> entregas = await _repositorio.ListarEntregasAsync(id, ct).ConfigureAwait(false);
        EntregaMensaje? aceptada = entregas.LastOrDefault(e => e.Estado == EntregaMensaje.EstadoAceptada);
        ICanalDeEnvio? canal = aceptada is null ? null : _canales.FirstOrDefault(c => c.Id == aceptada.Canal);
        if (aceptada is null || canal is null || string.IsNullOrWhiteSpace(aceptada.Referencia))
        {
            // El mensaje pudo haber salido ya: devolverlo a Pendiente lo reenviaria (duplicado de emergencia). Pasa a Fallido y decide el operador.
            await MarcarParaRevisionAsync(mensaje, aceptada?.Canal ?? string.Empty, "referencia_perdida", ct).ConfigureAwait(false);
            return (false, true);
        }

        EstadoEntregaCanal estado;
        try
        {
            estado = await canal.ConfirmarAsync(aceptada.Referencia, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning("El canal {Canal} no pudo confirmar una entrega ({Tipo}).", canal.Id, ex.GetType().Name);
            return await CaducarSiLlevaDemasiadoEnviandoAsync(mensaje, canal.Id, config, ct).ConfigureAwait(false);
        }

        switch (estado)
        {
            case EstadoEntregaCanal.Entregado:
                mensaje.Estado = EstadoMensajeEmergencia.Entregado;
                mensaje.Canal = canal.Id;
                mensaje.ConfirmadoPorOperador = false;
                mensaje.Actualizado = _reloj.GetUtcNow();
                await _repositorio.ActualizarMensajeAsync(mensaje, config.CifrarContenido, ct).ConfigureAwait(false);
                await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = id, Canal = canal.Id, Estado = EntregaMensaje.EstadoConfirmada, Fecha = _reloj.GetUtcNow(), Referencia = aceptada.Referencia }, ct).ConfigureAwait(false);
                Avisar(new AvisoCola("mensaje", id, canal.Id, "entregado"));
                return (true, false);
            case EstadoEntregaCanal.Desconocido when canal.EsReal:
                // Mismo criterio: en un canal real no se reenvia sin que el operador lo decida.
                await MarcarParaRevisionAsync(mensaje, canal.Id, "referencia_desconocida", ct).ConfigureAwait(false);
                return (false, true);
            case EstadoEntregaCanal.Fallido:
            case EstadoEntregaCanal.Desconocido:
                await RegistrarFalloAsync(mensaje, canal.Id, estado == EstadoEntregaCanal.Fallido ? "entrega_fallida" : "referencia_desconocida", entregas, config, pausados, ct).ConfigureAwait(false);
                return (false, true);
            default:
                return await CaducarSiLlevaDemasiadoEnviandoAsync(mensaje, canal.Id, config, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Un mensaje que lleva mas del tiempo maximo en "enviando" sin que el canal lo resuelva pasa a Fallido con aviso (no se reenvia solo: pudo haber salido).
    /// </summary>
    private async Task<(bool Entregado, bool Fallo)> CaducarSiLlevaDemasiadoEnviandoAsync(MensajeEmergencia mensaje, string canalId, ConfiguracionEmergencias config, CancellationToken ct)
    {
        TimeSpan maximo = TimeSpan.FromSeconds(Math.Max(1, config.TiempoMaximoEnviandoSegundos));
        if (_reloj.GetUtcNow() - mensaje.Actualizado < maximo)
        {
            return (false, false);
        }

        await MarcarParaRevisionAsync(mensaje, canalId, "enviando_caducado", ct).ConfigureAwait(false);
        return (false, true);
    }

    private async Task<(bool Aceptado, bool Fallo)> EnviarPendienteAsync(Guid id, List<ICanalDeEnvio> candidatos, ConfiguracionEmergencias config, List<string> pausados, CancellationToken ct)
    {
        MensajeEmergencia? mensaje = await _repositorio.ObtenerMensajeAsync(id, ct).ConfigureAwait(false);
        if (mensaje is null || mensaje.Direccion != DireccionMensaje.Saliente || mensaje.Estado != EstadoMensajeEmergencia.Pendiente || mensaje.ContenidoIlegible)
        {
            return (false, false);
        }

        if (_aceptacionesSinPersistir.TryGetValue(id, out AceptacionSinPersistir? sinPersistir))
        {
            await PersistirAceptacionAsync(mensaje, sinPersistir.Canal, sinPersistir.Referencia, sinPersistir.Fecha, config, sinPersistir.EntregaRegistrada).ConfigureAwait(false);
            return (false, false);
        }

        IReadOnlyList<EntregaMensaje> entregas = await _repositorio.ListarEntregasAsync(id, ct).ConfigureAwait(false);
        EntregaMensaje? aceptadaSinResolver = AceptadaSinResolver(entregas);
        if (aceptadaSinResolver is not null)
        {
            // Un canal ya acepto este mensaje pero el cambio de estado no llego a guardarse: se repara el estado y NO se reenvia.
            await PersistirAceptacionAsync(mensaje, aceptadaSinResolver.Canal, aceptadaSinResolver.Referencia ?? string.Empty, aceptadaSinResolver.Fecha, config, true).ConfigureAwait(false);
            return (false, false);
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        foreach (ICanalDeEnvio canal in candidatos)
        {
            if (Circuito(canal.Id).Pausado)
            {
                continue;
            }

            if (mensaje.Ejercicio && canal.EsReal && !entregas.Any(e => e.Canal == canal.Id && e.Estado == EntregaMensaje.EstadoEjercicioConfirmado))
            {
                continue;
            }

            EntregaMensaje? ultimoFallo = entregas.LastOrDefault(e => e.Canal == canal.Id && e.Estado == EntregaMensaje.EstadoFallo && DespuesDelReinicio(entregas, e));
            if (ultimoFallo is not null && ahora < ultimoFallo.Fecha + Espera(ultimoFallo.Intentos, config.ReintentoBaseSegundos, config.ReintentoMaximoSegundos))
            {
                continue;
            }

            FormularioGuardado? formulario = await _formularios.ObtenerAsync(mensaje.FormularioCodigo, ct).ConfigureAwait(false);
            string texto = formulario is null ? string.Empty : ServicioFormularios.Formatear(formulario.Definicion, mensaje, "es");
            ResultadoEnvioCanal resultado;
            try
            {
                resultado = await canal.EnviarAsync(new SolicitudEnvioCanal(mensaje, formulario?.Definicion, texto, "es"), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogWarning("El canal {Canal} lanzo una excepcion al enviar ({Tipo}).", canal.Id, ex.GetType().Name);
                resultado = new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "excepcion_canal");
            }

            if (resultado.Resultado == ResultadoEnvio.Aceptado && !string.IsNullOrWhiteSpace(resultado.Referencia))
            {
                lock (_cerrojo)
                {
                    _circuitos[canal.Id] = (0, false);
                }

                // El canal ya lo acepto: primero se registra la entrega Aceptada (con la referencia) y despues el estado, sin la cancelacion
                // del llamante y con reintentos; si no se puede guardar, queda en memoria y se completa en la siguiente pasada. Nunca se reenvia.
                await PersistirAceptacionAsync(mensaje, canal.Id, resultado.Referencia, ahora, config, false).ConfigureAwait(false);
                return (true, false);
            }

            await RegistrarFalloAsync(mensaje, canal.Id, resultado.Motivo ?? "fallo_canal", entregas, config, pausados, ct).ConfigureAwait(false);
            return (false, true);
        }

        return (false, false);
    }

    /// <summary>Entrega Aceptada que ningun fallo, reinicio ni confirmacion posterior ha resuelto todavia (el canal lo acepto y nadie lo dio por entregado ni fallido).</summary>
    private static EntregaMensaje? AceptadaSinResolver(IReadOnlyList<EntregaMensaje> entregas)
    {
        for (int i = entregas.Count - 1; i >= 0; i--)
        {
            string estado = entregas[i].Estado;
            if (estado == EntregaMensaje.EstadoAceptada)
            {
                return entregas[i];
            }

            if (estado == EntregaMensaje.EstadoFallo || estado == EntregaMensaje.EstadoReinicio || estado == EntregaMensaje.EstadoConfirmada)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Guarda que un canal real acepto el mensaje: primero la entrega Aceptada y despues el estado Enviando, con reintentos y sin la cancelacion
    /// del llamante (el mensaje ya salio). Si no se consigue, se recuerda en memoria para completarlo despues sin reenviar.
    /// </summary>
    private async Task<bool> PersistirAceptacionAsync(MensajeEmergencia mensaje, string canalId, string referencia, DateTimeOffset fecha, ConfiguracionEmergencias config, bool entregaRegistrada)
    {
        const int Intentos = 3;
        bool entregaOk = entregaRegistrada;
        for (int intento = 1; intento <= Intentos; intento++)
        {
            try
            {
                if (!entregaOk)
                {
                    await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = mensaje.Id, Canal = canalId, Estado = EntregaMensaje.EstadoAceptada, Fecha = fecha, Referencia = referencia }, CancellationToken.None).ConfigureAwait(false);
                    entregaOk = true;
                }

                mensaje.Estado = EstadoMensajeEmergencia.Enviando;
                mensaje.Canal = canalId;
                mensaje.Actualizado = fecha;
                await _repositorio.ActualizarMensajeAsync(mensaje, config.CifrarContenido, CancellationToken.None).ConfigureAwait(false);
                _aceptacionesSinPersistir.TryRemove(mensaje.Id, out _);
                Avisar(new AvisoCola("mensaje", mensaje.Id, canalId, "enviando"));
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogError("No se pudo registrar que el canal {Canal} acepto un mensaje (intento {Intento} de {Total}, {Tipo}).", canalId, intento, Intentos, ex.GetType().Name);
            }
        }

        _aceptacionesSinPersistir[mensaje.Id] = new AceptacionSinPersistir(canalId, referencia, fecha, entregaOk);
        return false;
    }

    /// <summary>Pasa a Fallido (sin devolverlo a la cola) un mensaje que pudo haber salido, para que lo decida el operador.</summary>
    private async Task MarcarParaRevisionAsync(MensajeEmergencia mensaje, string canalId, string motivo, CancellationToken ct)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = mensaje.Id, Canal = canalId, Estado = EntregaMensaje.EstadoFallo, Intentos = 1, Fecha = ahora, Motivo = motivo }, ct).ConfigureAwait(false);
        mensaje.Estado = EstadoMensajeEmergencia.Fallido;
        mensaje.Actualizado = ahora;
        await _repositorio.ActualizarMensajeAsync(mensaje, _configuracion.Actual.CifrarContenido, ct).ConfigureAwait(false);
        _logger?.LogWarning("Un mensaje en curso paso a Fallido ({Motivo}): pudo haber salido y no se reenvia solo.", motivo);
        Avisar(new AvisoCola("mensaje", mensaje.Id, canalId, "fallido"));
    }

    private async Task RegistrarFalloAsync(MensajeEmergencia mensaje, string canalId, string motivo, IReadOnlyList<EntregaMensaje> entregas, ConfiguracionEmergencias config, List<string> pausados, CancellationToken ct)
    {
        int fallosCanal = entregas.Count(e => e.Canal == canalId && e.Estado == EntregaMensaje.EstadoFallo && DespuesDelReinicio(entregas, e)) + 1;
        int fallosTotales = entregas.Count(e => e.Estado == EntregaMensaje.EstadoFallo && DespuesDelReinicio(entregas, e)) + 1;
        DateTimeOffset ahora = _reloj.GetUtcNow();
        await _repositorio.RegistrarEntregaAsync(new EntregaMensaje { MensajeId = mensaje.Id, Canal = canalId, Estado = EntregaMensaje.EstadoFallo, Intentos = fallosCanal, Fecha = ahora, Motivo = motivo }, ct).ConfigureAwait(false);
        mensaje.Estado = fallosTotales >= config.MaximoReintentos ? EstadoMensajeEmergencia.Fallido : EstadoMensajeEmergencia.Pendiente;
        mensaje.Actualizado = ahora;
        await _repositorio.ActualizarMensajeAsync(mensaje, config.CifrarContenido, ct).ConfigureAwait(false);
        Avisar(new AvisoCola("mensaje", mensaje.Id, canalId, mensaje.Estado == EstadoMensajeEmergencia.Fallido ? "fallido" : "fallo"));

        if (string.IsNullOrWhiteSpace(canalId))
        {
            return;
        }

        bool pausar = false;
        lock (_cerrojo)
        {
            if (_reanudadoEn.TryGetValue(canalId, out long reanudado) && reanudado > _secuenciaAlIniciarPasada)
            {
                // El operador reanudo el canal despues de empezar esta pasada: este fallo ya no cuenta para el circuito.
                return;
            }

            (int fallos, bool pausado) = _circuitos.TryGetValue(canalId, out (int Fallos, bool Pausado) c) ? c : (0, false);
            fallos++;
            if (!pausado && fallos >= config.FallosParaPausar)
            {
                pausado = true;
                pausar = true;
            }

            _circuitos[canalId] = (fallos, pausado);
        }

        if (pausar)
        {
            pausados.Add(canalId);
            _logger?.LogWarning("El canal {Canal} se pauso tras {Fallos} fallos seguidos.", canalId, config.FallosParaPausar);
            Avisar(new AvisoCola("canal", null, canalId, "canal_pausado"));
        }
    }

    private static bool DespuesDelReinicio(IReadOnlyList<EntregaMensaje> entregas, EntregaMensaje entrega)
    {
        int ultimoReinicio = -1;
        for (int i = 0; i < entregas.Count; i++)
        {
            if (entregas[i].Estado == EntregaMensaje.EstadoReinicio)
            {
                ultimoReinicio = i;
            }
        }

        int posicion = -1;
        for (int i = 0; i < entregas.Count; i++)
        {
            if (ReferenceEquals(entregas[i], entrega) || entregas[i].Id == entrega.Id)
            {
                posicion = i;
                break;
            }
        }

        return posicion > ultimoReinicio;
    }

    private async Task<(MensajeEmergencia Mensaje, DefinicionFormulario? Definicion)> CargarAsync(Guid id, CancellationToken ct)
    {
        MensajeEmergencia mensaje = await _repositorio.ObtenerMensajeAsync(id, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Mensaje no encontrado.");
        if (mensaje.ContenidoIlegible)
        {
            throw new ErrorEmergenciasException("contenido_ilegible", "El contenido no se puede leer (clave de cifrado ausente).");
        }

        FormularioGuardado? formulario = await _formularios.ObtenerAsync(mensaje.FormularioCodigo, ct).ConfigureAwait(false);
        return (mensaje, formulario?.Definicion);
    }

    private ICanalDeEnvio ObtenerCanal(string canalId)
    {
        return _canales.FirstOrDefault(c => string.Equals(c.Id, canalId, StringComparison.Ordinal))
            ?? throw new ErrorEmergenciasException("canal_desconocido", "Canal desconocido.", canalId);
    }

    private (int Fallos, bool Pausado) Circuito(string canalId)
    {
        lock (_cerrojo)
        {
            return _circuitos.TryGetValue(canalId, out (int Fallos, bool Pausado) c) ? c : (0, false);
        }
    }

    private static async Task<DisponibilidadCanal> ConsultarSeguroAsync(ICanalDeEnvio canal, CancellationToken ct)
    {
        try
        {
            return await canal.ConsultarDisponibilidadAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new DisponibilidadCanal(false, "canal_con_error", "reintentar_mas_tarde");
        }
    }

    private void Avisar(AvisoCola aviso)
    {
        try
        {
            Aviso?.Invoke(aviso);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogDebug("Un suscriptor del aviso de la cola fallo ({Tipo}).", ex.GetType().Name);
        }
    }
}
