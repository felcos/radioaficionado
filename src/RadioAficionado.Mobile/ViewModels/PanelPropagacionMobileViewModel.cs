using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Propagacion;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>
/// Elemento visual que representa la predicción de propagación para una banda HF en la versión móvil.
/// </summary>
public sealed class PrediccionBandaMobileVm
{
    /// <summary>
    /// Nombre descriptivo de la banda (ej. "20 metros").
    /// </summary>
    public string NombreBanda { get; init; } = string.Empty;

    /// <summary>
    /// Nivel de propagación como texto.
    /// </summary>
    public string Nivel { get; init; } = string.Empty;

    /// <summary>
    /// Nombre del color de tema asociado al nivel de propagación (token: correcto, error, aviso, info, serie-N...).
    /// </summary>
    public string ColorNivel { get; init; } = "texto-tenue";

    /// <summary>
    /// Descripción textual de las condiciones esperadas.
    /// </summary>
    public string Descripcion { get; init; } = string.Empty;

    /// <summary>
    /// Mejor hora de propagación formateada.
    /// </summary>
    public string MejorHora { get; init; } = string.Empty;

    /// <summary>
    /// Regiones alcanzables con esta banda.
    /// </summary>
    public string Regiones { get; init; } = string.Empty;
}

/// <summary>
/// ViewModel del panel de Propagación móvil.
/// Muestra los índices solares actuales y predicciones de propagación por banda HF.
/// </summary>
public partial class PanelPropagacionMobileViewModel : ViewModelBase
{
    private readonly IServicioPropagacion _servicioPropagacion;
    private readonly ILogger<PanelPropagacionMobileViewModel> _logger;

    /// <summary>
    /// Colección observable de predicciones por banda HF.
    /// </summary>
    public ObservableCollection<PrediccionBandaMobileVm> Predicciones { get; } = new();

    /// <summary>
    /// Solar Flux Index (60-300). Valores altos favorecen bandas altas de HF.
    /// </summary>
    [ObservableProperty]
    private int _sfi;

    /// <summary>
    /// Índice K planetario (0-9). Valores bajos indican condiciones estables.
    /// </summary>
    [ObservableProperty]
    private int _kp;

    /// <summary>
    /// Índice A planetario. Promedio diario de actividad geomagnética.
    /// </summary>
    [ObservableProperty]
    private int _ap;

    /// <summary>
    /// Número de manchas solares observadas (SSN).
    /// </summary>
    [ObservableProperty]
    private double _ssn;

    /// <summary>
    /// Fecha y hora de la última actualización de los índices solares.
    /// </summary>
    [ObservableProperty]
    private string _ultimaActualizacion = "Sin datos";

    /// <summary>
    /// Texto de estado para la barra inferior del panel.
    /// </summary>
    [ObservableProperty]
    private string _textoEstado = "Esperando datos de propagación...";

    /// <summary>
    /// Indica si se está procesando una operación.
    /// </summary>
    [ObservableProperty]
    private bool _procesando;

    /// <summary>
    /// Color del indicador de SFI según su valor.
    /// </summary>
    [ObservableProperty]
    private string _colorSfi = "texto-tenue";

    /// <summary>
    /// Color del indicador de Kp según su valor.
    /// </summary>
    [ObservableProperty]
    private string _colorKp = "texto-tenue";

    /// <summary>
    /// Texto descriptivo del estado geomagnético.
    /// </summary>
    [ObservableProperty]
    private string _estadoGeomagnetico = "Sin datos";

    /// <summary>
    /// Color del estado geomagnético.
    /// </summary>
    [ObservableProperty]
    private string _colorEstadoGeomagnetico = "texto-tenue";

    /// <summary>Textos traducidos (es/en). Los asigna la ventana principal para que todos los paneles compartan idioma.</summary>
    public RadioAficionado.Mobile.Remoto.TextosMovil Textos { get; set; } = new();

    /// <summary>
    /// Crea el ViewModel del panel de propagación móvil con las dependencias inyectadas.
    /// </summary>
    /// <param name="servicioPropagacion">Servicio de predicción de propagación HF.</param>
    /// <param name="logger">Logger para registro de eventos.</param>
    public PanelPropagacionMobileViewModel(
        IServicioPropagacion servicioPropagacion,
        ILogger<PanelPropagacionMobileViewModel> logger)
    {
        _servicioPropagacion = servicioPropagacion ?? throw new ArgumentNullException(nameof(servicioPropagacion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Consulta los índices solares actuales desde el servicio de propagación.
    /// </summary>
    [RelayCommand]
    private async Task ActualizarIndicesAsync()
    {
        try
        {
            Procesando = true;
            TextoEstado = Textos["prop.estado.consultandoIndices"];

            IndicesSolares indices = await _servicioPropagacion.ObtenerIndicesSolaresAsync(CancellationToken.None);

            Sfi = indices.Sfi;
            Kp = indices.Kp;
            Ap = indices.Ap;
            Ssn = indices.NumeroManchasSolares;
            UltimaActualizacion = indices.FechaActualizacion.ToString("yyyy-MM-dd HH:mm UTC");

            ColorSfi = CalcularColorSfi(indices.Sfi);
            ColorKp = CalcularColorKp(indices.Kp);
            (EstadoGeomagnetico, ColorEstadoGeomagnetico) = CalcularEstadoGeomagnetico(indices, Textos);

            TextoEstado = Textos.Formato("prop.estado.indices", indices.Sfi, indices.Kp);
            _logger.LogInformation("Índices solares actualizados en mobile: SFI={Sfi}, Kp={Kp}, Ap={Ap}",
                indices.Sfi, indices.Kp, indices.Ap);
        }
        catch (Exception ex)
        {
            TextoEstado = Textos.Formato("prop.error.indices", ex.Message);
            _logger.LogError(ex, "Error al obtener índices solares en mobile.");
        }
        finally
        {
            Procesando = false;
        }
    }

    /// <summary>
    /// Consulta las predicciones de propagación para todas las bandas HF.
    /// Usa coordenadas por defecto (centro de España) para predicción general.
    /// </summary>
    [RelayCommand]
    private async Task ActualizarPrediccionesAsync()
    {
        try
        {
            Procesando = true;
            TextoEstado = Textos["prop.estado.calculando"];

            Coordenadas origen = new Coordenadas(40.4168, -3.7038);

            IReadOnlyList<PrediccionBanda> predicciones = await _servicioPropagacion.PredecirPropagacionAsync(
                origen,
                null,
                DateTime.UtcNow,
                CancellationToken.None);

            Predicciones.Clear();
            foreach (PrediccionBanda prediccion in predicciones)
            {
                Predicciones.Add(ConvertirAVm(prediccion, Textos.Idioma));
            }

            TextoEstado = Textos.Formato("prop.estado.predicciones", predicciones.Count);
            _logger.LogInformation("Predicciones de propagación actualizadas en mobile: {CantidadBandas} bandas.",
                predicciones.Count);
        }
        catch (Exception ex)
        {
            TextoEstado = Textos.Formato("prop.error.predicciones", ex.Message);
            _logger.LogError(ex, "Error al calcular predicciones de propagación en mobile.");
        }
        finally
        {
            Procesando = false;
        }
    }

    /// <summary>
    /// Actualiza tanto los índices solares como las predicciones de banda.
    /// </summary>
    [RelayCommand]
    private async Task ActualizarTodoAsync()
    {
        await ActualizarIndicesAsync();
        await ActualizarPrediccionesAsync();
    }

    /// <summary>
    /// Convierte una predicción de dominio a un ViewModel visual móvil.
    /// </summary>
    /// <param name="prediccion">Predicción del dominio.</param>
    /// <param name="idioma">Idioma de los nombres de banda.</param>
    /// <returns>Objeto visual para la lista.</returns>
    private static PrediccionBandaMobileVm ConvertirAVm(PrediccionBanda prediccion, string? idioma)
    {
        string colorNivel = ObtenerColorNivel(prediccion.Nivel);
        string mejorHora = $"{prediccion.MejorHoraInicio:hh\\:mm} - {prediccion.MejorHoraFin:hh\\:mm} UTC";
        string regiones = prediccion.RegionesAlcanzables.Count > 0
            ? string.Join(", ", prediccion.RegionesAlcanzables)
            : "—";

        return new PrediccionBandaMobileVm
        {
            NombreBanda = NombresRadio.Banda(prediccion.Banda.ToString(), idioma),
            Nivel = prediccion.Nivel.ToString(),
            ColorNivel = colorNivel,
            Descripcion = prediccion.Descripcion,
            MejorHora = mejorHora,
            Regiones = regiones
        };
    }

    /// <summary>
    /// Obtiene el color hexadecimal asociado a un nivel de propagación.
    /// </summary>
    private static string ObtenerColorNivel(NivelPropagacion nivel)
    {
        return nivel switch
        {
            NivelPropagacion.Nulo => "error",
            NivelPropagacion.Pobre => "serie-6",
            NivelPropagacion.Regular => "aviso",
            NivelPropagacion.Bueno => "correcto",
            NivelPropagacion.Excelente => "info",
            _ => "texto-tenue"
        };
    }

    /// <summary>
    /// Calcula el color del indicador SFI según su valor.
    /// </summary>
    private static string CalcularColorSfi(int sfi)
    {
        return sfi switch
        {
            >= 150 => "info",
            >= 120 => "correcto",
            >= 90 => "aviso",
            >= 70 => "serie-6",
            _ => "error"
        };
    }

    /// <summary>
    /// Calcula el color del indicador Kp según su valor.
    /// </summary>
    private static string CalcularColorKp(int kp)
    {
        return kp switch
        {
            <= 1 => "info",
            <= 2 => "correcto",
            <= 3 => "aviso",
            <= 5 => "serie-6",
            _ => "error"
        };
    }

    /// <summary>
    /// Calcula el estado geomagnético descriptivo y su color.
    /// </summary>
    private static (string Texto, string Color) CalcularEstadoGeomagnetico(IndicesSolares indices, Remoto.TextosMovil textos)
    {
        if (indices.CondicionesPerturbadas)
        {
            return (textos["prop.geo.perturbado"], "error");
        }

        if (indices.FlujoSolarAlto)
        {
            return (textos["prop.geo.excelente"], "info");
        }

        if (indices.FlujoSolarBajo)
        {
            return (textos["prop.geo.bajo"], "serie-6");
        }

        return (textos["prop.geo.estable"], "correcto");
    }
}
