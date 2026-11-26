using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Nativo.Rig.Decoradores;

/// <summary>
/// Base para envolver un <see cref="IControlRig"/> y cambiar parte de su comportamiento (transverter, split simulado, metodo de PTT)
/// sin tocar los clientes reales. Por defecto delega todo en el control interno.
/// </summary>
public abstract class ControlRigDecorador : IControlRig
{
    private bool _liberado;

    /// <summary>Control envuelto.</summary>
    protected IControlRig Interno { get; }

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <summary>
    /// Crea el decorador y se suscribe a los cambios de estado del control interno.
    /// </summary>
    /// <param name="interno">Control a envolver.</param>
    protected ControlRigDecorador(IControlRig interno)
    {
        Interno = interno ?? throw new ArgumentNullException(nameof(interno));
        Interno.EstadoCambiado += AlCambiarEstadoInterno;
    }

    /// <inheritdoc />
    public virtual bool EstaConectado => Interno.EstaConectado;

    /// <inheritdoc />
    public virtual string? ModeloRadio => Interno.ModeloRadio;

    /// <summary>Transforma el estado que llega del control interno antes de mostrarlo (por ejemplo para sumar el desplazamiento de transverter).</summary>
    /// <param name="estado">Estado original.</param>
    /// <returns>Estado transformado.</returns>
    protected virtual EstadoRig TransformarEstado(EstadoRig estado) => estado;

    private void AlCambiarEstadoInterno(object? remitente, EstadoRig estado)
    {
        EstadoCambiado?.Invoke(this, TransformarEstado(estado));
    }

    /// <inheritdoc />
    public virtual Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default)
        => Interno.ConectarAsync(host, puerto, ct);

    /// <inheritdoc />
    public virtual Task DesconectarAsync(CancellationToken ct = default) => Interno.DesconectarAsync(ct);

    /// <inheritdoc />
    public virtual async Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
        => TransformarEstado(await Interno.ObtenerEstadoAsync(ct).ConfigureAwait(false));

    /// <inheritdoc />
    public virtual Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
        => Interno.CambiarFrecuenciaAsync(frecuencia, ct);

    /// <inheritdoc />
    public virtual Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default)
        => Interno.CambiarModoAsync(modo, subModo, ct);

    /// <inheritdoc />
    public virtual Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default)
        => Interno.CambiarPotenciaAsync(vatios, ct);

    /// <inheritdoc />
    public virtual Task CambiarPttAsync(bool activar, CancellationToken ct = default)
        => Interno.CambiarPttAsync(activar, ct);

    /// <inheritdoc />
    public virtual Task CambiarVfoAsync(char vfo, CancellationToken ct = default)
        => Interno.CambiarVfoAsync(vfo, ct);

    /// <inheritdoc />
    public virtual Task ActivarSplitAsync(bool activar, CancellationToken ct = default)
        => Interno.ActivarSplitAsync(activar, ct);

    /// <inheritdoc />
    public virtual Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default)
        => Interno.CambiarFrecuenciaVfoBAsync(frecuencia, ct);

    /// <inheritdoc />
    public virtual Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default)
        => Interno.CambiarPttDtrAsync(activar, ct);

    /// <inheritdoc />
    public virtual Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default)
        => Interno.CambiarPttRtsAsync(activar, ct);

    /// <inheritdoc />
    public virtual async ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        Interno.EstadoCambiado -= AlCambiarEstadoInterno;
        await Interno.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// Aplica el desplazamiento de transverter: la frecuencia que ve el usuario es la de la banda de operacion y la que recibe el radio es la de FI
/// (mostrada menos el desplazamiento).
/// </summary>
public sealed class ControlRigConTransverter : ControlRigDecorador
{
    private readonly long _desplazamientoHz;

    /// <summary>
    /// Crea el decorador.
    /// </summary>
    /// <param name="interno">Control envuelto.</param>
    /// <param name="desplazamientoHz">Desplazamiento en Hz (frecuencia de banda menos frecuencia de FI).</param>
    public ControlRigConTransverter(IControlRig interno, long desplazamientoHz) : base(interno)
    {
        _desplazamientoHz = desplazamientoHz;
    }

    /// <summary>Desplazamiento aplicado, en Hz.</summary>
    public long DesplazamientoHz => _desplazamientoHz;

    /// <inheritdoc />
    protected override EstadoRig TransformarEstado(EstadoRig estado)
    {
        if (_desplazamientoHz == 0)
        {
            return estado;
        }

        return new EstadoRig
        {
            Frecuencia = Frecuencia.DesdeHz(estado.Frecuencia.Hz + _desplazamientoHz),
            Modo = estado.Modo,
            SubModo = estado.SubModo,
            NivelSenal = estado.NivelSenal,
            PotenciaVatios = estado.PotenciaVatios,
            Transmitiendo = estado.Transmitiendo,
            AnchoDeBandaHz = estado.AnchoDeBandaHz,
            VfoActivo = estado.VfoActivo,
            SplitActivo = estado.SplitActivo,
            FrecuenciaVfoB = estado.FrecuenciaVfoB is { } b ? Frecuencia.DesdeHz(b.Hz + _desplazamientoHz) : null,
            Swr = estado.Swr,
            Alc = estado.Alc
        };
    }

    /// <inheritdoc />
    public override Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
        => base.CambiarFrecuenciaAsync(ConvertirAFi(frecuencia), ct);

    /// <inheritdoc />
    public override Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default)
        => base.CambiarFrecuenciaVfoBAsync(ConvertirAFi(frecuencia), ct);

    private Frecuencia ConvertirAFi(Frecuencia frecuencia)
    {
        long fi = frecuencia.Hz - _desplazamientoHz;
        if (fi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frecuencia), frecuencia.Hz,
                "La frecuencia, restado el desplazamiento de transverter, no es valida para el radio.");
        }

        return Frecuencia.DesdeHz(fi);
    }
}

/// <summary>
/// Metodo de PTT del perfil: orden al radio, linea DTR, linea RTS, VOX, tarjeta de sonido (CM108) o pin de la placa.
/// </summary>
/// <remarks>
/// <para>Con el motor Hamlib el metodo de las lineas ya va en el arranque del motor (<c>-P DTR|RTS</c>) y basta enviar la orden de PTT;
/// con el CAT nativo se manejan las lineas del puerto directamente. Con VOX la aplicacion no activa el PTT.</para>
/// <para>La tarjeta y el pin los activa la propia aplicacion con un <see cref="IControladorPtt"/> de hardware: nunca se sustituyen en
/// silencio por la orden generica de la radio (si falta el controlador, la creacion falla).</para>
/// </remarks>
public sealed class ControlRigConMetodoPtt : ControlRigDecorador
{
    private readonly IControladorPtt _controlador;

    /// <summary>
    /// Crea el decorador para los metodos que resuelve el control del radio (orden, lineas serie y VOX).
    /// </summary>
    /// <param name="interno">Control envuelto.</param>
    /// <param name="metodo">Metodo de PTT.</param>
    /// <param name="lineasPorMotor">True si las lineas DTR/RTS las maneja el motor Hamlib (basta la orden de PTT).</param>
    /// <param name="polaridadInvertida">True para polaridad invertida (solo lineas serie con el respaldo nativo).</param>
    /// <exception cref="NotSupportedException">El metodo necesita un controlador de hardware propio (tarjeta o pin).</exception>
    public ControlRigConMetodoPtt(IControlRig interno, Dominio.ControlRig.MetodoPttPerfil metodo, bool lineasPorMotor, bool polaridadInvertida = false)
        : base(interno)
    {
        _controlador = metodo switch
        {
            Dominio.ControlRig.MetodoPttPerfil.Vox => new Ptt.ControladorPttVox(),
            Dominio.ControlRig.MetodoPttPerfil.Dtr => new Ptt.ControladorPttLineaSerie(interno, true, lineasPorMotor, polaridadInvertida),
            Dominio.ControlRig.MetodoPttPerfil.Rts => new Ptt.ControladorPttLineaSerie(interno, false, lineasPorMotor, polaridadInvertida),
            Dominio.ControlRig.MetodoPttPerfil.Cat => new Ptt.ControladorPttOrdenRadio(interno),
            _ => throw new NotSupportedException($"El metodo de PTT {metodo} necesita un controlador de hardware propio.")
        };
    }

    /// <summary>
    /// Crea el decorador con un controlador de hardware propio (tarjeta CM108 o pin de la placa).
    /// </summary>
    /// <param name="interno">Control envuelto.</param>
    /// <param name="controlador">Controlador que activa y libera la salida.</param>
    public ControlRigConMetodoPtt(IControlRig interno, IControladorPtt controlador) : base(interno)
    {
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
    }

    /// <summary>Controlador que activa y libera el PTT.</summary>
    public IControladorPtt Controlador => _controlador;

    /// <inheritdoc />
    public override Task CambiarPttAsync(bool activar, CancellationToken ct = default)
        => activar ? _controlador.ActivarAsync(ct) : _controlador.LiberarAsync(ct);

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await _controlador.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// Split del perfil: ninguno, gestionado por el radio o simulado por el programa ("Fake It" de WSJT-X).
/// </summary>
/// <remarks>
/// <para><b>Radio:</b> al aplicar se activa el split del radio y cada cambio de frecuencia pone tambien el VFO B en frecuencia + desplazamiento.</para>
/// <para><b>Simulado:</b> sin usar el split interno: antes de pasar a transmitir se mueve la frecuencia del radio en el desplazamiento
/// indicado y al terminar de transmitir se restaura. La restauracion se intenta siempre, aunque falle la orden de PTT.</para>
/// </remarks>
public sealed class ControlRigConSplit : ControlRigDecorador
{
    private readonly Dominio.ControlRig.ModoSplit _modo;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private long? _frecuenciaOriginalHz;

    /// <summary>Desplazamiento en Hz que se aplica a la frecuencia de transmision (modifiable segun el tono de audio).</summary>
    public int DesplazamientoHz { get; set; }

    /// <summary>
    /// Crea el decorador.
    /// </summary>
    /// <param name="interno">Control envuelto.</param>
    /// <param name="modo">Modo de split.</param>
    /// <param name="desplazamientoHz">Desplazamiento de la frecuencia de transmision en Hz.</param>
    public ControlRigConSplit(IControlRig interno, Dominio.ControlRig.ModoSplit modo, int desplazamientoHz) : base(interno)
    {
        _modo = modo;
        DesplazamientoHz = desplazamientoHz;
    }

    /// <summary>True si hay una frecuencia pendiente de restaurar tras una transmision con split simulado.</summary>
    public bool HayFrecuenciaPendienteDeRestaurar => _frecuenciaOriginalHz.HasValue;

    /// <summary>
    /// Deja el radio en el estado que pide el modo: con split del radio lo activa; en los demas casos lo desactiva.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task AplicarAsync(CancellationToken ct = default)
    {
        try
        {
            await Interno.ActivarSplitAsync(_modo == Dominio.ControlRig.ModoSplit.Radio, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException)
        {
            // El modelo no soporta ordenes de split: se ignora (la prueba de CAT lo mostrara si importa).
        }
    }

    /// <inheritdoc />
    public override async Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        await Interno.CambiarFrecuenciaAsync(frecuencia, ct).ConfigureAwait(false);

        if (_modo == Dominio.ControlRig.ModoSplit.Radio)
        {
            await Interno.CambiarFrecuenciaVfoBAsync(Frecuencia.DesdeHz(frecuencia.Hz + DesplazamientoHz), ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async Task CambiarPttAsync(bool activar, CancellationToken ct = default)
    {
        if (_modo != Dominio.ControlRig.ModoSplit.Simulado || DesplazamientoHz == 0)
        {
            await Interno.CambiarPttAsync(activar, ct).ConfigureAwait(false);
            return;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (activar)
            {
                await ActivarConDesplazamientoAsync(ct).ConfigureAwait(false);
            }
            else
            {
                await DesactivarYRestaurarAsync(ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    private async Task ActivarConDesplazamientoAsync(CancellationToken ct)
    {
        if (!_frecuenciaOriginalHz.HasValue)
        {
            EstadoRig actual = await Interno.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            _frecuenciaOriginalHz = actual.Frecuencia.Hz;
            await Interno.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(actual.Frecuencia.Hz + DesplazamientoHz), ct).ConfigureAwait(false);
        }

        try
        {
            await Interno.CambiarPttAsync(true, ct).ConfigureAwait(false);
        }
        catch
        {
            // Si el PTT falla no se queda el radio desplazado.
            await RestaurarAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private async Task DesactivarYRestaurarAsync(CancellationToken ct)
    {
        try
        {
            await Interno.CambiarPttAsync(false, ct).ConfigureAwait(false);
        }
        finally
        {
            await RestaurarAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task RestaurarAsync(CancellationToken ct)
    {
        if (!_frecuenciaOriginalHz.HasValue)
        {
            return;
        }

        long original = _frecuenciaOriginalHz.Value;
        _frecuenciaOriginalHz = null;
        await Interno.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(original), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        _candado.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
