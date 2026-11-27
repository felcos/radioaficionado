using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.Rig;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// ViewModel para la ventana de configuración de la aplicación.
/// Expone todas las propiedades editables organizadas por pestaña:
/// Estación, Radio, Rotador, Audio, DX Cluster y General.
/// </summary>
public partial class ConfiguracionViewModel : ViewModelBase
{
    private readonly IServicioConfiguracion _servicioConfiguracion;
    private readonly IServicioTemas? _servicioTemas;

    // Ajustes de apariencia que esta ventana aun no edita: se conservan al guardar (no se pisan con el valor por defecto).
    private int _tamanoTexto = 100;
    private string _densidad = PreferenciasApariencia.DensidadComoda;
    private string _reducirMovimiento = PreferenciasApariencia.MovimientoSistema;
    private bool _onboardingCompletado;
    private bool _temaElegidoPorUsuario;
    private bool _cargandoConfiguracion;

    // --- Pestaña activa ---

    /// <summary>Índice de la pestaña activa en el TabControl.</summary>
    [ObservableProperty]
    private int _pestanaActiva;

    // --- Estación ---

    /// <summary>Indicativo propio del operador.</summary>
    [ObservableProperty]
    private string _indicativoPropio = string.Empty;

    /// <summary>Localizador Maidenhead de la estación.</summary>
    [ObservableProperty]
    private string _localizador = string.Empty;

    /// <summary>Región ITU seleccionada.</summary>
    [ObservableProperty]
    private RegionItu _regionItu = RegionItu.Region2;

    /// <summary>Nivel de licencia del operador.</summary>
    [ObservableProperty]
    private NivelLicencia _nivelLicencia = NivelLicencia.Basico;

    /// <summary>Potencia máxima en vatios de la licencia.</summary>
    [ObservableProperty]
    private int _potenciaMaximaVatios = 100;

    /// <summary>Nombre del operador.</summary>
    [ObservableProperty]
    private string _nombreOperador = string.Empty;

    // --- Radio (Rig) ---

    /// <summary>Host del demonio rigctld.</summary>
    [ObservableProperty]
    private string _rigHost = "localhost";

    /// <summary>Puerto TCP de rigctld.</summary>
    [ObservableProperty]
    private int _rigPuerto = 4532;

    /// <summary>Intervalo de polling del radio en ms.</summary>
    [ObservableProperty]
    private int _rigIntervaloPollingMs = 500;

    /// <summary>Potencia máxima del radio en vatios.</summary>
    [ObservableProperty]
    private double _rigPotenciaMaximaVatios = 100.0;

    /// <summary>Timeout de conexión al radio en ms.</summary>
    [ObservableProperty]
    private int _rigTimeoutMs = 5000;

    // --- Rotador ---

    /// <summary>Host del demonio rotctld.</summary>
    [ObservableProperty]
    private string _rotadorHost = "localhost";

    /// <summary>Puerto TCP de rotctld.</summary>
    [ObservableProperty]
    private int _rotadorPuerto = 4533;

    /// <summary>Intervalo de polling del rotador en ms.</summary>
    [ObservableProperty]
    private int _rotadorIntervaloPollingMs = 1000;

    /// <summary>Umbral de cambio en grados del rotador.</summary>
    [ObservableProperty]
    private double _rotadorUmbralCambioGrados = 0.5;

    /// <summary>Timeout de conexión al rotador en ms.</summary>
    [ObservableProperty]
    private int _rotadorTimeoutMs = 5000;

    // --- Audio ---

    /// <summary>Dispositivo de entrada de audio.</summary>
    [ObservableProperty]
    private string _dispositivoEntrada = string.Empty;

    /// <summary>Dispositivo de salida de audio.</summary>
    [ObservableProperty]
    private string _dispositivoSalida = string.Empty;

    /// <summary>Frecuencia de muestreo en Hz.</summary>
    [ObservableProperty]
    private int _frecuenciaMuestreo = 48_000;

    // --- DX Cluster ---

    /// <summary>Servidor del DX Cluster.</summary>
    [ObservableProperty]
    private string _dxClusterServidor = "dxc.ve7cc.net";

    /// <summary>Puerto del servidor DX Cluster.</summary>
    [ObservableProperty]
    private int _dxClusterPuerto = 7300;

    /// <summary>Indicativo para autenticarse en el DX Cluster.</summary>
    [ObservableProperty]
    private string _dxClusterIndicativo = string.Empty;

    /// <summary>Timeout de conexión al DX Cluster en ms.</summary>
    [ObservableProperty]
    private int _dxClusterTimeoutMs = 10_000;

    /// <summary>Retraso de reconexión del DX Cluster en ms.</summary>
    [ObservableProperty]
    private int _dxClusterRetrasoReconexionMs = 5_000;

    /// <summary>Máximo de intentos de reconexión del DX Cluster.</summary>
    [ObservableProperty]
    private int _dxClusterMaxIntentosReconexion = 5;

    // --- General ---

    /// <summary>Ruta de la base de datos.</summary>
    [ObservableProperty]
    private string _rutaBaseDatos = string.Empty;

    /// <summary>Idioma de la interfaz.</summary>
    [ObservableProperty]
    private string _idiomaInterfaz = "es";

    /// <summary>Segundos entre refrescos automaticos de los paneles del Servicio (0 los desactiva). Cambia en caliente y se guarda aparte.</summary>
    [ObservableProperty]
    private decimal? _refrescoPanelesSegundos = OpcionesRefrescoPaneles.Instancia.IntervaloSegundos;

    partial void OnRefrescoPanelesSegundosChanged(decimal? value)
    {
        OpcionesRefrescoPaneles.Instancia.Establecer((int)Math.Round(value ?? 0m));
    }

    /// <summary>Opciones del selector de idioma (registro de idiomas; cada una en su propio idioma).</summary>
    public IReadOnlyList<OpcionIdioma> OpcionesIdioma { get; private set; } = OpcionIdioma.Construir(IdiomasDisponibles.Registro, "es");

    /// <summary>Opcion de idioma elegida en el desplegable.</summary>
    [ObservableProperty]
    private OpcionIdioma? _opcionIdiomaSeleccionada;

    partial void OnOpcionIdiomaSeleccionadaChanged(OpcionIdioma? value)
    {
        if (value is null)
        {
            return;
        }

        IdiomaInterfaz = value.Codigo;
        if (!_cargandoConfiguracion)
        {
            // Los textos que ya tienen traduccion en tiempo de ejecucion cambian al instante; el resto de la
            // interfaz de escritorio cambia al reiniciar (DEUDA.md, "Escritorio i18n").
            TextosConfirmaciones.Instancia.EstablecerIdioma(value.Codigo);
            TextosRig.Instancia.EstablecerIdioma(value.Codigo);
            TextosEscritorio.Instancia.EstablecerIdioma(value.Codigo);
            MensajeEstado = TextosEscritorio.Instancia.Formatear("Esc_Msg_Idioma", value.Nombre);
        }
    }

    /// <summary>
    /// Selecciona en el desplegable el idioma guardado. Si el guardado no esta registrado se usa español.
    /// </summary>
    private void SeleccionarOpcionDeIdioma(string? codigo)
    {
        string resuelto = IdiomasDisponibles.Registro.Resolver(codigo);
        OpcionesIdioma = OpcionIdioma.Construir(IdiomasDisponibles.Registro, resuelto);
        OnPropertyChanged(nameof(OpcionesIdioma));
        OpcionIdiomaSeleccionada = OpcionesIdioma.FirstOrDefault(o => o.Codigo == resuelto);
        IdiomaInterfaz = resuelto;
    }

    /// <summary>Iniciar la aplicación minimizada.</summary>
    [ObservableProperty]
    private bool _iniciarMinimizado;

    /// <summary>Mostrar notificaciones de escritorio.</summary>
    [ObservableProperty]
    private bool _mostrarNotificaciones = true;

    // --- Apariencia ---

    /// <summary>Identificador del tema elegido ("automatico" o un tema del catalogo). Por defecto azul claro.</summary>
    [ObservableProperty]
    private string _temaSeleccionado = CatalogoTemas.IdPorDefecto;

    /// <summary>Opcion de tema seleccionada en el desplegable (sincronizada con <see cref="TemaSeleccionado"/>).</summary>
    [ObservableProperty]
    private OpcionTema? _opcionTemaSeleccionada;

    /// <summary>Texto de ayuda del tema seleccionado (Art. 12).</summary>
    [ObservableProperty]
    private string _ayudaTema = string.Empty;

    /// <summary>Opciones del desplegable de temas.</summary>
    public IReadOnlyList<OpcionTema> OpcionesTema { get; } = OpcionTema.Construir();

    /// <summary>Tamano del texto de la interfaz en porcentaje (100 a 200, de 10 en 10). Se aplica al instante a todas las ventanas.</summary>
    [ObservableProperty]
    private double _tamanoTextoPorcentaje = PreferenciasApariencia.TamanoTextoMinimo;

    /// <summary>Texto de ayuda del tamano de texto (Art. 12).</summary>
    public string AyudaTamanoTexto => $"Tamaño del texto: {(int)TamanoTextoPorcentaje} %. Se aplica al instante y se guarda al pulsar Guardar.";

    partial void OnTamanoTextoPorcentajeChanged(double value)
    {
        int redondeado = (int)Math.Clamp(Math.Round(value / 10.0) * 10, PreferenciasApariencia.TamanoTextoMinimo, PreferenciasApariencia.TamanoTextoMaximo);
        _tamanoTexto = redondeado;
        OnPropertyChanged(nameof(AyudaTamanoTexto));
        if (!_cargandoConfiguracion)
        {
            RadioAficionado.Escritorio.Controles.ZoomInterfaz.EstablecerTexto(redondeado);
        }
    }

    // --- Estado ---

    /// <summary>Mensaje de estado para mostrar al usuario tras guardar/cancelar.</summary>
    [ObservableProperty]
    private string _mensajeEstado = string.Empty;

    /// <summary>Indica si se guardó exitosamente (para cerrar la ventana).</summary>
    [ObservableProperty]
    private bool _guardadoExitoso;

    /// <summary>Valores de RegionItu disponibles para el ComboBox.</summary>
    public IReadOnlyList<RegionItu> RegionesItu { get; } = Enum.GetValues<RegionItu>();

    /// <summary>Valores de NivelLicencia disponibles para el ComboBox.</summary>
    public IReadOnlyList<NivelLicencia> NivelesLicencia { get; } = Enum.GetValues<NivelLicencia>();

    /// <summary>Frecuencias de muestreo comunes disponibles.</summary>
    public IReadOnlyList<int> FrecuenciasMuestreoDisponibles { get; } = [8000, 11025, 22050, 44100, 48000, 96000];

    /// <summary>
    /// Crea el ViewModel de configuración inyectando el servicio de persistencia.
    /// </summary>
    /// <param name="servicioConfiguracion">Servicio para cargar y guardar la configuración.</param>
    /// <param name="servicioTemas">Servicio de temas para el cambio en caliente (opcional: sin el, solo se guarda la preferencia).</param>
    public ConfiguracionViewModel(IServicioConfiguracion servicioConfiguracion, IServicioTemas? servicioTemas = null)
    {
        _servicioConfiguracion = servicioConfiguracion ?? throw new ArgumentNullException(nameof(servicioConfiguracion));
        _servicioTemas = servicioTemas;
        SeleccionarOpcionDeTema(TemaSeleccionado);
    }

    /// <summary>
    /// Al cambiar la opcion del desplegable, actualiza el identificador y la ayuda.
    /// </summary>
    /// <param name="value">Opcion elegida.</param>
    partial void OnOpcionTemaSeleccionadaChanged(OpcionTema? value)
    {
        if (value is not null && !string.Equals(value.Id, TemaSeleccionado, StringComparison.Ordinal))
        {
            TemaSeleccionado = value.Id;
        }
    }

    /// <summary>
    /// Al cambiar el tema aplica el tema en caliente (sin reiniciar) y lo guarda.
    /// </summary>
    /// <param name="value">Identificador de tema elegido.</param>
    partial void OnTemaSeleccionadoChanged(string value)
    {
        SeleccionarOpcionDeTema(value);
        if (_cargandoConfiguracion)
        {
            return;
        }

        _temaElegidoPorUsuario = true;
        if (_servicioTemas is not null)
        {
            _ = AplicarTemaEnCalienteAsync(value);
        }
    }

    private void SeleccionarOpcionDeTema(string id)
    {
        OpcionTema? opcion = OpcionesTema.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));
        if (opcion is not null && !ReferenceEquals(opcion, OpcionTemaSeleccionada))
        {
            OpcionTemaSeleccionada = opcion;
        }

        AyudaTema = opcion?.Descripcion ?? string.Empty;
    }

    private async Task AplicarTemaEnCalienteAsync(string id)
    {
        try
        {
            await _servicioTemas!.CambiarTemaAsync(id);
            MensajeEstado = TextosEscritorio.Instancia.Formatear("Esc_Msg_TemaAplicado", OpcionesTema.FirstOrDefault(o => o.Id == id)?.Nombre ?? id);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            MensajeEstado = TextosEscritorio.Instancia.Formatear("Esc_Msg_TemaError", ex.Message);
        }
    }

    /// <summary>
    /// Carga la configuración desde disco y la aplica a las propiedades del ViewModel.
    /// </summary>
    [RelayCommand]
    private async Task CargarAsync()
    {
        ConfiguracionCompleta config = await _servicioConfiguracion.CargarAsync();
        AplicarDesdeConfiguracion(config);
        MensajeEstado = string.Empty;
    }

    /// <summary>
    /// Guarda la configuración actual en disco.
    /// </summary>
    [RelayCommand]
    private async Task GuardarAsync()
    {
        ConfiguracionCompleta config = ConstruirConfiguracion();
        await _servicioConfiguracion.GuardarAsync(config);
        MensajeEstado = TextosEscritorio.Instancia["Esc_Msg_ConfigGuardada"];
        GuardadoExitoso = true;
    }

    /// <summary>
    /// Cancela los cambios recargando la configuración desde disco.
    /// </summary>
    [RelayCommand]
    private async Task CancelarAsync()
    {
        ConfiguracionCompleta config = await _servicioConfiguracion.CargarAsync();
        AplicarDesdeConfiguracion(config);
        MensajeEstado = TextosEscritorio.Instancia["Esc_Msg_CambiosDescartados"];
    }

    /// <summary>
    /// Aplica los valores de una ConfiguracionCompleta a las propiedades del ViewModel.
    /// </summary>
    private void AplicarDesdeConfiguracion(ConfiguracionCompleta config)
    {
        // Estación
        IndicativoPropio = config.Estacion.IndicativoPropio;
        Localizador = config.Estacion.Localizador;
        RegionItu = config.Estacion.RegionItu;
        NivelLicencia = config.Estacion.NivelLicencia;
        PotenciaMaximaVatios = config.Estacion.PotenciaMaximaVatios;
        NombreOperador = config.Estacion.Nombre;

        // Rig
        RigHost = config.Rig.Host;
        RigPuerto = config.Rig.Puerto;
        RigIntervaloPollingMs = config.Rig.IntervaloPollingMs;
        RigPotenciaMaximaVatios = config.Rig.PotenciaMaximaVatios;
        RigTimeoutMs = config.Rig.TimeoutMs;

        // Rotador
        RotadorHost = config.Rotador.Host;
        RotadorPuerto = config.Rotador.Puerto;
        RotadorIntervaloPollingMs = config.Rotador.IntervaloPollingMs;
        RotadorUmbralCambioGrados = config.Rotador.UmbralCambioGrados;
        RotadorTimeoutMs = config.Rotador.TimeoutMs;

        // Audio
        DispositivoEntrada = config.Audio.DispositivoEntrada;
        DispositivoSalida = config.Audio.DispositivoSalida;
        FrecuenciaMuestreo = config.Audio.FrecuenciaMuestreo;

        // DX Cluster
        DxClusterServidor = config.DxCluster.Servidor;
        DxClusterPuerto = config.DxCluster.Puerto;
        DxClusterIndicativo = config.DxCluster.IndicativoPropio;
        DxClusterTimeoutMs = config.DxCluster.TimeoutMs;
        DxClusterRetrasoReconexionMs = config.DxCluster.RetrasoReconexionMs;
        DxClusterMaxIntentosReconexion = config.DxCluster.MaxIntentosReconexion;

        // General
        RutaBaseDatos = config.General.RutaBaseDatos;
        SeleccionarOpcionDeIdioma(config.General.IdiomaInterfaz);
        IniciarMinimizado = config.General.IniciarMinimizado;
        MostrarNotificaciones = config.General.MostrarNotificaciones;

        // Apariencia (la carga no debe disparar el cambio de tema)
        _cargandoConfiguracion = true;
        try
        {
            TemaSeleccionado = CatalogoTemas.EsPreferenciaValida(config.General.Tema) ? config.General.Tema : CatalogoTemas.IdPorDefecto;
        }
        finally
        {
            _cargandoConfiguracion = false;
        }

        _temaElegidoPorUsuario = config.General.TemaElegidoPorUsuario;
        _tamanoTexto = config.General.TamanoTexto;
        TamanoTextoPorcentaje = config.General.TamanoTexto;
        _densidad = config.General.Densidad;
        _reducirMovimiento = config.General.ReducirMovimiento;
        _onboardingCompletado = config.General.OnboardingCompletado;
    }

    /// <summary>
    /// Construye una ConfiguracionCompleta a partir de las propiedades actuales del ViewModel.
    /// </summary>
    private ConfiguracionCompleta ConstruirConfiguracion()
    {
        return new ConfiguracionCompleta
        {
            Estacion = new ConfiguracionEstacion
            {
                IndicativoPropio = IndicativoPropio,
                Localizador = Localizador,
                RegionItu = RegionItu,
                NivelLicencia = NivelLicencia,
                PotenciaMaximaVatios = PotenciaMaximaVatios,
                Nombre = NombreOperador
            },
            Rig = new ConfiguracionRigDto
            {
                Host = RigHost,
                Puerto = RigPuerto,
                IntervaloPollingMs = RigIntervaloPollingMs,
                PotenciaMaximaVatios = RigPotenciaMaximaVatios,
                TimeoutMs = RigTimeoutMs
            },
            Rotador = new ConfiguracionRotadorDto
            {
                Host = RotadorHost,
                Puerto = RotadorPuerto,
                IntervaloPollingMs = RotadorIntervaloPollingMs,
                UmbralCambioGrados = RotadorUmbralCambioGrados,
                TimeoutMs = RotadorTimeoutMs
            },
            Audio = new ConfiguracionAudio
            {
                DispositivoEntrada = DispositivoEntrada,
                DispositivoSalida = DispositivoSalida,
                FrecuenciaMuestreo = FrecuenciaMuestreo
            },
            DxCluster = new ConfiguracionDxClusterDto
            {
                Servidor = DxClusterServidor,
                Puerto = DxClusterPuerto,
                IndicativoPropio = DxClusterIndicativo,
                TimeoutMs = DxClusterTimeoutMs,
                RetrasoReconexionMs = DxClusterRetrasoReconexionMs,
                MaxIntentosReconexion = DxClusterMaxIntentosReconexion
            },
            General = new ConfiguracionGeneral
            {
                RutaBaseDatos = RutaBaseDatos,
                IdiomaInterfaz = IdiomaInterfaz,
                IniciarMinimizado = IniciarMinimizado,
                MostrarNotificaciones = MostrarNotificaciones,
                Tema = TemaSeleccionado,
                TemaElegidoPorUsuario = _temaElegidoPorUsuario,
                TamanoTexto = _tamanoTexto,
                Densidad = _densidad,
                ReducirMovimiento = _reducirMovimiento,
                OnboardingCompletado = _onboardingCompletado
            }
        };
    }
}
