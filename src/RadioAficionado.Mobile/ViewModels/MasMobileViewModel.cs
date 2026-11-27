using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Secciones de la pestana "Mas".</summary>
public enum SeccionMas
{
    /// <summary>Menu con las secciones.</summary>
    Menu,

    /// <summary>Estacion compartida.</summary>
    Estacion,

    /// <summary>Emergencias.</summary>
    Emergencias,

    /// <summary>Servicios en linea.</summary>
    Servicios,

    /// <summary>Consulta rapida del logbook.</summary>
    Consulta
}

/// <summary>
/// Pestana "Mas": menu que agrupa las pantallas secundarias (estacion compartida, emergencias, servicios en linea y consulta rapida)
/// para no saturar la barra inferior. Cada seccion tiene un boton de volver.
/// </summary>
public partial class MasMobileViewModel : ViewModelBase
{
    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Estacion compartida.</summary>
    public PanelEstacionMobileViewModel Estacion { get; }

    /// <summary>Emergencias.</summary>
    public PanelEmergenciasMobileViewModel Emergencias { get; }

    /// <summary>Servicios en linea.</summary>
    public PanelServiciosLineaMobileViewModel Servicios { get; }

    /// <summary>Consulta rapida.</summary>
    public ConsultaRapidaMobileViewModel Consulta { get; }

    /// <summary>Seccion abierta.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EnMenu), nameof(VerEstacion), nameof(VerEmergencias), nameof(VerServicios), nameof(VerConsulta), nameof(TituloSeccion))]
    private SeccionMas _seccion = SeccionMas.Menu;

    /// <summary>Se muestra el menu.</summary>
    public bool EnMenu => Seccion == SeccionMas.Menu;

    /// <summary>Se muestra la estacion compartida.</summary>
    public bool VerEstacion => Seccion == SeccionMas.Estacion;

    /// <summary>Se muestran las emergencias.</summary>
    public bool VerEmergencias => Seccion == SeccionMas.Emergencias;

    /// <summary>Se muestran los servicios en linea.</summary>
    public bool VerServicios => Seccion == SeccionMas.Servicios;

    /// <summary>Se muestra la consulta rapida.</summary>
    public bool VerConsulta => Seccion == SeccionMas.Consulta;

    /// <summary>Titulo de la seccion abierta.</summary>
    public string TituloSeccion => Seccion switch
    {
        SeccionMas.Estacion => Textos["mas.estacion"],
        SeccionMas.Emergencias => Textos["mas.emergencias"],
        SeccionMas.Servicios => Textos["mas.servicios"],
        SeccionMas.Consulta => Textos["mas.consulta"],
        _ => Textos["mas.titulo"]
    };

    /// <summary>Crea la pestana.</summary>
    /// <param name="estacion">Estacion compartida.</param>
    /// <param name="emergencias">Emergencias.</param>
    /// <param name="servicios">Servicios en linea.</param>
    /// <param name="consulta">Consulta rapida.</param>
    /// <param name="textos">Textos.</param>
    public MasMobileViewModel(
        PanelEstacionMobileViewModel estacion,
        PanelEmergenciasMobileViewModel emergencias,
        PanelServiciosLineaMobileViewModel servicios,
        ConsultaRapidaMobileViewModel consulta,
        TextosMovil textos)
    {
        Estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        Emergencias = emergencias ?? throw new ArgumentNullException(nameof(emergencias));
        Servicios = servicios ?? throw new ArgumentNullException(nameof(servicios));
        Consulta = consulta ?? throw new ArgumentNullException(nameof(consulta));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        Textos.PropertyChanged += (_, _) => OnPropertyChanged(nameof(TituloSeccion));
    }

    /// <summary>Abre una seccion y carga sus datos.</summary>
    /// <param name="seccion">Seccion.</param>
    /// <returns>Tarea.</returns>
    public async Task AbrirAsync(SeccionMas seccion)
    {
        Seccion = seccion;
        switch (seccion)
        {
            case SeccionMas.Estacion:
                await Estacion.ActualizarAsync().ConfigureAwait(true);
                break;
            case SeccionMas.Servicios:
                await Servicios.CargarSpotsAsync(false).ConfigureAwait(true);
                await Servicios.CargarConcursosAsync(false).ConfigureAwait(true);
                break;
            case SeccionMas.Consulta:
                Consulta.ActualizarRadio();
                break;
            case SeccionMas.Emergencias:
                await Emergencias.ProcesarColaAsync().ConfigureAwait(true);
                break;
        }
    }

    /// <summary>Abre la estacion compartida.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AbrirEstacionAsync() => AbrirAsync(SeccionMas.Estacion);

    /// <summary>Abre las emergencias.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AbrirEmergenciasAsync() => AbrirAsync(SeccionMas.Emergencias);

    /// <summary>Abre los servicios en linea.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AbrirServiciosAsync() => AbrirAsync(SeccionMas.Servicios);

    /// <summary>Abre la consulta rapida.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AbrirConsultaAsync() => AbrirAsync(SeccionMas.Consulta);

    /// <summary>Vuelve al menu.</summary>
    [RelayCommand]
    public void Volver() => Seccion = SeccionMas.Menu;
}
