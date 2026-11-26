using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Sdr;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Un receptor virtual en la lista del panel (con el texto que se muestra).</summary>
/// <param name="Id">Identificador en el motor.</param>
/// <param name="Descripcion">Texto: frecuencia, modo y ancho (el estado se dice con texto, no solo con color).</param>
public sealed record ReceptorVirtualItem(int Id, string Descripcion);

/// <summary>
/// ViewModel para el panel de control del receptor SDR.
/// Gestiona la conexión, configuración y visualización de datos
/// desde dispositivos SDR vía SoapySDR, alimentando el waterfall.
/// Integra el servicio de waterfall SDR para visualización de espectro IQ.
/// </summary>
public partial class PanelSdrViewModel : ViewModelBase, IDisposable
{
    private readonly IReceptorSdr _receptorSdr;
    private readonly IServicioWaterfall _servicioWaterfall;
    private readonly IServicioWaterfallSdr _servicioWaterfallSdr;
    private readonly ILogger<PanelSdrViewModel> _logger;
    private readonly IMotorReceptores? _motor;
    private readonly ISalidaAudioSdr? _salidaAudio;
    private bool _disposed;

    /// <summary>Receptores virtuales activos (varios a la vez sobre el mismo flujo IQ).</summary>
    public ObservableCollection<ReceptorVirtualItem> ReceptoresVirtuales { get; } = new();

    /// <summary>Frecuencia en Hz del receptor virtual que se va a crear.</summary>
    [ObservableProperty]
    private double _nuevoReceptorFrecuencia = 145_500_000;

    /// <summary>Modo de demodulacion del receptor virtual que se va a crear.</summary>
    [ObservableProperty]
    private ModoDemodulacion _nuevoReceptorModo = ModoDemodulacion.FmEstrecha;

    /// <summary>Texto de estado del motor de receptores (carga y muestras perdidas) o del ultimo rechazo con su motivo.</summary>
    [ObservableProperty]
    private string _estadoMotor = "Sin receptores virtuales. Pulse el boton Modo demo o conecte un receptor.";

    /// <summary>Modos de demodulacion disponibles para elegir.</summary>
    public IReadOnlyList<ModoDemodulacion> ModosDisponibles { get; } = Enum.GetValues<ModoDemodulacion>();

    /// <summary>
    /// Frecuencia central de sintonización en Hz.
    /// </summary>
    [ObservableProperty]
    private double _frecuenciaCentral = 145_000_000;

    /// <summary>
    /// Ancho de banda del filtro en Hz.
    /// </summary>
    [ObservableProperty]
    private double _anchoDeBanda = 200_000;

    /// <summary>
    /// Ganancia del LNA en dB.
    /// </summary>
    [ObservableProperty]
    private double _ganancia = 40.0;

    /// <summary>
    /// Indica si el receptor SDR está conectado.
    /// </summary>
    [ObservableProperty]
    private bool _estaConectado;

    /// <summary>
    /// Lista de dispositivos SDR disponibles en el sistema.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<DispositivoSdr> _dispositivosDisponibles = Array.Empty<DispositivoSdr>();

    /// <summary>
    /// Dispositivo SDR seleccionado por el usuario.
    /// </summary>
    [ObservableProperty]
    private DispositivoSdr? _dispositivoSeleccionado;

    /// <summary>
    /// Texto descriptivo del estado actual de la conexión SDR.
    /// </summary>
    [ObservableProperty]
    private string _estadoConexion = "Desconectado";

    /// <summary>
    /// Fuente de datos activa del waterfall (Audio o SDR).
    /// </summary>
    [ObservableProperty]
    private FuenteDeDatosWaterfall _fuenteWaterfall = FuenteDeDatosWaterfall.Ninguna;

    /// <summary>
    /// Servicio de waterfall SDR expuesto para enlace de datos.
    /// </summary>
    public IServicioWaterfallSdr ServicioWaterfallSdr => _servicioWaterfallSdr;

    /// <summary>
    /// Crea una nueva instancia del ViewModel del panel SDR.
    /// </summary>
    /// <param name="receptorSdr">Servicio de receptor SDR.</param>
    /// <param name="servicioWaterfall">Servicio de waterfall para visualización de espectro.</param>
    /// <param name="servicioWaterfallSdr">Servicio de waterfall especializado para fuentes SDR.</param>
    /// <param name="logger">Logger para diagnóstico.</param>
    public PanelSdrViewModel(
        IReceptorSdr receptorSdr,
        IServicioWaterfall servicioWaterfall,
        IServicioWaterfallSdr servicioWaterfallSdr,
        ILogger<PanelSdrViewModel> logger,
        IMotorReceptores? motor = null,
        ISalidaAudioSdr? salidaAudio = null)
    {
        _motor = motor;
        _salidaAudio = salidaAudio;
        _receptorSdr = receptorSdr ?? throw new ArgumentNullException(nameof(receptorSdr));
        _servicioWaterfall = servicioWaterfall ?? throw new ArgumentNullException(nameof(servicioWaterfall));
        _servicioWaterfallSdr = servicioWaterfallSdr ?? throw new ArgumentNullException(nameof(servicioWaterfallSdr));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _receptorSdr.MuestrasRecibidas += AlRecibirMuestras;
        if (_motor is not null)
        {
            _motor.AudioProducido += AlProducirAudio;
            _motor.Aviso += texto => EstadoMotor = texto;
        }
    }

    /// <summary>
    /// Arranca el motor con el generador sintetico (modo demo sin hardware): una portadora de AM, una de FM estrecha y una de banda lateral
    /// para probar los receptores virtuales y el audio sin ningun SDR conectado.
    /// </summary>
    [RelayCommand]
    private async Task UsarFuenteDemoAsync()
    {
        if (_motor is null)
        {
            EstadoMotor = "El motor de receptores no esta disponible en esta instalacion.";
            return;
        }

        FuenteIqSintetica demo = new(960_000, 145_000_000, 1, 8192, true) { SigmaRuido = 0.003 };
        demo.Anadir(new AmSintetico(145_100_000, 0.3, 1000, 0.5));
        demo.Anadir(new FmSintetico(144_900_000, 0.3, 700, 3000));
        demo.Anadir(new BandaLateralSintetica(145_250_000, 0.3, 1200, true));
        _motor.AsignarFuente(demo);
        await demo.IniciarAsync().ConfigureAwait(false);
        EstadoConexion = "[OK] Modo demo activo (fuente sintetica).";
        EstadoMotor = "Fuente demo activa. Anada receptores virtuales (por ejemplo 145,100 MHz en AM, 144,900 MHz en FM estrecha).";
    }

    /// <summary>Usa el receptor SoapySDR conectado como fuente del motor de receptores virtuales.</summary>
    [RelayCommand]
    private void UsarReceptorConectadoComoFuente()
    {
        if (_motor is null || !EstaConectado)
        {
            EstadoMotor = "Conecte primero un dispositivo SDR.";
            return;
        }

        _motor.AsignarFuente(new FuenteIqSoapy(_receptorSdr, DispositivoSeleccionado?.ToString() ?? "driver=rtlsdr"));
        EstadoMotor = "El motor usa ahora el receptor conectado como fuente.";
    }

    /// <summary>Crea un receptor virtual con la frecuencia y el modo elegidos; si no cabe, explica el motivo.</summary>
    [RelayCommand]
    private void AgregarReceptor()
    {
        if (_motor is null)
        {
            return;
        }

        try
        {
            ICanalReceptor canal = _motor.CrearCanal(new ConfiguracionCanalReceptor(0, "Rx", NuevoReceptorFrecuencia, NuevoReceptorModo, Destinos: DestinoAudioSdr.Altavoz));
            ReceptoresVirtuales.Add(new ReceptorVirtualItem(canal.Id, Describir(canal.Configuracion)));
            EstadoMotor = $"Receptor {canal.Id} creado.";
        }
        catch (MotorSdrException ex)
        {
            EstadoMotor = ex.Message;
        }
    }

    /// <summary>Elimina un receptor virtual y libera sus recursos.</summary>
    /// <param name="receptor">Receptor a quitar.</param>
    [RelayCommand]
    private void QuitarReceptor(ReceptorVirtualItem? receptor)
    {
        if (_motor is null || receptor is null)
        {
            return;
        }

        if (_motor.EliminarCanal(receptor.Id))
        {
            ReceptoresVirtuales.Remove(receptor);
            EstadoMotor = $"Receptor {receptor.Id} eliminado.";
        }
    }

    private static string Describir(ConfiguracionCanalReceptor c)
        => $"#{c.Id}  {c.FrecuenciaHz / 1e6:F4} MHz  {c.Modo}  ({c.AnchoEfectivoHz:F0} Hz)";

    private void AlProducirAudio(AudioCanalSdr audio)
    {
        if ((audio.Destino & DestinoAudioSdr.Altavoz) != 0)
        {
            _salidaAudio?.Reproducir(audio.Muestras.Span, audio.TasaHz);
        }
    }

    /// <summary>
    /// Conecta al dispositivo SDR seleccionado e inicia la recepción de muestras IQ.
    /// </summary>
    [RelayCommand]
    private async Task ConectarAsync()
    {
        try
        {
            if (DispositivoSeleccionado is null)
            {
                EstadoConexion = "Seleccione un dispositivo SDR primero.";
                return;
            }

            EstadoConexion = "Conectando...";
            string argumentosConexion = $"driver={DispositivoSeleccionado.Controlador}";

            if (!string.IsNullOrWhiteSpace(DispositivoSeleccionado.NumeroSerie))
            {
                argumentosConexion += $",serial={DispositivoSeleccionado.NumeroSerie}";
            }

            await _receptorSdr.ConectarAsync(argumentosConexion).ConfigureAwait(false);

            if (_receptorSdr.EstaConectado)
            {
                await _receptorSdr.ConfigurarFrecuenciaAsync(FrecuenciaCentral).ConfigureAwait(false);
                await _receptorSdr.ConfigurarGananciaAsync(Ganancia).ConfigureAwait(false);
                await _receptorSdr.ConfigurarAnchoDeBandaAsync(AnchoDeBanda).ConfigureAwait(false);
            }

            EstaConectado = _receptorSdr.EstaConectado;

            // Iniciar waterfall SDR automáticamente al conectar
            if (EstaConectado)
            {
                await _servicioWaterfallSdr.IniciarConSdrAsync(_receptorSdr).ConfigureAwait(false);
                FuenteWaterfall = FuenteDeDatosWaterfall.Sdr;
            }

            EstadoConexion = EstaConectado
                ? $"Conectado — {DispositivoSeleccionado.Nombre} — {FrecuenciaCentral / 1_000_000:F3} MHz"
                : "Error al conectar.";

            _logger.LogInformation("SDR conectado: {Dispositivo}.", DispositivoSeleccionado.Nombre);
        }
        catch (Exception ex)
        {
            EstadoConexion = $"Error: {ex.Message}";
            EstaConectado = false;
            _logger.LogError(ex, "Error al conectar al dispositivo SDR.");
        }
    }

    /// <summary>
    /// Desconecta del dispositivo SDR activo.
    /// </summary>
    [RelayCommand]
    private async Task DesconectarAsync()
    {
        try
        {
            EstadoConexion = "Desconectando...";

            // Detener waterfall SDR antes de desconectar
            if (_servicioWaterfallSdr.EstaActivo)
            {
                await _servicioWaterfallSdr.DetenerAsync().ConfigureAwait(false);
                FuenteWaterfall = FuenteDeDatosWaterfall.Ninguna;
            }

            await _receptorSdr.DesconectarAsync().ConfigureAwait(false);
            EstaConectado = false;
            EstadoConexion = "Desconectado";
            _logger.LogInformation("SDR desconectado.");
        }
        catch (Exception ex)
        {
            EstadoConexion = $"Error al desconectar: {ex.Message}";
            _logger.LogError(ex, "Error al desconectar del dispositivo SDR.");
        }
    }

    /// <summary>
    /// Busca los dispositivos SDR disponibles en el sistema.
    /// </summary>
    [RelayCommand]
    private Task BuscarDispositivosAsync()
    {
        try
        {
            EstadoConexion = "Buscando dispositivos SDR...";
            DispositivosDisponibles = _receptorSdr.ObtenerDispositivosDisponibles();

            EstadoConexion = DispositivosDisponibles.Count > 0
                ? $"Se encontraron {DispositivosDisponibles.Count} dispositivo(s) SDR."
                : "No se encontraron dispositivos SDR.";

            _logger.LogInformation("Búsqueda SDR completada. Dispositivos: {Cantidad}.", DispositivosDisponibles.Count);
        }
        catch (Exception ex)
        {
            EstadoConexion = $"Error al buscar: {ex.Message}";
            _logger.LogError(ex, "Error al buscar dispositivos SDR.");
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Cambia la fuente de datos del waterfall entre Audio y SDR.
    /// Si se selecciona SDR, inicia el waterfall SDR con el receptor actual.
    /// Si se selecciona Audio, detiene el waterfall SDR.
    /// </summary>
    [RelayCommand]
    private async Task CambiarFuenteWaterfallAsync()
    {
        try
        {
            if (FuenteWaterfall == FuenteDeDatosWaterfall.Sdr)
            {
                // Cambiar a Audio: detener waterfall SDR
                await _servicioWaterfallSdr.DetenerAsync().ConfigureAwait(false);
                FuenteWaterfall = FuenteDeDatosWaterfall.Audio;
                _logger.LogInformation("Fuente de waterfall cambiada a Audio.");
            }
            else if (EstaConectado)
            {
                // Cambiar a SDR: iniciar waterfall SDR
                await _servicioWaterfallSdr.IniciarConSdrAsync(_receptorSdr).ConfigureAwait(false);
                FuenteWaterfall = FuenteDeDatosWaterfall.Sdr;
                _logger.LogInformation("Fuente de waterfall cambiada a SDR.");
            }
            else
            {
                _logger.LogWarning("No se puede cambiar a SDR sin un dispositivo conectado.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cambiar la fuente del waterfall.");
        }
    }

    /// <summary>
    /// Maneja las muestras IQ recibidas del receptor SDR.
    /// Las reenvía al servicio de waterfall para visualización.
    /// </summary>
    private void AlRecibirMuestras(object? sender, MuestrasSdrEventArgs e)
    {
        // Las muestras IQ se pueden transformar y alimentar al waterfall.
        // El servicio de waterfall procesará las muestras para generar líneas de espectro.
        _logger.LogTrace(
            "Muestras SDR recibidas: {CantidadI} I, {CantidadQ} Q, Fc={Frecuencia} Hz.",
            e.MuestrasI.Length, e.MuestrasQ.Length, e.FrecuenciaCentralHz);
    }

    /// <summary>
    /// Libera los recursos y desuscribe los eventos del receptor SDR.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _receptorSdr.MuestrasRecibidas -= AlRecibirMuestras;
        if (_motor is not null)
        {
            _motor.AudioProducido -= AlProducirAudio;
        }

        _salidaAudio?.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}
