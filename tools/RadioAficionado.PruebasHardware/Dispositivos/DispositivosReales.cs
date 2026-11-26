using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Ptt;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Seguridad;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.PruebasHardware.Dispositivos;

/// <summary>
/// Dispositivos reales: el motor Hamlib (<c>rigctld</c>) por TCP, el SDR por SoapySDR, la tarjeta CM108 y los pines por los
/// controladores del producto, y un TNC KISS por TCP (solo escucha). Si algo no esta, devuelve el motivo: nunca lanza por ausencia.
/// </summary>
public sealed class ProveedorReal : IProveedorDispositivos, IAsyncDisposable
{
    /// <summary>Variable con el destino del motor de la radio (host:puerto).</summary>
    public const string VariableRig = "RA_HW_RIG";

    /// <summary>Variable con el receptor SDR (argumentos de SoapySDR; basta que exista).</summary>
    public const string VariableSdr = "RA_HW_SDR";

    /// <summary>Variable con el emulador o telefono Android (basta que exista).</summary>
    public const string VariableAndroid = "RA_HW_ANDROID";

    /// <summary>Variable con el TNC KISS por TCP (host:puerto).</summary>
    public const string VariableTnc = "RA_HW_TNC";

    /// <summary>Variable con el pin GPIO (chip:linea).</summary>
    public const string VariableGpio = "RA_HW_GPIO";

    private static readonly TimeSpan _tiempoConexion = TimeSpan.FromSeconds(5);

    private readonly Traductor _traductor;
    private readonly IReloj _reloj;
    private readonly Func<string, string?> _leerEntorno;
    private readonly string? _destinoRig;
    private ClienteRigctld? _rig;
    private string _motivoRig = string.Empty;
    private long _fallo = 0;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="traductor">Traductor.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="leerEntorno">Lector de variables de entorno.</param>
    /// <param name="destinoRig">Destino del motor (host:puerto) dado por la orden; si es null se usa la variable y, si no, localhost:4532.</param>
    public ProveedorReal(Traductor traductor, IReloj reloj, Func<string, string?>? leerEntorno = null, string? destinoRig = null)
    {
        _traductor = traductor;
        _reloj = reloj;
        _leerEntorno = leerEntorno ?? (n => Environment.GetEnvironmentVariable(n));
        _destinoRig = destinoRig;
    }

    /// <summary>Separa un destino host:puerto.</summary>
    /// <param name="texto">Texto con el destino.</param>
    /// <param name="puertoPorDefecto">Puerto si no se indica.</param>
    /// <returns>Host y puerto.</returns>
    public static (string Host, int Puerto) ParsearDestino(string? texto, int puertoPorDefecto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return ("localhost", puertoPorDefecto);
        }

        string t = texto.Trim();
        int idx = t.LastIndexOf(':');
        if (idx > 0 && int.TryParse(t[(idx + 1)..], out int puerto) && puerto is > 0 and < 65536)
        {
            return (t[..idx], puerto);
        }

        return (t, puertoPorDefecto);
    }

    /// <inheritdoc />
    public async Task<Disponibilidad<IControlRig>> ObtenerRigAsync(CancellationToken ct)
    {
        if (_rig is { EstaConectado: true })
        {
            return Disponibilidad<IControlRig>.Si(_rig);
        }

        // No se insiste: si la conexion fallo hace menos de 30 s, se devuelve el mismo motivo (una radio ausente no aparece sola).
        if (_fallo != 0 && Stopwatch.GetElapsedTime(_fallo).TotalSeconds < 30)
        {
            return Disponibilidad<IControlRig>.No(_motivoRig);
        }

        return await ConectarRigAsync(ct).ConfigureAwait(false)
            ? Disponibilidad<IControlRig>.Si(_rig!)
            : Disponibilidad<IControlRig>.No(_motivoRig);
    }

    /// <inheritdoc />
    public async Task<bool> ReconectarRigAsync(CancellationToken ct)
    {
        if (_rig is not null)
        {
            try
            {
                await _rig.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // El cliente anterior ya estaba roto.
            }

            _rig = null;
        }

        return await ConectarRigAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Disponibilidad<ICoordinadorPtt>> ObtenerCoordinadorAsync(MetodoSalida metodo, TimeSpan? limite, CancellationToken ct)
    {
        ISalidaPtt salida;
        switch (metodo)
        {
            case MetodoSalida.Cm108:
            case MetodoSalida.Gpio:
                (ISalidaPtt? propia, string? motivo) = CrearSalidaPropia(metodo);
                if (propia is null)
                {
                    return Disponibilidad<ICoordinadorPtt>.No(motivo ?? _traductor.T("dev.ptt_no"));
                }

                salida = propia;
                break;
            default:
                Disponibilidad<IControlRig> rig = await ObtenerRigAsync(ct).ConfigureAwait(false);
                if (!rig.Disponible)
                {
                    return Disponibilidad<ICoordinadorPtt>.No(rig.Motivo ?? _traductor.T("dev.rig_no_generico"));
                }

                MetodoPttPerfil m = metodo switch
                {
                    MetodoSalida.Dtr => MetodoPttPerfil.Dtr,
                    MetodoSalida.Rts => MetodoPttPerfil.Rts,
                    _ => MetodoPttPerfil.Cat
                };
                salida = new SalidaPttRig(rig.Dispositivo!, m);
                break;
        }

        return Disponibilidad<ICoordinadorPtt>.Si(new CoordinadorPttDePrueba(salida, _reloj, limite));
    }

    /// <inheritdoc />
    public Task<Disponibilidad<IReceptorSdr>> ObtenerSdrAsync(OpcionesEjecucion opciones, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(opciones.ReproducirCaptura))
        {
            try
            {
                return Task.FromResult(Disponibilidad<IReceptorSdr>.Si(new ReceptorGrabado(_reloj, opciones.ReproducirCaptura)));
            }
            catch (Exception ex)
            {
                return Task.FromResult(Disponibilidad<IReceptorSdr>.No(_traductor.T("dev.captura_ilegible", ex.Message)));
            }
        }

        if (!SoapySdrNativo.EstaDisponible())
        {
            return Task.FromResult(Disponibilidad<IReceptorSdr>.No(_traductor.T("dev.soapy_no")));
        }

        try
        {
            double centro = opciones.ReferenciaHz ?? 100_000_000;
            ReceptorSoapySdr receptor = new(
                NullLogger<ReceptorSoapySdr>.Instance,
                new ConfiguracionSdr(centro, opciones.TasaSdrHz, Math.Min(opciones.TasaSdrHz * 0.8, 2_000_000), 30));
            return receptor.ObtenerDispositivosDisponibles().Count == 0
                ? Task.FromResult(Disponibilidad<IReceptorSdr>.No(_traductor.T("dev.sdr_sin_dispositivos")))
                : Task.FromResult(Disponibilidad<IReceptorSdr>.Si(receptor));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Disponibilidad<IReceptorSdr>.No(_traductor.T("dev.sdr_error", ex.Message)));
        }
    }

    /// <inheritdoc />
    public Task<Disponibilidad<ITncKiss>> ObtenerTncAsync(CancellationToken ct)
    {
        string? destino = _leerEntorno(VariableTnc);
        if (string.IsNullOrWhiteSpace(destino))
        {
            return Task.FromResult(Disponibilidad<ITncKiss>.No(_traductor.T("dev.tnc_sin_variable", VariableTnc)));
        }

        (string host, int puerto) = ParsearDestino(destino, 8001);
        return Task.FromResult(Disponibilidad<ITncKiss>.Si(new TncKissTcp(host, puerto)));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_rig is not null)
        {
            try
            {
                await _rig.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Cierre de cortesia.
            }

            _rig = null;
        }
    }

    private async Task<bool> ConectarRigAsync(CancellationToken ct)
    {
        (string host, int puerto) = ParsearDestino(_destinoRig ?? _leerEntorno(VariableRig), 4532);
        ClienteRigctld cliente = new();
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_tiempoConexion);
            await cliente.ConectarAsync(host, puerto, limite.Token).ConfigureAwait(false);
            _rig = cliente;
            _fallo = 0;
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _motivoRig = _traductor.T("dev.rig_tiempo", host, puerto);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _motivoRig = _traductor.T("dev.rig_no", host, puerto, ex.Message);
        }

        _fallo = Stopwatch.GetTimestamp();
        await cliente.DisposeAsync().ConfigureAwait(false);
        return false;
    }

    private (ISalidaPtt? Salida, string? Motivo) CrearSalidaPropia(MetodoSalida metodo)
    {
        try
        {
            ProveedorHidSharp hid = new();
            ProveedorGpioSistema gpio = new();
            FabricaControladoresPtt fabrica = new(hid, gpio);
            ConfiguracionPtt configuracion = ConfiguracionPtt.PorDefecto;

            if (metodo == MetodoSalida.Gpio)
            {
                string? destino = _leerEntorno(VariableGpio);
                if (string.IsNullOrWhiteSpace(destino) || !destino.Contains(':'))
                {
                    return (null, _traductor.T("dev.gpio_sin_variable", VariableGpio));
                }

                int idx = destino.LastIndexOf(':');
                if (!int.TryParse(destino[(idx + 1)..], out int linea))
                {
                    return (null, _traductor.T("dev.gpio_sin_variable", VariableGpio));
                }

                configuracion = configuracion with { ChipGpio = destino[..idx], LineaGpio = linea };
            }
            else if (hid.MotivoNoDisponible is not null)
            {
                return (null, hid.MotivoNoDisponible);
            }

            PerfilRadio perfil = new()
            {
                MetodoPtt = metodo == MetodoSalida.Cm108 ? MetodoPttPerfil.TarjetaCm108 : MetodoPttPerfil.PinGpio,
                Ptt = configuracion
            };
            IControladorPtt? controlador = fabrica.CrearHardwarePropio(perfil);
            return controlador is null
                ? (null, _traductor.T("dev.ptt_no"))
                : (new SalidaPttControlador(controlador, metodo == MetodoSalida.Cm108 ? "cm108" : "gpio"), null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }
}

/// <summary>Provoca fallos pidiendoselo al usuario: muestra la instruccion y espera a que pulse Intro.</summary>
public sealed class InyectorFallosManual : IInyectorFallos
{
    private readonly IInteractor _interactor;
    private readonly Traductor _traductor;

    /// <summary>Crea el inyector.</summary>
    /// <param name="interactor">Entrada y salida.</param>
    /// <param name="traductor">Traductor.</param>
    public InyectorFallosManual(IInteractor interactor, Traductor traductor)
    {
        _interactor = interactor;
        _traductor = traductor;
    }

    /// <inheritdoc />
    public Task ProvocarAsync(TipoFallo tipo, CancellationToken ct) => Pedir("fallo." + Clave(tipo) + ".provocar", ct);

    /// <inheritdoc />
    public Task RestaurarAsync(TipoFallo tipo, CancellationToken ct) => Pedir("fallo." + Clave(tipo) + ".restaurar", ct);

    private static string Clave(TipoFallo tipo) => tipo switch
    {
        TipoFallo.CableUsb => "cable",
        TipoFallo.RadioApagada => "apagada",
        TipoFallo.MotorMuerto => "motor",
        TipoFallo.PuertoOcupado => "ocupado",
        TipoFallo.ReceptorDesconectado => "sdr",
        TipoFallo.RedMovil => "red",
        TipoFallo.BloqueoPantalla => "bloqueo",
        TipoFallo.SegundoPlano => "segundo",
        _ => "casa"
    };

    private Task Pedir(string clave, CancellationToken ct)
    {
        string? respuesta = _interactor.Preguntar(_traductor.T(clave), TipoPregunta.Continuar);
        if (respuesta is null)
        {
            throw new OperationCanceledException(ct);
        }

        return Task.CompletedTask;
    }
}
