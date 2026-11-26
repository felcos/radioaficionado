using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Pantalla de conexion: servidor, usuario, contrasena y nombre del telefono; con acceso al modo demostracion.</summary>
public partial class PantallaConexionMobileViewModel : ViewModelBase
{
    private readonly IServicioSesion _sesion;
    private readonly ServicioAjustesMovil _ajustes;
    private readonly IAlmacenSeguroCredencial _almacen;
    private readonly IHiloUi _ui;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Se produce al iniciar sesion con exito.</summary>
    public event Action? SesionIniciada;

    /// <summary>Se produce al elegir el modo demostracion.</summary>
    public event Action? DemoElegida;

    [ObservableProperty]
    private string _servidor = InformacionApp.ServidorPorDefecto;

    [ObservableProperty]
    private string _usuario = string.Empty;

    [ObservableProperty]
    private string _contrasena = string.Empty;

    [ObservableProperty]
    private string _nombreDispositivo = "Mi movil";

    [ObservableProperty]
    private bool _cargando;

    [ObservableProperty]
    private string _error = string.Empty;

    [ObservableProperty]
    private string _aviso = string.Empty;

    /// <summary>Crea la pantalla.</summary>
    /// <param name="sesion">Sesion.</param>
    /// <param name="ajustes">Ajustes (servidor y nombre recordados).</param>
    /// <param name="almacen">Almacen seguro (para avisar si no esta disponible).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    public PantallaConexionMobileViewModel(IServicioSesion sesion, ServicioAjustesMovil ajustes, IAlmacenSeguroCredencial almacen, TextosMovil textos, IHiloUi ui)
    {
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _servidor = _ajustes.Actuales.Servidor;
        _nombreDispositivo = _ajustes.Actuales.NombreDispositivo;
        if (!_almacen.Disponible)
        {
            _aviso = Textos["conexion.sinAlmacen"];
        }
    }

    /// <summary>Muestra el motivo por el que hay que volver a iniciar sesion (revocada, caducada, contrasena cambiada).</summary>
    public void MostrarSesionCaducada()
    {
        Error = Textos["conexion.caducada"];
        Contrasena = string.Empty;
    }

    /// <summary>Inicia sesion con los datos escritos. La contrasena se borra de la pantalla al terminar y nunca se guarda.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task IniciarSesionAsync()
    {
        Error = string.Empty;
        Cargando = true;
        ResultadoSesion resultado;
        try
        {
            resultado = await _sesion.IniciarSesionAsync(Servidor, Usuario, Contrasena, NombreDispositivo).ConfigureAwait(false);
        }
        finally
        {
            _ui.Publicar(() => Cargando = false);
        }

        _ui.Publicar(() =>
        {
            Contrasena = string.Empty;
            if (resultado.Exito)
            {
                _ajustes.Actuales.Servidor = Servidor.Trim();
                _ajustes.Actuales.NombreDispositivo = NombreDispositivo.Trim();
                _ajustes.Guardar();
                Aviso = resultado.AlmacenSeguroDisponible ? string.Empty : Textos["conexion.sinAlmacen"];
                SesionIniciada?.Invoke();
                return;
            }

            Error = TextoDeError(resultado);
        });
    }

    /// <summary>Texto de error de un resultado de sesion (no revela si fallo el usuario o la contrasena).</summary>
    /// <param name="resultado">Resultado.</param>
    /// <returns>Texto traducido.</returns>
    public string TextoDeError(ResultadoSesion resultado) => resultado.Motivo switch
    {
        MotivoSesion.Credenciales => Textos["conexion.error.credenciales"],
        MotivoSesion.Bloqueado => Textos.Formato("conexion.error.bloqueado", resultado.EsperaSegundos),
        MotivoSesion.VersionAntigua => Textos["conexion.error.version"],
        MotivoSesion.Certificado => Textos["conexion.error.certificado"],
        MotivoSesion.Servidor => Textos["conexion.error.servidor"],
        MotivoSesion.Datos => Textos["conexion.error.datos"],
        _ => Textos["conexion.error.red"]
    };

    /// <summary>Entra en el modo demostracion (radio simulada, sin servidor).</summary>
    [RelayCommand]
    public void UsarDemo()
    {
        Error = string.Empty;
        DemoElegida?.Invoke();
    }
}
