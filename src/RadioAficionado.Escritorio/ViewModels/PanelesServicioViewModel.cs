namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Agrupa los paneles de Escritorio que consumen la API local del Servicio (Herramientas, Emergencias, Servicios en linea,
/// Correo y Estacion compartida, mas SDR del Servicio, formularios y red de emergencia, redaccion de correo y memorias) para
/// anadirlos a la ventana principal con un unico parametro opcional.
/// </summary>
public sealed class PanelesServicioViewModel : ViewModelBase
{
    /// <summary>Crea el contenedor.</summary>
    /// <param name="herramientas">Panel de herramientas.</param>
    /// <param name="emergencias">Panel de emergencias.</param>
    /// <param name="serviciosLinea">Panel de servicios en linea.</param>
    /// <param name="correo">Panel de correo de radio.</param>
    /// <param name="estacion">Panel de estacion compartida.</param>
    /// <param name="sdr">Panel SDR del Servicio.</param>
    /// <param name="formulariosEmergencia">Panel de formularios de emergencia.</param>
    /// <param name="redEmergencia">Panel de red de emergencia (sesiones y check-ins).</param>
    /// <param name="redactarCorreo">Panel de redaccion de correo de radio.</param>
    /// <param name="memorias">Panel de memorias (edicion, importacion y exportacion).</param>
    public PanelesServicioViewModel(
        PanelHerramientasViewModel herramientas,
        PanelEmergenciasViewModel emergencias,
        PanelServiciosLineaViewModel serviciosLinea,
        PanelCorreoViewModel correo,
        PanelEstacionCompartidaViewModel estacion,
        PanelSdrServicioViewModel sdr,
        PanelEmergenciasFormulariosViewModel formulariosEmergencia,
        PanelEmergenciasRedViewModel redEmergencia,
        PanelCorreoRedactarViewModel redactarCorreo,
        PanelMemoriasViewModel memorias)
    {
        Herramientas = herramientas ?? throw new ArgumentNullException(nameof(herramientas));
        Emergencias = emergencias ?? throw new ArgumentNullException(nameof(emergencias));
        ServiciosLinea = serviciosLinea ?? throw new ArgumentNullException(nameof(serviciosLinea));
        Correo = correo ?? throw new ArgumentNullException(nameof(correo));
        Estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        Sdr = sdr ?? throw new ArgumentNullException(nameof(sdr));
        FormulariosEmergencia = formulariosEmergencia ?? throw new ArgumentNullException(nameof(formulariosEmergencia));
        RedEmergencia = redEmergencia ?? throw new ArgumentNullException(nameof(redEmergencia));
        RedactarCorreo = redactarCorreo ?? throw new ArgumentNullException(nameof(redactarCorreo));
        Memorias = memorias ?? throw new ArgumentNullException(nameof(memorias));
    }

    /// <summary>Textos localizados de los paneles (para las cabeceras de pestana).</summary>
    public TextosPaneles Textos { get; } = TextosPaneles.Instancia;

    /// <summary>Panel de herramientas (calculadoras y memorias).</summary>
    public PanelHerramientasViewModel Herramientas { get; }

    /// <summary>Panel de emergencias.</summary>
    public PanelEmergenciasViewModel Emergencias { get; }

    /// <summary>Panel de servicios en linea.</summary>
    public PanelServiciosLineaViewModel ServiciosLinea { get; }

    /// <summary>Panel de correo de radio.</summary>
    public PanelCorreoViewModel Correo { get; }

    /// <summary>Panel de estacion compartida.</summary>
    public PanelEstacionCompartidaViewModel Estacion { get; }

    /// <summary>Panel SDR del Servicio (fuente IQ, receptores, grabacion e invitaciones).</summary>
    public PanelSdrServicioViewModel Sdr { get; }

    /// <summary>Panel de formularios de emergencia (rellenar y enviar).</summary>
    public PanelEmergenciasFormulariosViewModel FormulariosEmergencia { get; }

    /// <summary>Panel de red de emergencia (sesiones y check-ins).</summary>
    public PanelEmergenciasRedViewModel RedEmergencia { get; }

    /// <summary>Panel de redaccion de correo de radio.</summary>
    public PanelCorreoRedactarViewModel RedactarCorreo { get; }

    /// <summary>Panel de memorias (edicion, importacion y exportacion).</summary>
    public PanelMemoriasViewModel Memorias { get; }
}
