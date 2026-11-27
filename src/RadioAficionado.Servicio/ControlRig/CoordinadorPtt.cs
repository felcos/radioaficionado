using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Opciones del coordinador de PTT.
/// </summary>
/// <param name="Limite">Limite maximo de transmision continua (180 s por defecto).</param>
/// <param name="IntervaloVigilancia">Cada cuanto se comprueba el limite y los latidos (1 s por defecto).</param>
/// <param name="TiempoSinLatido">Tiempo sin latido tras el cual se libera el PTT de un cliente remoto (2 s por defecto).</param>
/// <param name="TiempoOrdenRadio">Tiempo maximo para que el radio acepte una orden de PTT (2 s por defecto).</param>
/// <param name="FraccionAviso">Fraccion del limite a la que se avisa de transmision prolongada (0,6 por defecto).</param>
/// <param name="TiempoPttPegado">Tiempo que la radio debe informar de transmision sin titular para forzar la liberacion (1 s por defecto).</param>
public sealed record OpcionesCoordinadorPtt(
    TimeSpan Limite,
    TimeSpan IntervaloVigilancia,
    TimeSpan TiempoSinLatido,
    TimeSpan TiempoOrdenRadio,
    double FraccionAviso = 0.6,
    TimeSpan? TiempoPttPegado = null)
{
    /// <summary>Valores por defecto del PRP: 180 s, vigilancia cada segundo, 2 s sin latido.</summary>
    public static OpcionesCoordinadorPtt PorDefecto { get; } = new(
        TimeSpan.FromSeconds(180), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));

    /// <summary>Tiempo de PTT pegado efectivo.</summary>
    public TimeSpan TiempoPttPegadoEfectivo => TiempoPttPegado ?? TimeSpan.FromSeconds(1);
}

/// <summary>
/// Arbitro y vigilante de PTT del Servicio: un unico titular, limite de 180 s y liberacion al perder al titular.
/// </summary>
/// <remarks>
/// <para>La liberacion siempre ocurre aqui, en el dueno del hardware, nunca en la web ni en el cliente: si el tunel o el navegador caen,
/// el PTT se suelta igualmente. La web conserva su propio limite como segunda barrera.</para>
/// <para>El limite no se puede ampliar repitiendo la orden: pedir el PTT siendo ya el titular no reinicia el contador.</para>
/// <para>Ampliado por el PRP <c>ptt-gpio-cm108</c>: limite configurable (10 a 180 s), retardo previo y cola, modo bloqueo persistente,
/// comprobacion de arranque, aviso al 60 % del limite, deteccion de PTT pegado (opcional) y registro de cada transmision con su causa.
/// Los metodos concretos (orden, lineas, VOX, tarjeta, pin) los resuelve la cadena de <see cref="IControlRig"/> que se vincula.</para>
/// </remarks>
public sealed class CoordinadorPtt : ICoordinadorPtt, IDisposable
{
    private readonly TimeProvider _reloj;
    private readonly OpcionesCoordinadorPtt _opciones;
    private readonly ILogger<CoordinadorPtt>? _logger;
    private readonly IRegistroTransmisiones? _registro;
    private readonly IAlmacenBloqueoPtt? _almacenBloqueo;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private readonly ITimer _temporizador;

    private IControlRig? _control;
    private string? _titular;
    private long _inicio;
    private DateTimeOffset _inicioUtc;
    private long _ultimoLatido;
    private bool _exigeLatido;
    private bool _liberado;
    private bool _avisadoLimite;
    private ConfiguracionPtt _configuracion = ConfiguracionPtt.PorDefecto;
    private MetodoPttPerfil _metodo = MetodoPttPerfil.Cat;
    private bool _bloqueado;
    private long _pegadoDesde;
    private bool _hayPegado;
    private EstadoArranquePtt _estadoArranque = EstadoArranquePtt.Listo;
    private bool _liberacionPendiente;
    private Task _ultimaLiberacionDelAnterior = Task.CompletedTask;
    private MotivoLiberacionPtt _motivoPendiente = MotivoLiberacionPtt.Solicitada;

    /// <inheritdoc />
    public event EventHandler<LiberacionPtt>? PttLiberado;

    /// <inheritdoc />
    public event EventHandler<ConcesionPtt>? PttConcedido;

    /// <inheritdoc />
    public event EventHandler<AvisoPtt>? AvisoEmitido;

    /// <summary>
    /// Crea el coordinador y arranca el vigilante.
    /// </summary>
    /// <param name="reloj">Reloj (por defecto el del sistema; en las pruebas, uno controlable).</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="opciones">Opciones (por defecto las del PRP).</param>
    /// <param name="registro">Historial de transmisiones (opcional).</param>
    /// <param name="almacenBloqueo">Persistencia del modo bloqueo (opcional).</param>
    public CoordinadorPtt(
        TimeProvider? reloj = null,
        ILogger<CoordinadorPtt>? logger = null,
        OpcionesCoordinadorPtt? opciones = null,
        IRegistroTransmisiones? registro = null,
        IAlmacenBloqueoPtt? almacenBloqueo = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _opciones = opciones ?? OpcionesCoordinadorPtt.PorDefecto;
        _registro = registro;
        _almacenBloqueo = almacenBloqueo;
        _bloqueado = LeerBloqueoGuardado();
        _temporizador = _reloj.CreateTimer(AlTemporizador, null, _opciones.IntervaloVigilancia, _opciones.IntervaloVigilancia);
    }

    /// <inheritdoc />
    public TimeSpan LimiteTransmision => TimeSpan.FromTicks(Math.Min(_opciones.Limite.Ticks, _configuracion.Limite.Ticks));

    /// <inheritdoc />
    public string? Titular => Volatile.Read(ref _titular);

    /// <inheritdoc />
    public bool Transmitiendo => Titular is not null;

    /// <inheritdoc />
    public bool Bloqueado => Volatile.Read(ref _bloqueado);

    /// <summary>
    /// True si la ultima orden de liberacion fallo y el vigilante la sigue reintentando: hasta confirmarla no se concede ningun PTT nuevo.
    /// </summary>
    public bool LiberacionPendiente => Volatile.Read(ref _liberacionPendiente);

    /// <inheritdoc />
    public EstadoArranquePtt EstadoArranque => _estadoArranque;

    /// <inheritdoc />
    public void Configurar(ConfiguracionPtt configuracion, MetodoPttPerfil metodo)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        // Sin candado: el metodo es sincrono y el candado puede estar tomado hasta 4 s por una orden de radio. Son asignaciones
        // atomicas (referencia y enum) y quien las lee las toma una sola vez por operacion.
        Volatile.Write(ref _configuracion, configuracion);
        _metodo = metodo;
        Volatile.Write(ref _hayPegado, false);
    }

    /// <inheritdoc />
    public void Vincular(IControlRig? control)
    {
        string? anterior;
        long inicio;
        IControlRig? previo;
        bool habiaPendiente;
        // Wait sincrono inevitable: ICoordinadorPtt.Vincular es sincrono (ver DEUDA.md). La seccion es breve; solo espera si hay
        // una orden de radio en curso (acotada por TiempoOrdenRadio).
        _candado.Wait();
        try
        {
            previo = _control;
            _control = control;
            anterior = _titular;
            inicio = _inicio;
            _titular = null;
            _exigeLatido = false;
            _hayPegado = false;
            // El radio anterior ya no esta bajo nuestro control: no se puede reintentar sobre el nuevo.
            habiaPendiente = _liberacionPendiente;
            Volatile.Write(ref _liberacionPendiente, false);
        }
        finally
        {
            _candado.Release();
        }

        if (previo is not null)
        {
            previo.EstadoCambiado -= AlCambiarEstadoDelRadio;
        }

        if (control is not null)
        {
            control.EstadoCambiado += AlCambiarEstadoDelRadio;
        }

        if (anterior is not null || habiaPendiente)
        {
            // Un cambio de perfil puede ser el mismo radio fisico con otra instancia de control: el anterior se suelta de verdad
            // (mejor esfuerzo, fuera del candado y sin bloquear al llamante, que es sincrono).
            if (previo is not null && !ReferenceEquals(previo, control))
            {
                _ultimaLiberacionDelAnterior = SoltarControlAnteriorAsync(previo);
            }
        }

        if (anterior is not null)
        {
            _logger?.LogWarning("El radio cambio con {Cliente} transmitiendo: se descarta el titular del PTT.", anterior);
            Avisar(new LiberacionPtt(anterior, MotivoLiberacionPtt.RadioDesconectado, _reloj.GetElapsedTime(inicio)));
        }
    }

    /// <summary>
    /// Tarea de la ultima orden de soltar enviada al control que se desvinculo con el PTT activo o pendiente (completada si no hubo ninguna).
    /// Solo para pruebas y diagnostico.
    /// </summary>
    public Task LiberacionDelRadioAnterior => _ultimaLiberacionDelAnterior;

    private async Task SoltarControlAnteriorAsync(IControlRig previo)
    {
        try
        {
            bool soltado = await EnviarLiberacionAsync(previo).ConfigureAwait(false);
            if (!soltado)
            {
                _logger?.LogError("No se pudo soltar el PTT del radio anterior al cambiar de radio: compruebe que no sigue transmitiendo.");
                EmitirAviso(new AvisoPtt(TipoAvisoPtt.LiberacionPendiente, string.Empty, null, "radio anterior"));
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error al soltar el PTT del radio anterior.");
        }
    }

    /// <summary>
    /// Gancho opcional que se ejecuta antes de activar el PTT de un cliente (la estacion compartida lo usa para que el propietario tenga
    /// prioridad absoluta sobre un tercero con turno). Recibe el identificador del cliente que va a transmitir.
    /// </summary>
    public Func<string, CancellationToken, Task>? AntesDeActivar { get; set; }

    /// <inheritdoc />
    public async Task<RespuestaPtt> ActivarAsync(string clienteId, bool exigirLatido = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clienteId))
        {
            throw new ArgumentException("El cliente del PTT es obligatorio.", nameof(clienteId));
        }

        // Estacion compartida: antes de que el propietario (cliente local o proxy) tome el PTT se le da prioridad sobre un tercero con turno.
        if (AntesDeActivar is not null)
        {
            await AntesDeActivar(clienteId, ct).ConfigureAwait(false);
        }

        RespuestaPtt resultado;
        TimeSpan retardo = TimeSpan.Zero;

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Bloqueado)
            {
                return new RespuestaPtt(ResultadoPtt.Bloqueado, _titular, "PTT bloqueado: el modo bloqueo esta activo.");
            }

            if (_estadoArranque == EstadoArranquePtt.Fallido)
            {
                return new RespuestaPtt(ResultadoPtt.Bloqueado, _titular,
                    "PTT bloqueado: no se pudo confirmar la liberacion de seguridad al arrancar. Confirmelo en la pantalla de radio.");
            }

            IControlRig? control = _control;
            if (control is null || !control.EstaConectado)
            {
                return new RespuestaPtt(ResultadoPtt.SinRadio, _titular, "Radio no disponible.");
            }

            if (_liberacionPendiente)
            {
                // Una liberacion anterior no se pudo confirmar: se reintenta aqui antes de conceder nada nuevo.
                bool soltado = await ReintentarLiberacionPendienteAsync().ConfigureAwait(false);
                if (!soltado)
                {
                    return new RespuestaPtt(ResultadoPtt.Error, _titular,
                        "Liberacion del PTT pendiente: el radio no confirmo la orden de soltar. Compruebe el radio.");
                }
            }

            if (_titular is not null)
            {
                return string.Equals(_titular, clienteId, StringComparison.Ordinal)
                    ? new RespuestaPtt(ResultadoPtt.YaEsTitular, _titular, string.Empty)
                    : new RespuestaPtt(ResultadoPtt.OcupadoPorOtro, _titular,
                        $"El PTT lo mantiene otro cliente ({Etiqueta(_titular)}). Espere a que lo suelte.");
            }

            try
            {
                using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limite.CancelAfter(_opciones.TiempoOrdenRadio);
                await control.CambiarPttAsync(true, limite.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Por si la orden llego a medias: se intenta soltar siempre, tambien cuando cancela el llamante. La liberacion
                // no usa el token del llamante (EnviarLiberacionAsync lleva su propio limite).
                bool cancelacionDelLlamante = ex is OperationCanceledException && ct.IsCancellationRequested;
                bool soltado = await EnviarLiberacionAsync(control).ConfigureAwait(false);
                _logger?.LogWarning(ex, "No se pudo activar el PTT para {Cliente}.", clienteId);

                if (!soltado)
                {
                    // El radio puede estar transmitiendo: se reintenta desde el vigilante.
                    MarcarLiberacionPendiente(MotivoLiberacionPtt.Solicitada, clienteId);
                    if (cancelacionDelLlamante)
                    {
                        // Con la orden en vuelo se asume que llego: se fija titular y limite de 180 s para que el vigilante actue.
                        long ahoraCancelado = _reloj.GetTimestamp();
                        _inicio = ahoraCancelado;
                        _inicioUtc = _reloj.GetUtcNow();
                        _ultimoLatido = ahoraCancelado;
                        _exigeLatido = false;
                        _avisadoLimite = false;
                        Volatile.Write(ref _titular, clienteId);
                    }

                }

                if (cancelacionDelLlamante)
                {
                    throw new OperationCanceledException(ct);
                }

                return new RespuestaPtt(ResultadoPtt.Error, null, ex.Message);
            }

            long ahora = _reloj.GetTimestamp();
            _inicio = ahora;
            _inicioUtc = _reloj.GetUtcNow();
            _ultimoLatido = ahora;
            _exigeLatido = exigirLatido;
            _avisadoLimite = false;
            _hayPegado = false;
            Volatile.Write(ref _titular, clienteId);
            retardo = _configuracion.RetardoPrevio;
            resultado = new RespuestaPtt(ResultadoPtt.Hecho, clienteId, string.Empty);
        }
        finally
        {
            _candado.Release();
        }

        // El PTT se concedio de verdad: se avisa fuera del candado (los suscriptores, p. ej. la cuota de un tercero, empiezan a contar aqui).
        AvisarConcesion(new ConcesionPtt(clienteId));

        // El retardo previo se espera fuera del candado: soltar el PTT no debe quedar bloqueado por el.
        await EsperarAsync(retardo, ct).ConfigureAwait(false);
        return resultado;
    }

    /// <inheritdoc />
    public async Task<RespuestaPtt> LiberarAsync(string clienteId, bool forzar = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clienteId))
        {
            throw new ArgumentException("El cliente del PTT es obligatorio.", nameof(clienteId));
        }

        // La cola (tiempo entre acabar el audio y soltar) solo se aplica a una peticion normal del titular: en los casos de
        // emergencia (forzada, limite, desconexion) se suelta de inmediato.
        TimeSpan cola = !forzar && string.Equals(Titular, clienteId, StringComparison.Ordinal) ? _configuracion.Cola : TimeSpan.Zero;
        await EsperarAsync(cola, ct).ConfigureAwait(false);

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_titular is not null && !forzar && !string.Equals(_titular, clienteId, StringComparison.Ordinal))
            {
                return new RespuestaPtt(ResultadoPtt.OcupadoPorOtro, _titular,
                    $"El PTT lo mantiene otro cliente ({Etiqueta(_titular)}); solo el titular puede soltarlo.");
            }

            return await LiberarInternoAsync(forzar && _titular is not null && _titular != clienteId ? MotivoLiberacionPtt.Forzada : MotivoLiberacionPtt.Solicitada)
                .ConfigureAwait(false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public void RegistrarLatido(string clienteId)
    {
        if (string.Equals(Titular, clienteId, StringComparison.Ordinal))
        {
            Interlocked.Exchange(ref _ultimoLatido, _reloj.GetTimestamp());
        }
    }

    /// <inheritdoc />
    public async Task ClienteDesconectadoAsync(string clienteId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clienteId) || !string.Equals(Titular, clienteId, StringComparison.Ordinal))
        {
            return;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (string.Equals(_titular, clienteId, StringComparison.Ordinal))
            {
                _logger?.LogWarning("El titular del PTT ({Cliente}) se desconecto: se libera.", clienteId);
                await LiberarInternoAsync(MotivoLiberacionPtt.TitularDesconectado).ConfigureAwait(false);
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task LiberarRemotosAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default)
    {
        string? titular = Titular;
        if (titular is null || !EsRemoto(titular))
        {
            return;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_titular is not null && EsRemoto(_titular))
            {
                _logger?.LogWarning("Se libera el PTT del cliente remoto {Cliente}: {Motivo}.", _titular, motivo);
                await LiberarInternoAsync(motivo).ConfigureAwait(false);
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task LiberarTodoAsync(MotivoLiberacionPtt motivo, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_titular is not null)
            {
                _logger?.LogWarning("Se libera el PTT de {Cliente}: {Motivo}.", _titular, motivo);
            }

            await LiberarInternoAsync(motivo).ConfigureAwait(false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task EstablecerBloqueoAsync(bool bloqueado, string origen, CancellationToken ct = default)
    {
        string quien = string.IsNullOrWhiteSpace(origen) ? "local" : origen;
        Volatile.Write(ref _bloqueado, bloqueado);
        GuardarBloqueo(bloqueado, quien);

        if (bloqueado)
        {
            // Primero se cierra la puerta (arriba) y despues se suelta lo que estuviera activo.
            await LiberarTodoAsync(MotivoLiberacionPtt.Bloqueo, ct).ConfigureAwait(false);
        }

        EmitirAviso(new AvisoPtt(TipoAvisoPtt.Bloqueo, quien, null, bloqueado ? "bloqueado" : "desbloqueado"));
    }

    /// <inheritdoc />
    public async Task DispositivoDesconectadoAsync(string detalle, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string cliente = _titular ?? string.Empty;
            if (_titular is not null)
            {
                _logger?.LogWarning("El dispositivo de PTT se desconecto con {Cliente} transmitiendo: {Detalle}.", _titular, detalle);
                await LiberarInternoAsync(MotivoLiberacionPtt.DispositivoDesconectado).ConfigureAwait(false);
            }

            EmitirAviso(new AvisoPtt(TipoAvisoPtt.DispositivoDesconectado, cliente, null, detalle));
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public void RegistrarArranque(bool correcto, string detalle)
    {
        _estadoArranque = correcto ? EstadoArranquePtt.Listo : EstadoArranquePtt.Fallido;
        if (!correcto)
        {
            _logger?.LogError("La liberacion de seguridad del PTT al arrancar fallo: {Detalle}. No se transmite hasta confirmarlo.", detalle);
            EmitirAviso(new AvisoPtt(TipoAvisoPtt.ArranqueFallido, string.Empty, null, detalle));
        }
    }

    /// <inheritdoc />
    public void ConfirmarArranque()
    {
        _estadoArranque = EstadoArranquePtt.Listo;
    }

    /// <summary>
    /// Comprueba el limite de tiempo, los latidos y el PTT pegado y libera el PTT si hace falta. Lo llama el temporizador cada segundo;
    /// las pruebas lo llaman a mano con un reloj controlable.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si se libero el PTT.</returns>
    public async Task<bool> VigilarAsync(CancellationToken ct = default)
    {
        if (Titular is null && !Volatile.Read(ref _hayPegado) && !LiberacionPendiente)
        {
            return false;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_liberacionPendiente)
            {
                return await ReintentarLiberacionPendienteAsync().ConfigureAwait(false);
            }

            if (_titular is null)
            {
                return await ComprobarPttPegadoAsync().ConfigureAwait(false);
            }

            TimeSpan transcurrido = _reloj.GetElapsedTime(_inicio);
            TimeSpan limite = LimiteTransmision;
            if (transcurrido >= limite)
            {
                _logger?.LogWarning("Limite de {Segundos:F0} s de PTT superado por {Cliente}: se libera.", limite.TotalSeconds, _titular);
                await LiberarInternoAsync(MotivoLiberacionPtt.LimiteDeTiempo).ConfigureAwait(false);
                return true;
            }

            if (_exigeLatido && _reloj.GetElapsedTime(Interlocked.Read(ref _ultimoLatido)) > _opciones.TiempoSinLatido)
            {
                _logger?.LogWarning("El cliente remoto {Cliente} dejo de dar senales de vida: se libera el PTT.", _titular);
                await LiberarInternoAsync(MotivoLiberacionPtt.SinLatido).ConfigureAwait(false);
                return true;
            }

            if (!_avisadoLimite && transcurrido.TotalSeconds >= limite.TotalSeconds * _opciones.FraccionAviso)
            {
                _avisadoLimite = true;
                EmitirAviso(new AvisoPtt(TipoAvisoPtt.LimiteProximo, _titular, limite - transcurrido, "limite proximo"));
            }

            return false;
        }
        finally
        {
            _candado.Release();
        }
    }

    // Debe llamarse con el candado tomado. Sin titular y con la radio informando de transmision durante mas del tiempo de gracia: se fuerza.
    private async Task<bool> ComprobarPttPegadoAsync()
    {
        if (!_hayPegado || !_configuracion.DeteccionPttPegado || _metodo == MetodoPttPerfil.Vox || _control is null)
        {
            _hayPegado = false;
            return false;
        }

        if (_reloj.GetElapsedTime(_pegadoDesde) < _opciones.TiempoPttPegadoEfectivo)
        {
            return false;
        }

        _hayPegado = false;
        TimeSpan duracion = _reloj.GetElapsedTime(_pegadoDesde);
        _logger?.LogWarning("PTT pegado: la radio transmite sin que nadie lo pida desde hace {Segundos:F1} s; se fuerza la liberacion.", duracion.TotalSeconds);
        bool ordenOk = await EnviarLiberacionAsync(_control).ConfigureAwait(false);
        Registrar(_reloj.GetUtcNow() - duracion, duracion, "radio", MotivoLiberacionPtt.PttPegado);
        EmitirAviso(new AvisoPtt(TipoAvisoPtt.PttPegado, string.Empty, null, ordenOk ? "liberado" : "no se pudo confirmar"));
        return true;
    }

    // Debe llamarse con el candado tomado. El titular solo se borra cuando el radio confirma la liberacion: si la orden falla
    // queda "liberacion pendiente" y el vigilante la reintenta en cada tick (y no se concede ningun PTT nuevo hasta confirmarla).
    private async Task<RespuestaPtt> LiberarInternoAsync(MotivoLiberacionPtt motivo)
    {
        string? titular = _titular;
        _exigeLatido = false;

        IControlRig? control = _control;
        bool ordenOk = true;
        if (control is not null)
        {
            ordenOk = await EnviarLiberacionAsync(control).ConfigureAwait(false);
        }

        if (!ordenOk)
        {
            MarcarLiberacionPendiente(motivo, titular ?? string.Empty);
            _logger?.LogError("No se pudo confirmar la liberacion del PTT (motivo {Motivo}): queda pendiente y se reintenta.", motivo);
            return new RespuestaPtt(ResultadoPtt.Error, titular, "No se pudo confirmar la liberacion del PTT.");
        }

        Volatile.Write(ref _liberacionPendiente, false);
        CompletarLiberacion(motivo);
        return new RespuestaPtt(ResultadoPtt.Hecho, null, string.Empty);
    }

    // Debe llamarse con el candado tomado. Marca la liberacion como pendiente y avisa a la interfaz solo en la transicion
    // (el vigilante reintenta cada segundo: no se repite el aviso en cada tick).
    private void MarcarLiberacionPendiente(MotivoLiberacionPtt motivo, string cliente)
    {
        bool yaEstaba = _liberacionPendiente;
        Volatile.Write(ref _liberacionPendiente, true);
        _motivoPendiente = motivo;
        if (!yaEstaba)
        {
            EmitirAviso(new AvisoPtt(TipoAvisoPtt.LiberacionPendiente, cliente, null, motivo.ToString()));
        }
    }

    // Debe llamarse con el candado tomado. Borra el titular (confirmada la liberacion), lo anota y avisa.
    private void CompletarLiberacion(MotivoLiberacionPtt motivo)
    {
        string? titular = _titular;
        long inicio = _inicio;
        DateTimeOffset inicioUtc = _inicioUtc;
        _titular = null;
        _exigeLatido = false;

        if (titular is not null)
        {
            TimeSpan duracion = _reloj.GetElapsedTime(inicio);
            Registrar(inicioUtc, duracion, Etiqueta(titular), motivo);
            Avisar(new LiberacionPtt(titular, motivo, duracion));
        }
    }

    // Debe llamarse con el candado tomado. Reintenta la orden de soltar pendiente.
    private async Task<bool> ReintentarLiberacionPendienteAsync()
    {
        IControlRig? control = _control;
        bool ordenOk = control is null || await EnviarLiberacionAsync(control).ConfigureAwait(false);
        if (!ordenOk)
        {
            return false;
        }

        Volatile.Write(ref _liberacionPendiente, false);
        _logger?.LogInformation("Liberacion de PTT pendiente confirmada.");
        CompletarLiberacion(_motivoPendiente);
        return true;
    }

    private async Task<bool> EnviarLiberacionAsync(IControlRig control)
    {
        for (int intento = 0; intento < 2; intento++)
        {
            try
            {
                using CancellationTokenSource corto = new(_opciones.TiempoOrdenRadio);
                await control.CambiarPttAsync(false, corto.Token).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Intento {Intento} de soltar el PTT fallido.", intento + 1);
            }
        }

        return false;
    }

    private void Registrar(DateTimeOffset inicio, TimeSpan duracion, string origen, MotivoLiberacionPtt causa)
    {
        try
        {
            _registro?.Registrar(new RegistroTransmision(inicio, (long)duracion.TotalMilliseconds, _metodo, origen, causa));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo anotar la transmision en el historial.");
        }
    }

    private void Avisar(LiberacionPtt liberacion)
    {
        try
        {
            PttLiberado?.Invoke(this, liberacion);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de PttLiberado fallo.");
        }
    }

    private void AvisarConcesion(ConcesionPtt concesion)
    {
        try
        {
            PttConcedido?.Invoke(this, concesion);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de PttConcedido fallo.");
        }
    }

    private void EmitirAviso(AvisoPtt aviso)
    {
        try
        {
            AvisoEmitido?.Invoke(this, aviso);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de AvisoEmitido fallo.");
        }
    }

    private void AlCambiarEstadoDelRadio(object? remitente, EstadoRig estado)
    {
        if (!_configuracion.DeteccionPttPegado || _metodo == MetodoPttPerfil.Vox)
        {
            return;
        }

        if (estado.Transmitiendo && Titular is null)
        {
            if (!Volatile.Read(ref _hayPegado))
            {
                _pegadoDesde = _reloj.GetTimestamp();
                Volatile.Write(ref _hayPegado, true);
            }
        }
        else
        {
            Volatile.Write(ref _hayPegado, false);
        }
    }

    private async Task EsperarAsync(TimeSpan tiempo, CancellationToken ct)
    {
        if (tiempo > TimeSpan.Zero)
        {
            await Task.Delay(tiempo, ct).ConfigureAwait(false);
        }
    }

    private bool LeerBloqueoGuardado()
    {
        try
        {
            return _almacenBloqueo?.Cargar() ?? false;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo leer el estado guardado del modo bloqueo.");
            return false;
        }
    }

    private void GuardarBloqueo(bool bloqueado, string origen)
    {
        try
        {
            _almacenBloqueo?.Guardar(bloqueado, origen);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo guardar el estado del modo bloqueo.");
        }
    }

    private void AlTemporizador(object? estado)
    {
        if (_liberado || (Titular is null && !Volatile.Read(ref _hayPegado) && !LiberacionPendiente))
        {
            return;
        }

        _ = VigilarSinFallarAsync();
    }

    private async Task VigilarSinFallarAsync()
    {
        try
        {
            await VigilarAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Cierre de la aplicacion.
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error en el vigilante de PTT.");
        }
    }

    private static bool EsRemoto(string clienteId) =>
        clienteId.StartsWith("web:", StringComparison.Ordinal) || clienteId.StartsWith("movil:", StringComparison.Ordinal);

    private static string Etiqueta(string clienteId)
    {
        int separador = clienteId.IndexOf(':', StringComparison.Ordinal);
        return separador > 0 ? clienteId[..separador] : clienteId;
    }

    /// <summary>Detiene el vigilante. Si hay un titular, suelta el PTT antes de cerrar.</summary>
    public void Dispose()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        _temporizador.Dispose();

        try
        {
            if (_control is not null)
            {
                _control.EstadoCambiado -= AlCambiarEstadoDelRadio;
            }

            if ((Titular is not null || LiberacionPendiente) && _control is not null)
            {
                string? titular = _titular;
                DateTimeOffset inicioUtc = _inicioUtc;
                TimeSpan duracion = _reloj.GetElapsedTime(_inicio);
                // GetResult inevitable: IDisposable.Dispose es sincrono y la liberacion de seguridad al cerrar debe completarse
                // (acotada: 2 intentos de TiempoOrdenRadio, sin contexto de sincronizacion por ConfigureAwait(false)). Ver DEUDA.md.
                EnviarLiberacionAsync(_control).GetAwaiter().GetResult();
                if (titular is not null)
                {
                    Registrar(inicioUtc, duracion, Etiqueta(titular), MotivoLiberacionPtt.CierreAplicacion);
                }
            }
        }
        catch (Exception)
        {
            // Cierre de la aplicacion: nada mas que hacer.
        }
    }
}

/// <summary>
/// Decorador del control del radio activo: todo PTT que no viene de un cliente con nombre (servicios internos, la pantalla de
/// operacion digital, la prueba de PTT) pasa tambien por el coordinador, para que el limite de 180 s y el titular unico valgan para todo.
/// </summary>
public sealed class ControlRigConCoordinadorPtt : Nativo.Rig.Decoradores.ControlRigDecorador
{
    private readonly ICoordinadorPtt _coordinador;
    private readonly string _clienteId;

    /// <summary>Crea el decorador.</summary>
    /// <param name="interno">Control del radio (sin coordinador).</param>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="clienteId">Cliente con el que se presentan las ordenes de PTT que pasan por aqui.</param>
    public ControlRigConCoordinadorPtt(IControlRig interno, ICoordinadorPtt coordinador, string clienteId = "interno")
        : base(interno)
    {
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _clienteId = clienteId;
    }

    /// <inheritdoc />
    public override async Task CambiarPttAsync(bool activar, CancellationToken ct = default)
    {
        RespuestaPtt respuesta = activar
            ? await _coordinador.ActivarAsync(_clienteId, false, ct).ConfigureAwait(false)
            : await _coordinador.LiberarAsync(_clienteId, false, ct).ConfigureAwait(false);

        if (!respuesta.Exito)
        {
            throw new InvalidOperationException(respuesta.Motivo);
        }
    }
}
