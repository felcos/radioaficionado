using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Base de los paneles que consumen la API local del Servicio: estados de carga, error y mensaje de la ultima accion,
/// textos localizados y traduccion de errores de la API a texto para el usuario. Sin logica en el code-behind.
/// </summary>
public abstract partial class PanelServicioBase : ViewModelBase
{
    /// <summary>Crea el panel base.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    protected PanelServicioBase(IClienteApiLocal api)
    {
        Api = api ?? throw new ArgumentNullException(nameof(api));
    }

    /// <summary>Textos localizados (es/en) de los paneles del Servicio.</summary>
    public TextosPaneles Textos { get; } = TextosPaneles.Instancia;

    /// <summary>Cliente de la API local.</summary>
    protected IClienteApiLocal Api { get; }

    /// <summary>Se esta cargando el panel.</summary>
    [ObservableProperty]
    private bool _estaCargando;

    /// <summary>El panel ya se cargo al menos una vez.</summary>
    [ObservableProperty]
    private bool _estaCargado;

    /// <summary>Hubo un error al cargar.</summary>
    [ObservableProperty]
    private bool _hayError;

    /// <summary>Texto del error de carga.</summary>
    [ObservableProperty]
    private string _textoError = string.Empty;

    /// <summary>Mensaje de la ultima accion del usuario (aprobar, borrar, enviar...).</summary>
    [ObservableProperty]
    private string _mensajeEstado = string.Empty;

    /// <summary>Hay un mensaje de accion que mostrar.</summary>
    public bool HayMensaje => !string.IsNullOrWhiteSpace(MensajeEstado);

    partial void OnMensajeEstadoChanged(string value) => OnPropertyChanged(nameof(HayMensaje));

    /// <summary>Texto para el usuario de un resultado fallido de la API (sin servicio, o codigo estable del Servicio).</summary>
    /// <param name="resultado">Resultado fallido.</param>
    /// <returns>Texto localizado.</returns>
    protected string TextoDeFallo(ResultadoApi resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        return resultado.SinServicio ? Textos["Pan_SinServicio"] : Textos.TextoDeError(resultado.Codigo);
    }

    /// <summary>Marca el inicio de una carga (limpia el error). En un refresco automatico no muestra el indicador de carga.</summary>
    protected void IniciarCarga()
    {
        if (!_refrescoSilencioso)
        {
            EstaCargando = true;
        }

        HayError = false;
        TextoError = string.Empty;
    }

    /// <summary>Marca el final de una carga correcta (y arranca el refresco automatico si el panel lo admite).</summary>
    protected void TerminarCarga()
    {
        EstaCargando = false;
        EstaCargado = true;
        IniciarRefrescoAutomatico();
    }

    /// <summary>Marca el final de una carga fallida con su texto (el refresco automatico seguira intentandolo).</summary>
    /// <param name="texto">Texto del error.</param>
    protected void FallarCarga(string texto)
    {
        EstaCargando = false;
        EstaCargado = true;
        HayError = true;
        TextoError = texto;
        IniciarRefrescoAutomatico();
    }

    // ------------------------------------------------------------------ refresco automatico

    private CancellationTokenSource? _ctsRefresco;
    private IEscuchaEventosHub? _escucha;
    private IFabricaEscuchasHub? _fabricaEscuchas;
    private string _hubEscucha = string.Empty;
    private IReadOnlyList<string> _eventosEscucha = [];
    private bool _refrescando;
    private bool _refrescoPendiente;
    private bool _refrescoSilencioso;

    /// <summary>Cada cuanto se refresca el panel solo (valor compartido y configurable en caliente; 0 lo desactiva).</summary>
    public OpcionesRefrescoPaneles Refresco { get; set; } = OpcionesRefrescoPaneles.Instancia;

    /// <summary>Espera entre comprobaciones del refresco (1 s por defecto; sustituible en las pruebas).</summary>
    public Func<TimeSpan, CancellationToken, Task> Esperar { get; set; } = static (tiempo, ct) => Task.Delay(tiempo, ct);

    /// <summary>Lleva una accion al hilo de la interfaz (los eventos del hub llegan por otro hilo; sustituible en las pruebas).</summary>
    public Action<Action> Despachar { get; set; } = static accion =>
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            accion();
        }
        else
        {
            Dispatcher.UIThread.Post(accion);
        }
    };

    /// <summary>El bucle de refresco automatico esta en marcha.</summary>
    public bool RefrescoEnMarcha => _ctsRefresco is not null;

    /// <summary>
    /// Accion que recarga el panel sin perder lo que el usuario esta haciendo (normalmente su <c>CargarAsync</c>). Nulo (por defecto): el panel
    /// no se refresca solo, por ejemplo porque tiene formularios en edicion que una recarga borraria.
    /// </summary>
    protected virtual Func<CancellationToken, Task>? AccionRefresco => null;

    /// <summary>Elige el hub cuyos eventos provocan un refresco inmediato (ademas del periodico). Llamar en el constructor del panel.</summary>
    /// <param name="fabrica">Fabrica de escuchas (nulo: solo refresco periodico).</param>
    /// <param name="hub">Nombre del hub (<c>emergencias</c>, <c>correo</c>...).</param>
    /// <param name="eventos">Eventos del hub que interesan.</param>
    protected void ConfigurarEscuchaHub(IFabricaEscuchasHub? fabrica, string hub, params string[] eventos)
    {
        _fabricaEscuchas = fabrica;
        _hubEscucha = hub;
        _eventosEscucha = eventos;
    }

    /// <summary>
    /// Recarga el panel si procede: el panel admite refresco, ya se abrio, no esta cargando y no hay otro refresco en curso. Si ya hay uno en curso
    /// anota que hay que repetir una vez (varios eventos seguidos se funden en una recarga extra).
    /// </summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se recargo.</returns>
    public async Task<bool> RefrescarSiProcedeAsync(CancellationToken ct = default)
    {
        Func<CancellationToken, Task>? accion = AccionRefresco;
        if (accion is null || !EstaCargado)
        {
            return false;
        }

        if (_refrescando)
        {
            _refrescoPendiente = true;
            return false;
        }

        if (EstaCargando)
        {
            return false;
        }

        _refrescando = true;
        _refrescoSilencioso = true;
        try
        {
            for (int pasada = 0; pasada < 2 && !ct.IsCancellationRequested; pasada++)
            {
                _refrescoPendiente = false;
                await accion(ct);
                if (!_refrescoPendiente)
                {
                    break;
                }
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or IOException)
        {
            // Un fallo de red o de datos en segundo plano no debe tirar la aplicacion: la siguiente comprobacion lo reintenta.
            return false;
        }
        finally
        {
            _refrescoSilencioso = false;
            _refrescando = false;
        }
    }

    /// <summary>Pide un refresco desde un evento del hub (se lleva al hilo de la interfaz).</summary>
    public void SolicitarRefresco()
    {
        Despachar(() => _ = RefrescarSiProcedeAsync());
    }

    /// <summary>Detiene el refresco automatico y cierra la escucha del hub.</summary>
    public void DetenerRefresco()
    {
        CancellationTokenSource? cts = _ctsRefresco;
        _ctsRefresco = null;
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }

        IEscuchaEventosHub? escucha = _escucha;
        _escucha = null;
        if (escucha is not null)
        {
            _ = escucha.DisposeAsync().AsTask();
        }
    }

    private void IniciarRefrescoAutomatico()
    {
        if (AccionRefresco is null || _ctsRefresco is not null)
        {
            return;
        }

        _ctsRefresco = new CancellationTokenSource();
        CancellationToken ct = _ctsRefresco.Token;
        _ = BucleRefrescoAsync(ct);
    }

    private async Task BucleRefrescoAsync(CancellationToken ct)
    {
        TimeSpan transcurrido = TimeSpan.Zero;
        TimeSpan tic = TimeSpan.FromSeconds(1);
        await ConectarEscuchaAsync(ct);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Esperar(tic, ct);
                transcurrido += tic;
                if (Refresco.Activo && transcurrido >= Refresco.Intervalo)
                {
                    transcurrido = TimeSpan.Zero;
                    await RefrescarSiProcedeAsync(ct);
                    if (_escucha is { Conectada: false })
                    {
                        await ConectarEscuchaAsync(ct);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
    }

    private async Task ConectarEscuchaAsync(CancellationToken ct)
    {
        if (_fabricaEscuchas is null || string.IsNullOrWhiteSpace(_hubEscucha) || ct.IsCancellationRequested)
        {
            return;
        }

        try
        {
            if (_escucha is null)
            {
                _escucha = _fabricaEscuchas.Crear(_hubEscucha, _eventosEscucha);
                _escucha.EventoRecibido += _ => SolicitarRefresco();
            }

            await _escucha.IniciarAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or IOException or OperationCanceledException)
        {
            // El Servicio puede no estar levantado: el refresco periodico cubre mientras tanto y se reintenta en la siguiente comprobacion.
        }
    }

    /// <summary>Resultado de una accion: muestra el mensaje de exito o el error traducido.</summary>
    /// <param name="resultado">Resultado de la API.</param>
    /// <param name="mensajeExito">Texto si fue bien.</param>
    /// <returns>True si fue bien.</returns>
    protected bool ResolverAccion(ResultadoApi resultado, string mensajeExito)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        MensajeEstado = resultado.Exito ? mensajeExito : TextoDeFallo(resultado);
        return resultado.Exito;
    }
}
