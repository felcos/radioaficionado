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

    /// <summary>Marca el inicio de una carga (limpia el error).</summary>
    protected void IniciarCarga()
    {
        EstaCargando = true;
        HayError = false;
        TextoError = string.Empty;
    }

    /// <summary>Marca el final de una carga correcta.</summary>
    protected void TerminarCarga()
    {
        EstaCargando = false;
        EstaCargado = true;
    }

    /// <summary>Marca el final de una carga fallida con su texto.</summary>
    /// <param name="texto">Texto del error.</param>
    protected void FallarCarga(string texto)
    {
        EstaCargando = false;
        EstaCargado = true;
        HayError = true;
        TextoError = texto;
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
