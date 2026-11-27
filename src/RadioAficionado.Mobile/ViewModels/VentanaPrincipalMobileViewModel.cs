using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>
/// ViewModel principal de la aplicación móvil.
/// Gestiona la navegación entre las pestañas: Radio, Espectro, Decodificaciones, Logbook, Mapa, Propagación y Ajustes.
/// Incluye el control REMOTO de la radio de casa (a través de la web, PRP movil-control-remoto); sigue sin controlar hardware
/// local (rig, audio, rotador) ni DX Cluster.
/// </summary>
public partial class VentanaPrincipalMobileViewModel : ViewModelBase
{
    private readonly ILogger<VentanaPrincipalMobileViewModel> _logger;
    private readonly IServicioTemas? _servicioTemas;
    private bool _sincronizandoTema;

    /// <summary>
    /// Título de la aplicación mostrado en la cabecera.
    /// </summary>
    [ObservableProperty]
    private string _titulo = "RadioAficionado Mobile";

    /// <summary>
    /// Índice de la pestaña seleccionada actualmente.
    /// 0 = Radio, 1 = Espectro, 2 = Decodificaciones, 3 = Logbook, 4 = Mapa, 5 = Propagación, 6 = Ajustes, 7 = Más.
    /// </summary>
    [ObservableProperty]
    private int _pestanaSeleccionada;

    /// <summary>Opciones del desplegable de temas.</summary>
    public IReadOnlyList<OpcionTema> OpcionesTema { get; } = OpcionTema.Construir();

    /// <summary>Opción de tema seleccionada; al cambiarla el tema se aplica en caliente y se guarda.</summary>
    [ObservableProperty]
    private OpcionTema? _opcionTemaSeleccionada;

    /// <summary>Texto de ayuda del tema seleccionado (Art. 12).</summary>
    [ObservableProperty]
    private string _ayudaTema = string.Empty;

    /// <summary>Mensaje de estado del cambio de tema.</summary>
    [ObservableProperty]
    private string _mensajeTema = string.Empty;

    /// <summary>
    /// ViewModel del panel de Logbook móvil.
    /// </summary>
    public PanelLogbookMobileViewModel PanelLogbook { get; }

    /// <summary>
    /// Pestaña "Más" (7): estación compartida, emergencias, servicios en línea y consulta rápida (null si no se inyectó).
    /// </summary>
    public MasMobileViewModel? Mas { get; }

    /// <summary>
    /// ViewModel del panel de Mapa móvil.
    /// </summary>
    public PanelMapaMobileViewModel PanelMapa { get; }

    /// <summary>
    /// ViewModel del panel de Propagación móvil.
    /// </summary>
    public PanelPropagacionMobileViewModel PanelPropagacion { get; }

    /// <summary>
    /// Crea el ViewModel principal móvil con las dependencias inyectadas.
    /// </summary>
    /// <param name="logger">Logger para registro de eventos.</param>
    /// <param name="panelLogbook">ViewModel del logbook móvil.</param>
    /// <param name="panelMapa">ViewModel del mapa móvil.</param>
    /// <param name="panelPropagacion">ViewModel de propagación móvil.</param>
    /// <param name="servicioTemas">Servicio de temas (opcional: sin él el selector no hace nada).</param>
    /// <param name="remotos">Servicios y paneles del control remoto (opcional: sin ellos solo están Logbook, Mapa y Propagación).</param>
    /// <param name="mas">Pestaña "Más" con estación compartida, emergencias, servicios en línea y consulta rápida (opcional).</param>
    public VentanaPrincipalMobileViewModel(
        ILogger<VentanaPrincipalMobileViewModel> logger,
        PanelLogbookMobileViewModel panelLogbook,
        PanelMapaMobileViewModel panelMapa,
        PanelPropagacionMobileViewModel panelPropagacion,
        IServicioTemas? servicioTemas = null,
        RemotosMovil? remotos = null,
        MasMobileViewModel? mas = null)
    {
        Mas = mas;
        Remotos = remotos;
        Textos = remotos?.Textos ?? new TextosMovil();
        _mostrarConexion = remotos is not null;
        if (remotos is not null)
        {
            ConectarRemotos(remotos);
        }

        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        PanelLogbook = panelLogbook ?? throw new ArgumentNullException(nameof(panelLogbook));
        PanelMapa = panelMapa ?? throw new ArgumentNullException(nameof(panelMapa));
        PanelPropagacion = panelPropagacion ?? throw new ArgumentNullException(nameof(panelPropagacion));
        PanelLogbook.Textos = Textos;
        PanelMapa.Textos = Textos;
        PanelPropagacion.Textos = Textos;

        _servicioTemas = servicioTemas;
        if (_servicioTemas is not null)
        {
            SincronizarOpcionDeTema();
            _servicioTemas.TemaCambiado += (_, _) => SincronizarOpcionDeTema();
        }

        _logger.LogInformation("Aplicación móvil RadioAficionado iniciada.");
    }

    /// <summary>
    /// Al elegir otra opción del desplegable aplica el tema en caliente y lo guarda.
    /// </summary>
    /// <param name="value">Opción elegida.</param>
    partial void OnOpcionTemaSeleccionadaChanged(OpcionTema? value)
    {
        AyudaTema = value?.Descripcion ?? string.Empty;
        if (_sincronizandoTema || value is null || _servicioTemas is null)
        {
            return;
        }

        _ = AplicarTemaAsync(value);
    }

    private void SincronizarOpcionDeTema()
    {
        _sincronizandoTema = true;
        try
        {
            string preferencia = _servicioTemas?.Preferencia ?? CatalogoTemas.IdPorDefecto;
            OpcionTemaSeleccionada = OpcionesTema.FirstOrDefault(o => string.Equals(o.Id, preferencia, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _sincronizandoTema = false;
        }
    }

    private async Task AplicarTemaAsync(OpcionTema opcion)
    {
        try
        {
            await _servicioTemas!.CambiarTemaAsync(opcion.Id);
            MensajeTema = $"Tema aplicado: {opcion.Nombre}.";
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo aplicar o guardar el tema {Tema}.", opcion.Id);
            MensajeTema = "No se pudo aplicar o guardar el tema.";
        }
    }

    /// <summary>
    /// Navega a la pestaña de Radio.
    /// </summary>
    [RelayCommand]
    private void NavegarARadio()
    {
        PestanaSeleccionada = 0;
    }

    /// <summary>
    /// Navega a la pestaña de Espectro.
    /// </summary>
    [RelayCommand]
    private void NavegarAEspectro()
    {
        PestanaSeleccionada = 1;
    }

    /// <summary>
    /// Navega a la pestaña de Decodificaciones.
    /// </summary>
    [RelayCommand]
    private void NavegarADecodificaciones()
    {
        PestanaSeleccionada = 2;
    }

    /// <summary>
    /// Navega a la pestaña de Logbook.
    /// </summary>
    [RelayCommand]
    private void NavegarALogbook()
    {
        PestanaSeleccionada = 3;
    }

    /// <summary>
    /// Navega a la pestaña de Mapa.
    /// </summary>
    [RelayCommand]
    private void NavegarAMapa()
    {
        PestanaSeleccionada = 4;
    }

    /// <summary>
    /// Navega a la pestaña de Propagación.
    /// </summary>
    [RelayCommand]
    private void NavegarAPropagacion()
    {
        PestanaSeleccionada = 5;
    }

    /// <summary>
    /// Navega a la pestaña de Configuración.
    /// </summary>
    [RelayCommand]
    private void NavegarAConfiguracion()
    {
        PestanaSeleccionada = 6;
    }

    /// <summary>
    /// Navega a la pestaña "Más".
    /// </summary>
    [RelayCommand]
    private void NavegarAMas()
    {
        PestanaSeleccionada = 7;
    }
}
