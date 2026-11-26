using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Lista de decodificaciones de la radio de casa con filtros (indicativo, banda, modo, solo CQ), exportacion y toque para sintonizar.</summary>
public partial class PanelDecodificacionesMobileViewModel : ViewModelBase
{
    private const int Maximo = 500;
    private readonly IClienteRelay _relay;
    private readonly ServicioAjustesMovil _ajustes;
    private readonly IAlmacenLocal _almacen;
    private readonly IHiloUi _ui;
    private readonly IServicioSesion? _sesion;
    private readonly List<FilaDecodificacion> _todas = new();
    private bool _pausadoPorSegundoPlano;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Servidor de la sesion actual (null en la demostracion o sin sesion).</summary>
    public Uri? ServidorSesion => _sesion?.Servidor;

    /// <summary>true si se esta recibiendo decodificaciones.</summary>
    public bool Activo { get; private set; }

    /// <summary>Filas que cumplen los filtros (mas recientes primero).</summary>
    public ObservableCollection<FilaDecodificacion> Visibles { get; } = new();

    /// <summary>Bandas disponibles para filtrar (la primera es "todas" y se representa con cadena vacia).</summary>
    public ObservableCollection<string> BandasFiltro { get; } = new() { string.Empty };

    /// <summary>Modos disponibles para filtrar.</summary>
    public ObservableCollection<string> ModosFiltro { get; } = new() { string.Empty };

    [ObservableProperty]
    private string _indicativoFiltro = string.Empty;

    [ObservableProperty]
    private string _bandaFiltro = string.Empty;

    [ObservableProperty]
    private string _modoFiltro = string.Empty;

    [ObservableProperty]
    private bool _soloCq;

    [ObservableProperty]
    private bool _vacio = true;

    [ObservableProperty]
    private bool _vacioPorFiltro;

    [ObservableProperty]
    private string _mensaje = string.Empty;

    [ObservableProperty]
    private string _textoExportado = string.Empty;

    /// <summary>Crea el panel.</summary>
    /// <param name="relay">Cliente del relay.</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="almacen">Almacen local (exportacion).</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    /// <param name="sesion">Sesion (servidor para abrir la ficha del indicativo), opcional.</param>
    public PanelDecodificacionesMobileViewModel(IClienteRelay relay, TextosMovil textos, ServicioAjustesMovil ajustes, IAlmacenLocal almacen, IHiloUi ui, IServicioSesion? sesion = null)
    {
        _sesion = sesion;
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _relay.MensajeRecibido += mensaje => _ui.Publicar(() => Anadir(mensaje));
        _relay.EstadoCambiado += async estado =>
        {
            if (estado == EstadoConexionRelay.Conectado && Activo && !_pausadoPorSegundoPlano)
            {
                await _relay.SuscribirDecodificacionesAsync(true).ConfigureAwait(false);
            }
        };
    }

    /// <summary>Empieza a recibir decodificaciones.</summary>
    /// <returns>Tarea.</returns>
    public async Task ActivarAsync()
    {
        Activo = true;
        if (!_pausadoPorSegundoPlano)
        {
            await _relay.SuscribirDecodificacionesAsync(true).ConfigureAwait(false);
        }
    }

    /// <summary>Deja de recibir decodificaciones.</summary>
    /// <returns>Tarea.</returns>
    public async Task DesactivarAsync()
    {
        Activo = false;
        await _relay.SuscribirDecodificacionesAsync(false).ConfigureAwait(false);
    }

    /// <summary>La app pasa a segundo plano: no se reciben decodificaciones.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlPasarASegundoPlanoAsync()
    {
        _pausadoPorSegundoPlano = true;
        await _relay.SuscribirDecodificacionesAsync(false).ConfigureAwait(false);
    }

    /// <summary>La app vuelve a primer plano.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlVolverAPrimerPlanoAsync()
    {
        _pausadoPorSegundoPlano = false;
        if (Activo)
        {
            await _relay.SuscribirDecodificacionesAsync(true).ConfigureAwait(false);
        }
    }

    /// <summary>Anade una decodificacion recibida (hora, modo, banda y frecuencia de dial al llegar).</summary>
    /// <param name="mensaje">Mensaje del servidor.</param>
    public void Anadir(MensajeDecodificadoRemotoDto mensaje)
    {
        long dial = _relay.UltimoEstadoRig?.FrecuenciaHz ?? 0;
        string banda = dial > 0 ? AnalizadorFrecuencia.Banda(dial) : string.Empty;
        FilaDecodificacion fila = new(
            mensaje.MarcaDeTiempo, mensaje.Modo ?? string.Empty, dial, banda, mensaje.Texto ?? string.Empty,
            mensaje.IndicativoEmisor, mensaje.Snr, mensaje.FrecuenciaAudioHz);
        _todas.Add(fila);
        if (_todas.Count > Maximo)
        {
            _todas.RemoveAt(0);
        }

        if (!string.IsNullOrEmpty(fila.Banda) && !BandasFiltro.Contains(fila.Banda))
        {
            BandasFiltro.Add(fila.Banda);
        }

        if (!string.IsNullOrEmpty(fila.Modo) && !ModosFiltro.Contains(fila.Modo))
        {
            ModosFiltro.Add(fila.Modo);
        }

        Reaplicar();
    }

    partial void OnIndicativoFiltroChanged(string value) => Reaplicar();

    partial void OnBandaFiltroChanged(string value) => Reaplicar();

    partial void OnModoFiltroChanged(string value) => Reaplicar();

    partial void OnSoloCqChanged(bool value) => Reaplicar();

    private void Reaplicar()
    {
        Visibles.Clear();
        foreach (FilaDecodificacion fila in Enumerable.Reverse(_todas))
        {
            if (FiltroDecodificaciones.Cumple(fila, IndicativoFiltro, BandaFiltro, ModoFiltro, SoloCq))
            {
                Visibles.Add(fila);
            }
        }

        Vacio = _todas.Count == 0;
        VacioPorFiltro = _todas.Count > 0 && Visibles.Count == 0;
    }

    /// <summary>Limpia todos los filtros.</summary>
    [RelayCommand]
    public void LimpiarFiltros()
    {
        IndicativoFiltro = string.Empty;
        BandaFiltro = string.Empty;
        ModoFiltro = string.Empty;
        SoloCq = false;
    }

    /// <summary>Exporta las decodificaciones visibles a un archivo de texto local y deja el texto disponible para compartir.</summary>
    [RelayCommand]
    public void Exportar()
    {
        string texto = FiltroDecodificaciones.Exportar(Visibles.Reverse());
        TextoExportado = texto;
        _almacen.Guardar("decodificaciones-export", texto);
        Mensaje = Textos.Formato("decod.exportado", Visibles.Count);
    }

    /// <summary>Sintoniza la frecuencia en la que se recibio una decodificacion.</summary>
    /// <param name="fila">Fila tocada.</param>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task SintonizarAsync(FilaDecodificacion? fila)
    {
        if (fila is null || fila.FrecuenciaHz <= 0)
        {
            return;
        }

        RespuestaRemotoRig respuesta = await ComandosRadio.SintonizarAsync(_relay, fila.FrecuenciaHz).ConfigureAwait(false);
        _ui.Publicar(() => Mensaje = respuesta.Exitoso ? string.Empty : Textos.Formato("radio.rechazado", respuesta.MensajeError ?? "-"));
    }

    /// <summary>Direccion de la ficha del indicativo en la web del proyecto (solo http o https del propio servidor).</summary>
    /// <param name="servidor">Servidor de la sesion.</param>
    /// <param name="fila">Fila con indicativo.</param>
    /// <returns>Direccion o null si la fila no tiene indicativo.</returns>
    public static Uri? FichaUrl(Uri servidor, FilaDecodificacion fila)
    {
        if (string.IsNullOrWhiteSpace(fila.Indicativo))
        {
            return null;
        }

        return new Uri(servidor, "Operadores/Perfil?indicativo=" + Uri.EscapeDataString(fila.Indicativo.Trim()));
    }
}
