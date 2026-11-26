using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Pruebas;

namespace RadioAficionado.PruebasHardware.Seguridad;

/// <summary>Salida de PTT sobre la que actua el coordinador de la herramienta (el radio por CAT, una linea serie o un controlador propio).</summary>
public interface ISalidaPtt
{
    /// <summary>Nombre del metodo para los informes (cat, dtr, rts, cm108, gpio).</summary>
    string Metodo { get; }

    /// <summary>Activa la transmision.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ActivarAsync(CancellationToken ct);

    /// <summary>Libera la transmision (siempre es seguro llamarlo).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task LiberarAsync(CancellationToken ct);
}

/// <summary>PTT por el radio: orden CAT, linea DTR o linea RTS.</summary>
public sealed class SalidaPttRig : ISalidaPtt
{
    private readonly IControlRig _rig;
    private readonly MetodoPttPerfil _metodo;

    /// <summary>Crea la salida.</summary>
    /// <param name="rig">Control del radio.</param>
    /// <param name="metodo">Cat, Dtr o Rts.</param>
    public SalidaPttRig(IControlRig rig, MetodoPttPerfil metodo)
    {
        _rig = rig ?? throw new ArgumentNullException(nameof(rig));
        _metodo = metodo;
    }

    /// <inheritdoc />
    public string Metodo => _metodo.ToString().ToLowerInvariant();

    /// <inheritdoc />
    public Task ActivarAsync(CancellationToken ct) => Poner(true, ct);

    /// <inheritdoc />
    public Task LiberarAsync(CancellationToken ct) => Poner(false, ct);

    private Task Poner(bool activar, CancellationToken ct) => _metodo switch
    {
        MetodoPttPerfil.Dtr => _rig.CambiarPttDtrAsync(activar, ct),
        MetodoPttPerfil.Rts => _rig.CambiarPttRtsAsync(activar, ct),
        _ => _rig.CambiarPttAsync(activar, ct)
    };
}

/// <summary>PTT por un controlador propio (tarjeta CM108 o pin de placa).</summary>
public sealed class SalidaPttControlador : ISalidaPtt
{
    private readonly IControladorPtt _controlador;

    /// <summary>Crea la salida.</summary>
    /// <param name="controlador">Controlador de PTT.</param>
    /// <param name="metodo">Nombre del metodo.</param>
    public SalidaPttControlador(IControladorPtt controlador, string metodo)
    {
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
        Metodo = metodo;
    }

    /// <inheritdoc />
    public string Metodo { get; }

    /// <inheritdoc />
    public async Task ActivarAsync(CancellationToken ct)
    {
        await _controlador.PonerEnReposoAsync(ct).ConfigureAwait(false);
        await _controlador.ActivarAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task LiberarAsync(CancellationToken ct) => _controlador.LiberarAsync(ct);
}

/// <summary>
/// Coordinador de PTT minimo de la herramienta: un unico titular, limite de tiempo, liberacion al perder el latido y orden de soltar
/// siempre enviada. Implementa <see cref="ICoordinadorPtt"/> porque el real vive en el Servicio (dueno del hardware) y la herramienta no
/// lo referencia; asi toda transmision de prueba pasa por la misma interfaz que usa el producto.
/// </summary>
/// <remarks>
/// El limite por defecto es el del producto (180 s); la prueba HW-PTT-06 lo baja a 10 s con <see cref="Configurar"/> y lo restaura.
/// </remarks>
public sealed class CoordinadorPttDePrueba : ICoordinadorPtt
{
    private static readonly TimeSpan _intervalo = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan _sinLatido = TimeSpan.FromSeconds(2);

    private readonly ISalidaPtt _salida;
    private readonly IReloj _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private CancellationTokenSource? _vigilancia;
    private TimeSpan _inicio;
    private TimeSpan _ultimoLatido;
    private bool _exigirLatido;
    private string? _titular;
    private volatile bool _transmitiendo;

    /// <summary>Crea el coordinador.</summary>
    /// <param name="salida">Salida de PTT.</param>
    /// <param name="reloj">Reloj de la herramienta.</param>
    /// <param name="limite">Limite de transmision continua (180 s si es null).</param>
    public CoordinadorPttDePrueba(ISalidaPtt salida, IReloj reloj, TimeSpan? limite = null)
    {
        _salida = salida ?? throw new ArgumentNullException(nameof(salida));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        LimiteTransmision = limite ?? TimeSpan.FromSeconds(ConfiguracionPtt.LimiteMaximoSegundos);
    }

    /// <inheritdoc />
    public TimeSpan LimiteTransmision { get; private set; }

    /// <inheritdoc />
    public bool Bloqueado { get; private set; }

    /// <inheritdoc />
    public EstadoArranquePtt EstadoArranque { get; private set; } = EstadoArranquePtt.Listo;

    /// <inheritdoc />
    public string? Titular => _titular;

    /// <inheritdoc />
    public bool Transmitiendo => _transmitiendo;

    /// <inheritdoc />
    public event EventHandler<AvisoPtt>? AvisoEmitido;

    /// <inheritdoc />
    public event EventHandler<LiberacionPtt>? PttLiberado;

    /// <inheritdoc />
    public void Vincular(IControlRig? control)
    {
        // La salida se fija en la construccion: no hay nada que vincular.
    }

    /// <inheritdoc />
    public async Task<RespuestaPtt> ActivarAsync(string clienteId, bool exigirLatido = false, CancellationToken ct = default)
    {
        if (Bloqueado)
        {
            return new RespuestaPtt(ResultadoPtt.Bloqueado, _titular, "bloqueado");
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_titular is not null)
            {
                return _titular == clienteId
                    ? new RespuestaPtt(ResultadoPtt.YaEsTitular, _titular, string.Empty)
                    : new RespuestaPtt(ResultadoPtt.OcupadoPorOtro, _titular, "ocupado");
            }

            try
            {
                await _salida.ActivarAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await IntentarLiberarSalidaAsync().ConfigureAwait(false);
                return new RespuestaPtt(ResultadoPtt.Error, null, ex.Message);
            }
            catch (OperationCanceledException)
            {
                await IntentarLiberarSalidaAsync().ConfigureAwait(false);
                throw;
            }

            _titular = clienteId;
            _transmitiendo = true;
            _inicio = _reloj.Transcurrido;
            _ultimoLatido = _inicio;
            _exigirLatido = exigirLatido;
            IniciarVigilancia();
            return new RespuestaPtt(ResultadoPtt.Hecho, clienteId, string.Empty);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task<RespuestaPtt> LiberarAsync(string clienteId, bool forzar = false, CancellationToken ct = default)
    {
        if (_titular is not null && _titular != clienteId && !forzar)
        {
            return new RespuestaPtt(ResultadoPtt.OcupadoPorOtro, _titular, "ocupado");
        }

        bool ok = await LiberarInternoAsync(MotivoLiberacionPtt.Solicitada).ConfigureAwait(false);
        return ok
            ? new RespuestaPtt(ResultadoPtt.Hecho, null, string.Empty)
            : new RespuestaPtt(ResultadoPtt.Error, null, "No se pudo liberar el PTT");
    }

    /// <inheritdoc />
    public void RegistrarLatido(string clienteId)
    {
        if (_titular == clienteId)
        {
            _ultimoLatido = _reloj.Transcurrido;
        }
    }

    /// <inheritdoc />
    public async Task ClienteDesconectadoAsync(string clienteId, CancellationToken ct = default)
    {
        if (_titular == clienteId)
        {
            await LiberarInternoAsync(MotivoLiberacionPtt.TitularDesconectado).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void Configurar(ConfiguracionPtt configuracion, MetodoPttPerfil metodo)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        int segundos = Math.Clamp(configuracion.LimiteSegundos, ConfiguracionPtt.LimiteMinimoSegundos, ConfiguracionPtt.LimiteMaximoSegundos);
        LimiteTransmision = TimeSpan.FromSeconds(segundos);
    }

    /// <inheritdoc />
    public async Task EstablecerBloqueoAsync(bool bloqueado, string origen, CancellationToken ct = default)
    {
        Bloqueado = bloqueado;
        if (bloqueado)
        {
            await LiberarInternoAsync(MotivoLiberacionPtt.Bloqueo).ConfigureAwait(false);
        }

        AvisoEmitido?.Invoke(this, new AvisoPtt(TipoAvisoPtt.Bloqueo, origen, null, bloqueado ? "bloqueado" : "desbloqueado"));
    }

    /// <inheritdoc />
    public async Task LiberarTodoAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default)
    {
        await LiberarInternoAsync(motivo).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DispositivoDesconectadoAsync(string detalle, CancellationToken ct = default)
    {
        _transmitiendo = false;
        _titular = null;
        DetenerVigilancia();
        AvisoEmitido?.Invoke(this, new AvisoPtt(TipoAvisoPtt.DispositivoDesconectado, string.Empty, null, detalle));
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void RegistrarArranque(bool correcto, string detalle)
    {
        EstadoArranque = correcto ? EstadoArranquePtt.Listo : EstadoArranquePtt.Fallido;
    }

    /// <inheritdoc />
    public void ConfirmarArranque() => EstadoArranque = EstadoArranquePtt.Listo;

    /// <inheritdoc />
    public async Task LiberarRemotosAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default)
    {
        if (_titular is not null && (_titular.StartsWith("web:", StringComparison.Ordinal) || _titular.StartsWith("movil:", StringComparison.Ordinal)))
        {
            await LiberarInternoAsync(motivo).ConfigureAwait(false);
        }
    }

    private void IniciarVigilancia()
    {
        DetenerVigilancia();
        CancellationTokenSource cts = new();
        _vigilancia = cts;
        _ = Task.Run(() => VigilarAsync(cts.Token));
    }

    private void DetenerVigilancia()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _vigilancia, null);
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private async Task VigilarAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _reloj.EsperarAsync(_intervalo, ct).ConfigureAwait(false);
                if (_titular is null)
                {
                    return;
                }

                TimeSpan ahora = _reloj.Transcurrido;
                if (ahora - _inicio >= LimiteTransmision)
                {
                    await LiberarInternoAsync(MotivoLiberacionPtt.LimiteDeTiempo).ConfigureAwait(false);
                    return;
                }

                if (_exigirLatido && ahora - _ultimoLatido > _sinLatido)
                {
                    await LiberarInternoAsync(MotivoLiberacionPtt.SinLatido).ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Vigilancia detenida: el PTT ya se libero por otro camino.
        }
    }

    private async Task<bool> IntentarLiberarSalidaAsync()
    {
        try
        {
            await _salida.LiberarAsync(CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task<bool> LiberarInternoAsync(MotivoLiberacionPtt motivo)
    {
        await _candado.WaitAsync().ConfigureAwait(false);
        try
        {
            string? cliente = _titular;
            TimeSpan duracion = cliente is null ? TimeSpan.Zero : _reloj.Transcurrido - _inicio;
            bool liberada = await IntentarLiberarSalidaAsync().ConfigureAwait(false);
            if (liberada)
            {
                _titular = null;
                _transmitiendo = false;
                DetenerVigilancia();
                if (cliente is not null)
                {
                    PttLiberado?.Invoke(this, new LiberacionPtt(cliente, motivo, duracion));
                }
            }

            return liberada;
        }
        finally
        {
            _candado.Release();
        }
    }
}

/// <summary>Resultado de una ejecucion protegida de transmision.</summary>
/// <param name="Activada">True si el coordinador concedio el PTT.</param>
/// <param name="Liberada">True si al terminar el PTT esta liberado (siempre debe serlo).</param>
/// <param name="Transmitido">Tiempo (virtual) que estuvo transmitiendo.</param>
/// <param name="Cancelada">True si se cancelo a medias.</param>
/// <param name="Error">Mensaje de error si algo fallo.</param>
public sealed record ResultadoTransmision(bool Activada, bool Liberada, TimeSpan Transmitido, bool Cancelada, string? Error);

/// <summary>
/// Guardia de transmision: unica puerta por la que la herramienta transmite. Limita la duracion (2 s por defecto, 12 s como maximo
/// absoluto en las tres excepciones), libera en <c>finally</c> y verifica la liberacion, incluso si la prueba falla o se cancela.
/// </summary>
public static class GuardiaTransmision
{
    /// <summary>Duracion normal de una prueba de transmision.</summary>
    public const double DuracionPorDefectoSegundos = 2.0;

    /// <summary>Tope duro de cualquier prueba (las excepciones confirmadas).</summary>
    public const double TopeDuroSegundos = 12.0;

    /// <summary>Calcula la duracion efectiva: nunca mas que el tope de la prueba ni que el tope duro.</summary>
    /// <param name="pedida">Duracion pedida.</param>
    /// <param name="topeSegundos">Tope de la prueba.</param>
    /// <returns>Duracion efectiva.</returns>
    public static TimeSpan DuracionEfectiva(TimeSpan pedida, double topeSegundos)
    {
        double tope = Math.Min(Math.Max(topeSegundos, 0.1), TopeDuroSegundos);
        double segundos = Math.Min(pedida.TotalSeconds, tope);
        return TimeSpan.FromSeconds(Math.Max(0, segundos));
    }

    /// <summary>Transmite durante un tiempo acotado y libera siempre.</summary>
    /// <param name="ptt">Coordinador de PTT (toda transmision pasa por <see cref="ICoordinadorPtt"/>).</param>
    /// <param name="clienteId">Identificador de cliente.</param>
    /// <param name="duracion">Duracion pedida (se acota).</param>
    /// <param name="topeSegundos">Tope de la prueba (2 o 12).</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="durante">Trabajo opcional mientras se transmite (por ejemplo leer SWR); se cancela al cumplirse la duracion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con la verificacion de liberacion.</returns>
    public static async Task<ResultadoTransmision> EjecutarAsync(
        ICoordinadorPtt ptt,
        string clienteId,
        TimeSpan duracion,
        double topeSegundos,
        IReloj reloj,
        Func<CancellationToken, Task>? durante,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ptt);
        ArgumentNullException.ThrowIfNull(reloj);

        TimeSpan efectiva = DuracionEfectiva(duracion, topeSegundos);
        bool activada = false;
        bool cancelada = false;
        string? error = null;
        TimeSpan inicio = reloj.Transcurrido;

        try
        {
            RespuestaPtt respuesta = await ptt.ActivarAsync(clienteId, false, ct).ConfigureAwait(false);
            if (!respuesta.Exito)
            {
                return new ResultadoTransmision(false, !ptt.Transmitiendo, TimeSpan.Zero, false, $"PTT no concedido: {respuesta.Resultado} {respuesta.Motivo}".Trim());
            }

            activada = true;
            inicio = reloj.Transcurrido;

            using CancellationTokenSource enlazada = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task trabajo = durante is null ? Task.CompletedTask : durante(enlazada.Token);
            await reloj.EsperarAsync(efectiva, ct).ConfigureAwait(false);
            await enlazada.CancelAsync().ConfigureAwait(false);
            try
            {
                await trabajo.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // El trabajo se cancelo al cumplirse la duracion: es lo previsto.
            }
        }
        catch (OperationCanceledException)
        {
            cancelada = true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        finally
        {
            await LiberarConGarantiaAsync(ptt, clienteId).ConfigureAwait(false);
        }

        TimeSpan transmitido = activada ? reloj.Transcurrido - inicio : TimeSpan.Zero;
        return new ResultadoTransmision(activada, !ptt.Transmitiendo, transmitido, cancelada, error);
    }

    /// <summary>Libera el PTT con hasta tres intentos y, si sigue activo, una liberacion forzada de seguridad.</summary>
    /// <param name="ptt">Coordinador.</param>
    /// <param name="clienteId">Cliente.</param>
    /// <returns>Tarea.</returns>
    public static async Task LiberarConGarantiaAsync(ICoordinadorPtt ptt, string clienteId)
    {
        for (int intento = 0; intento < 3; intento++)
        {
            try
            {
                RespuestaPtt r = await ptt.LiberarAsync(clienteId, true, CancellationToken.None).ConfigureAwait(false);
                if (r.Exito && !ptt.Transmitiendo)
                {
                    return;
                }
            }
            catch (Exception)
            {
                // Se reintenta: soltar siempre es seguro.
            }
        }

        try
        {
            await ptt.LiberarTodoAsync(MotivoLiberacionPtt.Forzada, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Ultimo recurso agotado: el resultado informara de que no quedo liberado.
        }
    }
}

/// <summary>Decision sobre una prueba que transmite.</summary>
/// <param name="Autorizada">True si se puede transmitir.</param>
/// <param name="EstadoSiNo">Estado a registrar si no se autoriza.</param>
/// <param name="Motivo">Motivo (para la nota).</param>
public sealed record DecisionTransmision(bool Autorizada, EstadoPrueba EstadoSiNo, string Motivo);

/// <summary>
/// Permiso de transmision: orden explicita (<c>--transmitir</c>), variable de entorno <c>RA_HW_PERMITIR_TX=SI</c> (salvo en simulado),
/// aviso de carga artificial y de licencia, y confirmacion escrita (doble en las excepciones de duracion).
/// </summary>
public static class PermisoTransmision
{
    /// <summary>Variable de entorno que permite transmitir.</summary>
    public const string VariablePermiso = "RA_HW_PERMITIR_TX";

    /// <summary>Frase de confirmacion segun el idioma.</summary>
    /// <param name="idioma">es o en.</param>
    /// <returns>Frase que hay que escribir.</returns>
    public static string FraseConfirmacion(string idioma) => idioma == "en" ? "TRANSMIT" : "TRANSMITIR";

    /// <summary>Frase de la segunda confirmacion.</summary>
    /// <param name="idioma">es o en.</param>
    /// <returns>Frase que hay que escribir.</returns>
    public static string FraseAdicional(string idioma) => idioma == "en" ? "I CONFIRM" : "CONFIRMO";

    /// <summary>Solicita el permiso de transmision para una prueba.</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="definicion">Prueba que va a transmitir.</param>
    /// <returns>Decision.</returns>
    public static DecisionTransmision Solicitar(ContextoPruebas ctx, DefinicionPrueba definicion)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(definicion);

        if (ctx.SoloLectura)
        {
            return new DecisionTransmision(false, EstadoPrueba.NoProbada, ctx.T("tx.solo_lectura"));
        }

        if (!ctx.OrdenTransmitir)
        {
            return new DecisionTransmision(false, EstadoPrueba.NoProbada, ctx.T("tx.sin_orden"));
        }

        if (!ctx.Simulado && !string.Equals(ctx.LeerEntorno(VariablePermiso)?.Trim(), "SI", StringComparison.OrdinalIgnoreCase))
        {
            return new DecisionTransmision(false, EstadoPrueba.Cancelada, ctx.T("tx.sin_variable", VariablePermiso));
        }

        string frase = FraseConfirmacion(ctx.Traductor.Idioma);
        ctx.Interactor.Mostrar(ctx.T("tx.aviso", definicion.Id, Estadistica.Formato(definicion.TopeTransmisionSegundos, 0)));
        string? escrito = ctx.Interactor.Preguntar(ctx.T("tx.pedir_frase", frase), TipoPregunta.Confirmacion, frase);
        if (!Coincide(escrito, frase))
        {
            return new DecisionTransmision(false, EstadoPrueba.Cancelada, ctx.T("tx.cancelada_usuario"));
        }

        if (definicion.ConfirmacionAdicional)
        {
            string adicional = FraseAdicional(ctx.Traductor.Idioma);
            ctx.Interactor.Mostrar(ctx.T("tx.aviso_extra", Estadistica.Formato(definicion.TopeTransmisionSegundos, 0)));
            string? segundo = ctx.Interactor.Preguntar(ctx.T("tx.pedir_frase", adicional), TipoPregunta.Confirmacion, adicional);
            if (!Coincide(segundo, adicional))
            {
                return new DecisionTransmision(false, EstadoPrueba.Cancelada, ctx.T("tx.cancelada_usuario"));
            }
        }

        return new DecisionTransmision(true, EstadoPrueba.Superada, string.Empty);
    }

    private static bool Coincide(string? escrito, string frase)
        => escrito is not null && string.Equals(escrito.Trim(), frase, StringComparison.OrdinalIgnoreCase);
}
