using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Dispositivo mostrado en la lista de ajustes.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nombre">Nombre del telefono.</param>
/// <param name="Plataforma">android o ios.</param>
/// <param name="EsEste">true si es este telefono.</param>
/// <param name="Revocado">true si esta revocado.</param>
/// <param name="Nuevo">true si el propietario aun no lo ha confirmado.</param>
/// <param name="UltimoUso">Ultimo uso.</param>
public sealed record DispositivoItem(Guid Id, string Nombre, string Plataforma, bool EsEste, bool Revocado, bool Nuevo, DateTime? UltimoUso)
{
    /// <summary>Etiqueta traducida de "este telefono".</summary>
    public string EtiquetaEste { get; init; } = string.Empty;

    /// <summary>Etiqueta traducida de "nuevo".</summary>
    public string EtiquetaNuevo { get; init; } = string.Empty;

    /// <summary>Etiqueta traducida de "revocado".</summary>
    public string EtiquetaRevocado { get; init; } = string.Empty;

    /// <summary>Nombre accesible del boton de revocar.</summary>
    public string AccionRevocar { get; init; } = string.Empty;

    /// <summary>true si se puede revocar desde la lista.</summary>
    public bool PuedeRevocar => !Revocado;
}

/// <summary>Ajustes de la app movil: sesion y dispositivos, consumo de datos, idioma, avisos, modos de operacion, push y registro de transmisiones.</summary>
public partial class AjustesMobileViewModel : ViewModelBase
{
    private readonly IServicioSesion _sesion;
    private readonly ServicioAjustesMovil _ajustes;
    private readonly ServicioConsumoDatos _consumo;
    private readonly RegistroTransmisionesLocal _registro;
    private readonly IRegistroPushMovil _push;
    private readonly IClienteRelay _relay;
    private readonly IConfirmacionBiometrica _biometria;
    private readonly IAlmacenLocal _almacen;
    private readonly IHiloUi _ui;
    private bool _cargando = true;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Dispositivos de la cuenta.</summary>
    public ObservableCollection<DispositivoItem> Dispositivos { get; } = new();

    /// <summary>Idiomas disponibles.</summary>
    public IReadOnlyList<string> Idiomas { get; } = TextosMovil.IdiomasAdmitidos;

    /// <summary>Tamanos de interfaz disponibles (porcentaje).</summary>
    public IReadOnlyList<string> OpcionesEscala { get; } = ServicioAjustesMovil.EscalasPermitidas.Select(e => e.ToString(CultureInfo.InvariantCulture)).ToList();

    /// <summary>Factor de escala de la interfaz (1.0 a 1.5) que aplica la ventana principal.</summary>
    public double EscalaInterfaz => int.TryParse(EscalaTexto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct) ? pct / 100.0 : 1.0;

    /// <summary>Opciones del modo de una mano.</summary>
    public IReadOnlyList<string> OpcionesUnaMano { get; } = new[] { "ninguno", "izquierda", "derecha" };

    /// <summary>Se produce cuando la sesion de este telefono se cierra desde los ajustes.</summary>
    public event Action? SesionCerrada;

    [ObservableProperty]
    private string _servidor = string.Empty;

    [ObservableProperty]
    private string _servidorTexto = string.Empty;

    [ObservableProperty]
    private string _cuentaTexto = string.Empty;

    [ObservableProperty]
    private string _cuenta = string.Empty;

    [ObservableProperty]
    private bool _sesionActiva;

    [ObservableProperty]
    private bool _dispositivosCargando;

    [ObservableProperty]
    private string _dispositivosMensaje = string.Empty;

    [ObservableProperty]
    private string _consumoSesionTexto = string.Empty;

    [ObservableProperty]
    private string _consumoDiaTexto = string.Empty;

    [ObservableProperty]
    private bool _bajoConsumo;

    [ObservableProperty]
    private string _idioma = "es";

    [ObservableProperty]
    private double _umbralSwr = 3.0;

    [ObservableProperty]
    private bool _vibracion = true;

    [ObservableProperty]
    private bool _biometriaParaArmar;

    [ObservableProperty]
    private bool _biometriaDisponible;

    [ObservableProperty]
    private string _unaMano = "ninguno";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EscalaInterfaz))]
    private string _escalaTexto = "100";

    [ObservableProperty]
    private bool _reducirMovimiento;

    [ObservableProperty]
    private bool _modoPortatil;

    [ObservableProperty]
    private bool _pantallaEncendida;

    [ObservableProperty]
    private bool _pushActivadas;

    [ObservableProperty]
    private bool _pushDisponible;

    [ObservableProperty]
    private string _pushMensaje = string.Empty;

    [ObservableProperty]
    private string _registroTexto = string.Empty;

    [ObservableProperty]
    private string _registroMensaje = string.Empty;

    [ObservableProperty]
    private string _versionTexto = string.Empty;

    /// <summary>Crea el panel de ajustes.</summary>
    /// <param name="sesion">Sesion.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="consumo">Consumo de datos.</param>
    /// <param name="registro">Registro de transmisiones.</param>
    /// <param name="push">Registro push.</param>
    /// <param name="relay">Cliente del relay (demostracion).</param>
    /// <param name="biometria">Biometria.</param>
    /// <param name="almacen">Almacen local (exportacion).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    public AjustesMobileViewModel(
        IServicioSesion sesion,
        ServicioAjustesMovil ajustes,
        ServicioConsumoDatos consumo,
        RegistroTransmisionesLocal registro,
        IRegistroPushMovil push,
        IClienteRelay relay,
        IConfirmacionBiometrica biometria,
        IAlmacenLocal almacen,
        TextosMovil textos,
        IHiloUi ui)
    {
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _consumo = consumo ?? throw new ArgumentNullException(nameof(consumo));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _push = push ?? throw new ArgumentNullException(nameof(push));
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        _biometria = biometria ?? throw new ArgumentNullException(nameof(biometria));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));

        _consumo.Cambiado += () => _ui.Publicar(ActualizarConsumo);
        Textos.PropertyChanged += (_, _) => _ui.Publicar(() =>
        {
            ActualizarConsumo();
            ActualizarRegistro();
            VersionTexto = Textos.Formato("ajustes.version", InformacionApp.Version);
        });
        CargarDeAjustes();
        Refrescar();
        _cargando = false;
    }

    private void CargarDeAjustes()
    {
        AjustesMovil a = _ajustes.Actuales;
        BajoConsumo = a.BajoConsumo;
        Idioma = a.Idioma;
        UmbralSwr = a.UmbralSwr;
        Vibracion = a.Vibracion;
        BiometriaParaArmar = a.BiometriaParaArmar;
        UnaMano = a.UnaMano;
        EscalaTexto = a.EscalaPorcentaje.ToString(CultureInfo.InvariantCulture);
        ReducirMovimiento = a.ReducirMovimiento;
        ModoPortatil = a.ModoPortatil;
        PantallaEncendida = a.PantallaEncendida;
        PushActivadas = a.NotificacionesPush;
        Textos.Idioma = a.Idioma;
    }

    /// <summary>Actualiza la informacion de sesion, consumo, registro y version.</summary>
    public void Refrescar()
    {
        Servidor = _sesion.Servidor?.ToString().TrimEnd('/') ?? (_relay.EsDemo ? "DEMO" : string.Empty);
        Cuenta = _sesion.Indicativo ?? (_relay.EsDemo ? Textos["demo.marca"] : string.Empty);
        ServidorTexto = Textos["ajustes.servidor"] + ": " + Servidor;
        CuentaTexto = Textos["ajustes.indicativo"] + ": " + Cuenta;
        SesionActiva = _sesion.Estado == EstadoSesion.Activa || _relay.EsDemo;
        BiometriaDisponible = _biometria.Disponible;
        PushDisponible = _push.Disponible;
        PushMensaje = _push.Disponible ? string.Empty : Textos["ajustes.push.noDisponible"];
        VersionTexto = Textos.Formato("ajustes.version", InformacionApp.Version);
        ActualizarConsumo();
        ActualizarRegistro();
    }

    private void ActualizarConsumo()
    {
        ConsumoSesionTexto = Textos.Formato("ajustes.consumo.sesion", FormatoDatos.Bytes(_consumo.RecibidosSesion), FormatoDatos.Bytes(_consumo.EnviadosSesion));
        ConsumoDiaTexto = Textos.Formato("ajustes.consumo.dia", FormatoDatos.Bytes(_consumo.RecibidosDia), FormatoDatos.Bytes(_consumo.EnviadosDia));
    }

    private void ActualizarRegistro()
    {
        IReadOnlyList<RegistroTransmision> entradas = _registro.Entradas;
        RegistroTexto = entradas.Count == 0
            ? Textos["ajustes.registro.vacio"]
            : string.Join(
                "\n",
                entradas.Take(10).Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.InicioUtc:yyyy-MM-dd HH:mm:ss} UTC  {e.DuracionSegundos:0.0} s  {e.Causa}")));
    }

    private void Guardar(Action<AjustesMovil> cambio)
    {
        if (_cargando)
        {
            return;
        }

        cambio(_ajustes.Actuales);
        _ajustes.Guardar();
    }

    partial void OnBajoConsumoChanged(bool value) => Guardar(a => a.BajoConsumo = value);

    partial void OnIdiomaChanged(string value)
    {
        Textos.Idioma = value;
        Guardar(a => a.Idioma = value);
    }

    partial void OnUmbralSwrChanged(double value) => Guardar(a => a.UmbralSwr = Math.Round(value, 1));

    partial void OnVibracionChanged(bool value) => Guardar(a => a.Vibracion = value);

    partial void OnBiometriaParaArmarChanged(bool value) => Guardar(a => a.BiometriaParaArmar = value);

    partial void OnUnaManoChanged(string value) => Guardar(a => a.UnaMano = value);

    partial void OnEscalaTextoChanged(string value)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct))
        {
            Guardar(a => a.EscalaPorcentaje = pct);
        }
    }

    partial void OnReducirMovimientoChanged(bool value) => Guardar(a => a.ReducirMovimiento = value);

    partial void OnModoPortatilChanged(bool value) => Guardar(a => a.ModoPortatil = value);

    partial void OnPantallaEncendidaChanged(bool value) => Guardar(a => a.PantallaEncendida = value);

    /// <summary>Recarga la lista de dispositivos autorizados.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ActualizarDispositivosAsync()
    {
        if (_relay.EsDemo)
        {
            Dispositivos.Clear();
            DispositivosMensaje = Textos["ajustes.dispositivos.vacio"];
            return;
        }

        DispositivosCargando = true;
        DispositivosMensaje = Textos["ajustes.dispositivos.cargando"];
        try
        {
            IReadOnlyList<DispositivoMovilDto>? lista = await _sesion.ListarDispositivosAsync().ConfigureAwait(false);
            _ui.Publicar(() =>
            {
                Dispositivos.Clear();
                if (lista is null)
                {
                    DispositivosMensaje = Textos["ajustes.dispositivos.error"];
                    return;
                }

                foreach (DispositivoMovilDto d in lista)
                {
                    Dispositivos.Add(new DispositivoItem(d.Id, d.Nombre, d.Plataforma, d.EsEsteDispositivo, d.Revocado, d.Nuevo, d.UltimoUso)
                    {
                        EtiquetaEste = "✓ " + Textos["ajustes.esteDispositivo"],
                        EtiquetaNuevo = "⚠ " + Textos["ajustes.nuevo"],
                        EtiquetaRevocado = "✕ " + Textos["ajustes.revocado"],
                        AccionRevocar = Textos["ajustes.revocar"] + " " + d.Nombre
                    });
                }

                DispositivosMensaje = lista.Count == 0 ? Textos["ajustes.dispositivos.vacio"] : string.Empty;
            });
        }
        finally
        {
            _ui.Publicar(() => DispositivosCargando = false);
        }
    }

    /// <summary>Revoca un dispositivo; si es este telefono, la sesion se cierra y la app vuelve al inicio de sesion.</summary>
    /// <param name="dispositivo">Dispositivo.</param>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task RevocarAsync(DispositivoItem? dispositivo)
    {
        if (dispositivo is null)
        {
            return;
        }

        bool hecho = await _sesion.RevocarDispositivoAsync(dispositivo.Id).ConfigureAwait(false);
        if (hecho && dispositivo.EsEste)
        {
            _ui.Publicar(() => SesionCerrada?.Invoke());
            return;
        }

        await ActualizarDispositivosAsync().ConfigureAwait(false);
    }

    /// <summary>Cierra la sesion en todos los dispositivos (incluido este).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task RevocarTodosAsync()
    {
        if (await _sesion.RevocarTodosAsync().ConfigureAwait(false))
        {
            _ui.Publicar(() => SesionCerrada?.Invoke());
        }
    }

    /// <summary>Cierra la sesion en este telefono (o sale de la demostracion).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task CerrarSesionAsync()
    {
        if (!_relay.EsDemo)
        {
            await _sesion.CerrarSesionAsync().ConfigureAwait(false);
        }

        _ui.Publicar(() => SesionCerrada?.Invoke());
    }

    /// <summary>Activa o desactiva las notificaciones push (el envio real queda pendiente de la cuenta del proveedor).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task AlternarPushAsync()
    {
        if (!_push.Disponible)
        {
            PushMensaje = Textos["ajustes.push.noDisponible"];
            return;
        }

        if (_ajustes.Actuales.NotificacionesPush)
        {
            await _sesion.RegistrarPushAsync(null).ConfigureAwait(false);
            Guardar(a => a.NotificacionesPush = false);
            _ui.Publicar(() =>
            {
                PushActivadas = false;
                PushMensaje = Textos["ajustes.push.desactivadas"];
            });
            return;
        }

        string? token = await _push.ObtenerTokenAsync().ConfigureAwait(false);
        if (token is not null && await _sesion.RegistrarPushAsync(token).ConfigureAwait(false))
        {
            Guardar(a => a.NotificacionesPush = true);
            _ui.Publicar(() =>
            {
                PushActivadas = true;
                PushMensaje = Textos["ajustes.push.activadas"];
            });
        }
    }

    /// <summary>Exporta el registro de transmisiones a un archivo CSV local (sin datos de acceso).</summary>
    [RelayCommand]
    public void ExportarRegistro()
    {
        _almacen.Guardar("registro-tx-export", _registro.ExportarCsv());
        RegistroMensaje = Textos.Formato("ajustes.registro.exportado", _registro.Entradas.Count);
    }
}
