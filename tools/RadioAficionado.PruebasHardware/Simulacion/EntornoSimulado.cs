using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.PruebasHardware.Simulacion;

/// <summary>
/// Dispositivos simulados (radio, PTT, SDR y TNC) que se entregan a las pruebas cuando se usa <c>--simulado</c>: permiten ejecutar el
/// mismo plan que con hardware real sin tocar hardware ni red.
/// </summary>
public sealed class EntornoSimulado : IProveedorDispositivos, IInyectorFallos
{
    private readonly IReloj _reloj;

    /// <summary>Crea el entorno simulado.</summary>
    /// <param name="reloj">Reloj de la herramienta.</param>
    /// <param name="rig">Radio simulado (se crea uno por defecto).</param>
    /// <param name="errorSdrPpm">Error de reloj del receptor simulado.</param>
    /// <param name="sdrPierdeCadaN">Perdida de un bloque de cada N en el receptor simulado (0 = ninguna).</param>
    public EntornoSimulado(IReloj reloj, SimuladorRig? rig = null, double errorSdrPpm = 7.5, int sdrPierdeCadaN = 0)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        Rig = rig ?? new SimuladorRig(reloj);
        ErrorSdrPpm = errorSdrPpm;
        SdrPierdeCadaN = sdrPierdeCadaN;
        Tnc = new SimuladorTncKiss();
    }

    /// <summary>Radio simulado.</summary>
    public SimuladorRig Rig { get; }

    /// <summary>Receptor simulado creado por la ultima peticion (null antes).</summary>
    public SimuladorSdr? Sdr { get; private set; }

    /// <summary>TNC simulado.</summary>
    public SimuladorTncKiss Tnc { get; }

    /// <summary>Error de reloj del receptor simulado en ppm.</summary>
    public double ErrorSdrPpm { get; }

    /// <summary>Perdida de un bloque de cada N (0 = ninguna).</summary>
    public int SdrPierdeCadaN { get; }

    /// <summary>True mientras el movil simulado sigue enviando latidos (los fallos de red, bloqueo o segundo plano lo apagan).</summary>
    public bool LatidoActivo { get; private set; } = true;

    /// <summary>Metodos de PTT creados (para comprobar en las pruebas que todos se liberaron).</summary>
    public List<ICoordinadorPtt> Coordinadores { get; } = new();

    /// <inheritdoc />
    public async Task<Disponibilidad<IControlRig>> ObtenerRigAsync(CancellationToken ct)
    {
        if (!Rig.EstaConectado)
        {
            try
            {
                await Rig.ConectarAsync(ct: ct).ConfigureAwait(false);
            }
            catch (IOException ex)
            {
                return Disponibilidad<IControlRig>.No(ex.Message);
            }
        }

        return Disponibilidad<IControlRig>.Si(Rig);
    }

    /// <inheritdoc />
    public async Task<bool> ReconectarRigAsync(CancellationToken ct)
    {
        try
        {
            await Rig.DesconectarAsync(ct).ConfigureAwait(false);
            await Rig.ConectarAsync(ct: ct).ConfigureAwait(false);
            return Rig.EstaConectado;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<Disponibilidad<ICoordinadorPtt>> ObtenerCoordinadorAsync(MetodoSalida metodo, TimeSpan? limite, CancellationToken ct)
    {
        await ObtenerRigAsync(ct).ConfigureAwait(false);
        ISalidaPtt salida = metodo switch
        {
            MetodoSalida.Dtr => new SalidaPttRig(Rig, MetodoPttPerfil.Dtr),
            MetodoSalida.Rts => new SalidaPttRig(Rig, MetodoPttPerfil.Rts),
            MetodoSalida.Cm108 => new SalidaPttControlador(new SimuladorControladorPtt(MetodoPttPerfil.TarjetaCm108), "cm108"),
            MetodoSalida.Gpio => new SalidaPttControlador(new SimuladorControladorPtt(MetodoPttPerfil.PinGpio), "gpio"),
            _ => new SalidaPttRig(Rig, MetodoPttPerfil.Cat)
        };

        CoordinadorPttDePrueba coordinador = new(salida, _reloj, limite);
        Coordinadores.Add(coordinador);
        return Disponibilidad<ICoordinadorPtt>.Si(coordinador);
    }

    /// <inheritdoc />
    public Task<Disponibilidad<IReceptorSdr>> ObtenerSdrAsync(OpcionesEjecucion opciones, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(opciones.ReproducirCaptura))
        {
            return Task.FromResult(Disponibilidad<IReceptorSdr>.Si(new ReceptorGrabado(_reloj, opciones.ReproducirCaptura)));
        }

        SimuladorSdr sdr = new(_reloj, opciones.ReferenciaHz ?? 145_500_000, ErrorSdrPpm, SdrPierdeCadaN);
        sdr.FijarTasa(opciones.TasaSdrHz);
        Sdr = sdr;
        return Task.FromResult(Disponibilidad<IReceptorSdr>.Si(sdr));
    }

    /// <inheritdoc />
    public Task<Disponibilidad<ITncKiss>> ObtenerTncAsync(CancellationToken ct)
        => Task.FromResult(Disponibilidad<ITncKiss>.Si(new TncKissSimulado(Tnc)));

    /// <inheritdoc />
    public Task ProvocarAsync(TipoFallo tipo, CancellationToken ct)
    {
        switch (tipo)
        {
            case TipoFallo.CableUsb:
            case TipoFallo.RadioApagada:
            case TipoFallo.PuertoOcupado:
                Rig.Fallando = true;
                break;
            case TipoFallo.MotorMuerto:
                Rig.FalloHasta = _reloj.Transcurrido + TimeSpan.FromSeconds(3);
                break;
            case TipoFallo.ReceptorDesconectado:
                Sdr?.Desenchufar();
                break;
            case TipoFallo.RedMovil:
            case TipoFallo.BloqueoPantalla:
            case TipoFallo.SegundoPlano:
            case TipoFallo.CaidaCasa:
                LatidoActivo = false;
                break;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RestaurarAsync(TipoFallo tipo, CancellationToken ct)
    {
        Rig.Fallando = false;
        LatidoActivo = true;
        return Task.CompletedTask;
    }
}
