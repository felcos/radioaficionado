using CommunityToolkit.Mvvm.ComponentModel;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>
/// Waterfall remoto: pide el espectro solo mientras la pestana esta abierta y la app en primer plano, con modo de bajo consumo y
/// toque para sintonizar (redondeado al paso elegido).
/// </summary>
public partial class PanelWaterfallMobileViewModel : ViewModelBase
{
    private readonly IClienteRelay _relay;
    private readonly ServicioAjustesMovil _ajustes;
    private readonly ServicioConsumoDatos _consumo;
    private readonly IHiloUi _ui;
    private LineaEspectroRemotaDto? _ultimaLinea;
    private bool _pausadoPorSegundoPlano;
    private int _contadorDecimacion;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>true mientras la pestana del espectro esta abierta.</summary>
    public bool Activo { get; private set; }

    /// <summary>Se produce con cada linea que hay que dibujar.</summary>
    public event Action<LineaEspectroRemotaDto>? LineaParaDibujar;

    [ObservableProperty]
    private bool _bajoConsumo;

    [ObservableProperty]
    private bool _hayEspectro;

    [ObservableProperty]
    private bool _pausado;

    [ObservableProperty]
    private string _datosTexto = string.Empty;

    [ObservableProperty]
    private string _mensaje = string.Empty;

    /// <summary>Crea el panel.</summary>
    /// <param name="relay">Cliente del relay.</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="consumo">Contador de datos.</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    public PanelWaterfallMobileViewModel(IClienteRelay relay, TextosMovil textos, ServicioAjustesMovil ajustes, ServicioConsumoDatos consumo, IHiloUi ui)
    {
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _consumo = consumo ?? throw new ArgumentNullException(nameof(consumo));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _bajoConsumo = _ajustes.Actuales.BajoConsumo;
        _relay.LineaEspectroRecibida += AlRecibirLinea;
        _relay.EstadoCambiado += async estado =>
        {
            if (estado == EstadoConexionRelay.Conectado && Activo && !_pausadoPorSegundoPlano)
            {
                await SuscribirAsync(true).ConfigureAwait(false);
            }
        };
        _consumo.Cambiado += () => _ui.Publicar(ActualizarDatos);
        Textos.PropertyChanged += (_, _) => _ui.Publicar(ActualizarDatos);
        ActualizarDatos();
    }

    /// <summary>Lineas por segundo que se piden segun el modo.</summary>
    public int LineasPorSegundoPedidas => BajoConsumo || _ajustes.Actuales.ReducirMovimiento ? 1 : _ajustes.Actuales.LineasPorSegundo;

    private void ActualizarDatos()
        => DatosTexto = Textos.Formato("espectro.datos", FormatoDatos.Bytes(_consumo.RecibidosSesion), FormatoDatos.Bytes(_consumo.EnviadosSesion));

    partial void OnBajoConsumoChanged(bool value)
    {
        if (_ajustes.Actuales.BajoConsumo != value)
        {
            _ajustes.Actuales.BajoConsumo = value;
            _ajustes.Guardar();
        }

        if (Activo && !_pausadoPorSegundoPlano)
        {
            _ = SuscribirAsync(true);
        }
    }

    private Task SuscribirAsync(bool activa) => _relay.SuscribirEspectroAsync(activa, LineasPorSegundoPedidas);

    /// <summary>Se abre la pestana del espectro: se pide el espectro al servidor.</summary>
    /// <returns>Tarea.</returns>
    public async Task ActivarAsync()
    {
        Activo = true;
        Pausado = _pausadoPorSegundoPlano;
        if (!_pausadoPorSegundoPlano)
        {
            await SuscribirAsync(true).ConfigureAwait(false);
        }
    }

    /// <summary>Se sale de la pestana del espectro: se deja de pedir espectro.</summary>
    /// <returns>Tarea.</returns>
    public async Task DesactivarAsync()
    {
        Activo = false;
        await SuscribirAsync(false).ConfigureAwait(false);
    }

    /// <summary>La app pasa a segundo plano: no se recibe espectro.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlPasarASegundoPlanoAsync()
    {
        _pausadoPorSegundoPlano = true;
        _ui.Publicar(() => Pausado = Activo);
        await SuscribirAsync(false).ConfigureAwait(false);
    }

    /// <summary>La app vuelve a primer plano: si la pestana sigue abierta se reanuda.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlVolverAPrimerPlanoAsync()
    {
        _pausadoPorSegundoPlano = false;
        _ui.Publicar(() => Pausado = false);
        if (Activo)
        {
            await SuscribirAsync(true).ConfigureAwait(false);
        }
    }

    private void AlRecibirLinea(LineaEspectroRemotaDto linea)
    {
        if (!Activo || _pausadoPorSegundoPlano)
        {
            return;
        }

        // Si el usuario pidio menos lineas que las que envia el servidor, se descartan las sobrantes (el dibujo no necesita mas).
        int pedidas = LineasPorSegundoPedidas;
        _contadorDecimacion++;
        if (pedidas < 10 && _contadorDecimacion % Math.Max(1, 10 / pedidas) != 0 && !BajoConsumo)
        {
            return;
        }

        _ultimaLinea = linea;
        _ui.Publicar(() =>
        {
            HayEspectro = true;
            LineaParaDibujar?.Invoke(linea);
        });
    }

    /// <summary>
    /// Sintoniza la frecuencia correspondiente a un toque en el espectro, redondeada al paso elegido en el panel de radio.
    /// </summary>
    /// <param name="fraccion">Posicion horizontal del toque normalizada (0 a 1).</param>
    /// <returns>Respuesta de la radio o null si todavia no hay espectro.</returns>
    public async Task<RespuestaRemotoRig?> SintonizarEnFraccionAsync(double fraccion)
    {
        LineaEspectroRemotaDto? linea = _ultimaLinea;
        if (linea is null || linea.MagnitudesComprimidas.Length == 0)
        {
            return null;
        }

        long hz = PaletaWaterfall.FrecuenciaDeFraccion(fraccion, linea.FrecuenciaMinHz, linea.ResolucionHz, linea.MagnitudesComprimidas.Length);
        long redondeada = AnalizadorFrecuencia.Redondear(hz, _ajustes.Actuales.PasoHz);
        RespuestaRemotoRig respuesta = await ComandosRadio.SintonizarAsync(_relay, redondeada).ConfigureAwait(false);
        _ui.Publicar(() => Mensaje = respuesta.Exitoso ? string.Empty : Textos.Formato("radio.rechazado", respuesta.MensajeError ?? "-"));
        return respuesta;
    }
}
