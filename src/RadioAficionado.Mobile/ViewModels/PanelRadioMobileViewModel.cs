using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Perfil de radio mostrado en el selector del movil.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="Descripcion">Fabricante y modelo.</param>
/// <param name="Activable">true si esta aprobado en el PC de casa.</param>
/// <param name="Activo">true si es el perfil en uso.</param>
public sealed record PerfilMovil(Guid Id, string Nombre, string Descripcion, bool Activable, bool Activo)
{
    /// <summary>Nombre accesible del boton de activar.</summary>
    public string AccionActivar { get; init; } = string.Empty;

    /// <summary>Nombre accesible del indicador de perfil activo.</summary>
    public string EtiquetaActivo { get; init; } = string.Empty;
}

/// <summary>Banda de salto rapido con su frecuencia de llamada.</summary>
/// <param name="Nombre">Nombre de la banda.</param>
/// <param name="FrecuenciaHz">Frecuencia de llamada.</param>
public sealed record BandaRapida(string Nombre, long FrecuenciaHz);

/// <summary>Ordenes de sintonia compartidas por los paneles (radio, espectro y decodificaciones).</summary>
public static class ComandosRadio
{
    /// <summary>Sintoniza la radio a una frecuencia.</summary>
    /// <param name="relay">Cliente del relay.</param>
    /// <param name="hz">Frecuencia en Hz.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Respuesta de la radio.</returns>
    public static Task<RespuestaRemotoRig> SintonizarAsync(IClienteRelay relay, long hz, CancellationToken ct = default)
        => relay.EnviarComandoAsync(
            TipoComandoRig.CambiarFrecuencia,
            new Dictionary<string, string> { ["valor"] = hz.ToString(CultureInfo.InvariantCulture) },
            ct);
}

/// <summary>
/// Panel de radio remoto: estado de la radio de casa, frecuencia, modo, perfiles, medidores y PTT seguro (armado, mantener pulsado,
/// latido de 500 ms y liberacion garantizada). Nunca reanuda una transmision tras un corte.
/// </summary>
public partial class PanelRadioMobileViewModel : ViewModelBase, IDisposable
{
    private const int MaximoFavoritas = 50;
    private static readonly TimeSpan _periodoLatido = TimeSpan.FromMilliseconds(500);

    private readonly IClienteRelay _relay;
    private readonly ServicioAjustesMovil _ajustes;
    private readonly RegistroTransmisionesLocal _registro;
    private readonly ServicioAlertasMovil _alertas;
    private readonly IConfirmacionBiometrica _biometria;
    private readonly IVibracion _vibracion;
    private readonly IPantallaEncendida _pantalla;
    private readonly IHiloUi _ui;
    private readonly TimeProvider _reloj;
    private readonly IServicioTemas? _temas;
    private readonly object _candadoPtt = new();
    private ITimer? _temporizadorLatido;
    private DateTime _inicioPttUtc;
    private bool _botonPulsado;
    private bool _activando;
    private bool _swrAltoAnterior;
    private bool _portatilAplicado;
    private string? _temaPrevio;
    private PerfilMovil? _perfilPendiente;

    /// <summary>Textos traducidos de la interfaz.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Pasos de sintonia disponibles.</summary>
    public IReadOnlyList<int> Pasos { get; } = AnalizadorFrecuencia.PasosHz;

    /// <summary>Modos que se ofrecen.</summary>
    public IReadOnlyList<string> Modos { get; } = new[] { "USB", "LSB", "CW", "AM", "FM", "RTTY", "FT8", "FT4", "PSK31", "JS8" };

    /// <summary>Bandas de salto rapido.</summary>
    public IReadOnlyList<BandaRapida> Bandas { get; } = AnalizadorFrecuencia.BandasRapidas.Select(b => new BandaRapida(b.Nombre, b.FrecuenciaHz)).ToList();

    /// <summary>Perfiles de radio.</summary>
    public ObservableCollection<PerfilMovil> Perfiles { get; } = new();

    /// <summary>Frecuencias favoritas.</summary>
    public ObservableCollection<FrecuenciaFavorita> Favoritas { get; } = new();

    [ObservableProperty]
    private bool _hayPerfiles;

    [ObservableProperty]
    private bool _hayFavoritas;

    [ObservableProperty]
    private string _estadoConexionTexto = string.Empty;

    [ObservableProperty]
    private bool _radioDisponible;

    [ObservableProperty]
    private bool _controlesHabilitados;

    [ObservableProperty]
    private bool _pttVisible;

    [ObservableProperty]
    private bool _sinConexion;

    [ObservableProperty]
    private bool _esDemo;

    [ObservableProperty]
    private bool _hayDatos;

    [ObservableProperty]
    private bool _puedeReintentar;

    [ObservableProperty]
    private string _frecuencia = "-";

    [ObservableProperty]
    private string _modo = "-";

    [ObservableProperty]
    private string _banda = "-";

    [ObservableProperty]
    private string _potencia = "-";

    [ObservableProperty]
    private string _sMeter = "-";

    [ObservableProperty]
    private string _swr = "-";

    [ObservableProperty]
    private string _alc = "-";

    [ObservableProperty]
    private bool _swrAlto;

    [ObservableProperty]
    private string _avisoSwr = string.Empty;

    [ObservableProperty]
    private bool _splitActivo;

    [ObservableProperty]
    private string _vfoActivo = "A";

    [ObservableProperty]
    private string _mensaje = string.Empty;

    [ObservableProperty]
    private string _frecuenciaEntrada = string.Empty;

    [ObservableProperty]
    private int _pasoSeleccionado = 1000;

    [ObservableProperty]
    private string? _modoSeleccionado;

    [ObservableProperty]
    private double _potenciaDeseada = 50;

    [ObservableProperty]
    private string _nombreFavorita = string.Empty;

    [ObservableProperty]
    private string _estadoSatelite = string.Empty;

    [ObservableProperty]
    private bool _perfilesCargando;

    [ObservableProperty]
    private bool _confirmacionVisible;

    [ObservableProperty]
    private string _confirmacionTexto = string.Empty;

    [ObservableProperty]
    private bool _avisoRemotoVisible;

    [ObservableProperty]
    private bool _pttArmado;

    [ObservableProperty]
    private bool _pttActivo;

    [ObservableProperty]
    private bool _pttOcupado;

    [ObservableProperty]
    private int _limiteSegundos = 180;

    [ObservableProperty]
    private double _segundosTransmitidos;

    [ObservableProperty]
    private string _pttEstadoTexto = string.Empty;

    [ObservableProperty]
    private string _ultimaLiberacion = string.Empty;

    [ObservableProperty]
    private HorizontalAlignment _alineacionControles = HorizontalAlignment.Stretch;

    [ObservableProperty]
    private double _alturaBoton = 48;

    /// <summary>Crea el panel y se suscribe al cliente del relay.</summary>
    /// <param name="relay">Cliente del relay (servidor o radio simulada).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="registro">Registro de transmisiones.</param>
    /// <param name="alertas">Alertas.</param>
    /// <param name="biometria">Biometria.</param>
    /// <param name="vibracion">Vibracion.</param>
    /// <param name="pantalla">Pantalla encendida.</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="temas">Servicio de temas (modo portatil), opcional.</param>
    public PanelRadioMobileViewModel(
        IClienteRelay relay,
        TextosMovil textos,
        ServicioAjustesMovil ajustes,
        RegistroTransmisionesLocal registro,
        ServicioAlertasMovil alertas,
        IConfirmacionBiometrica biometria,
        IVibracion vibracion,
        IPantallaEncendida pantalla,
        IHiloUi ui,
        TimeProvider reloj,
        IServicioTemas? temas = null)
    {
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _alertas = alertas ?? throw new ArgumentNullException(nameof(alertas));
        _biometria = biometria ?? throw new ArgumentNullException(nameof(biometria));
        _vibracion = vibracion ?? throw new ArgumentNullException(nameof(vibracion));
        _pantalla = pantalla ?? throw new ArgumentNullException(nameof(pantalla));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _temas = temas;

        _pasoSeleccionado = Pasos.Contains(_ajustes.Actuales.PasoHz) ? _ajustes.Actuales.PasoHz : 1000;
        foreach (FrecuenciaFavorita f in _ajustes.Actuales.Favoritas)
        {
            Favoritas.Add(f);
        }

        Perfiles.CollectionChanged += (_, _) => HayPerfiles = Perfiles.Count > 0;
        Favoritas.CollectionChanged += (_, _) => HayFavoritas = Favoritas.Count > 0;
        HayFavoritas = Favoritas.Count > 0;
        _relay.EstadoCambiado += _ => _ui.Publicar(Refrescar);
        _relay.EstadoRigRecibido += estado => _ui.Publicar(() => AlRecibirEstado(estado));
        _relay.ServicioConectadoCambiado += _ => _ui.Publicar(Refrescar);
        _relay.ConexionPerdida += () => _ui.Publicar(AlPerderConexion);
        _relay.SeguimientoRecibido += AlRecibirSeguimiento;
        _ajustes.Cambiado += () => _ui.Publicar(AplicarAjustes);
        Textos.PropertyChanged += (_, _) => _ui.Publicar(Refrescar);

        AplicarAjustes();
        Refrescar();
    }

    /// <summary>Sincroniza todas las propiedades derivadas con el estado del relay y de la sesion.</summary>
    public void Refrescar()
    {
        EstadoConexionRelay conexion = _relay.Estado;
        EstadoRigRemotoDto? e = _relay.UltimoEstadoRig;
        bool conectado = conexion == EstadoConexionRelay.Conectado;

        EsDemo = _relay.EsDemo;
        SinConexion = !conectado;
        RadioDisponible = conectado && _relay.ServicioDisponible && (e?.Conectado ?? false);
        ControlesHabilitados = RadioDisponible;
        PttVisible = RadioDisponible && _relay.Soporta("latido-ptt");
        PuedeReintentar = conexion is EstadoConexionRelay.Pausado or EstadoConexionRelay.Desconectado;
        HayDatos = e is not null;
        EstadoConexionTexto = ComponerEstado(conexion);

        if (e is not null)
        {
            Frecuencia = AnalizadorFrecuencia.Formatear(e.FrecuenciaHz);
            Modo = e.Modo;
            Banda = string.IsNullOrWhiteSpace(e.Banda) ? "-" : e.Banda;
            Potencia = string.Create(CultureInfo.InvariantCulture, $"{e.PotenciaVatios:0} W");
            SMeter = e.NivelSenal.ToString(CultureInfo.InvariantCulture);
            Swr = e.Swr.ToString("0.0", CultureInfo.InvariantCulture);
            Alc = e.Alc.ToString("0.0", CultureInfo.InvariantCulture);
            SplitActivo = e.SplitActivo;
            VfoActivo = e.VfoActivo.ToString();
            if (!ModoSeleccionadoEditando)
            {
                ModoSeleccionado = Modos.FirstOrDefault(m => string.Equals(m, e.Modo, StringComparison.OrdinalIgnoreCase));
            }
        }

        if (!PttVisible && PttArmado)
        {
            PttArmado = false;
        }

        ActualizarEstadoPtt();
    }

    private bool ModoSeleccionadoEditando { get; set; }

    private string ComponerEstado(EstadoConexionRelay conexion)
    {
        string texto = conexion switch
        {
            EstadoConexionRelay.VersionAntigua => Textos["estado.versionAntigua"],
            EstadoConexionRelay.SesionCaducada => Textos["estado.sesionCaducada"],
            EstadoConexionRelay.Pausado => Textos["estado.pausado"],
            EstadoConexionRelay.Conectando => Textos["estado.conectando"],
            EstadoConexionRelay.Reconectando => ConHoraUltimaActualizacion(Textos["estado.reconectando"]),
            EstadoConexionRelay.Desconectado => ConHoraUltimaActualizacion(Textos["estado.desconectado"]),
            _ => !_relay.ServicioDisponible || !(_relay.UltimoEstadoRig?.Conectado ?? false)
                ? Textos["estado.radioNoDisponible"]
                : Textos["estado.conectado"]
        };
        return _relay.EsDemo ? Textos["estado.demo"] + " " + texto : texto;
    }

    private string ConHoraUltimaActualizacion(string basico)
    {
        DateTime? hora = _relay.UltimaActualizacionUtc;
        return hora is null ? basico : Textos.Formato("estado.sinConexion", hora.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC");
    }

    private void AlRecibirEstado(EstadoRigRemotoDto e)
    {
        bool conSwrAlto = e.Swr >= _ajustes.Actuales.UmbralSwr;
        SwrAlto = conSwrAlto;
        AvisoSwr = conSwrAlto ? Textos.Formato("radio.swrAlto", e.Swr.ToString("0.0", CultureInfo.InvariantCulture)) : string.Empty;
        if (conSwrAlto && !_swrAltoAnterior)
        {
            _alertas.Avisar(Textos.Formato("alerta.swr", e.Swr.ToString("0.0", CultureInfo.InvariantCulture)), "error", vibrar: true);
        }

        _swrAltoAnterior = conSwrAlto;

        // Otro cliente del mismo usuario transmite: el boton se deshabilita y se explica.
        if (!PttActivo && !_activando)
        {
            PttOcupado = e.Transmitiendo;
        }

        // La app de casa solto el PTT (limite de 180 s o falta de latido): se refleja y se avisa de la causa.
        if (PttActivo && !_activando && !e.Transmitiendo && (_reloj.GetUtcNow().UtcDateTime - _inicioPttUtc).TotalSeconds > 1.5)
        {
            bool limite = (_reloj.GetUtcNow().UtcDateTime - _inicioPttUtc).TotalSeconds >= LimiteSegundos - 2;
            _ = LiberarAsync(limite ? "limite" : "latido", enviar: false);
        }

        Refrescar();
    }

    private void AlRecibirSeguimiento(EstadoSeguimientoRemotoDto estado)
    {
        _ui.Publicar(() => EstadoSatelite = string.Equals(estado.Estado, "inactivo", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(estado.Satelite)
            ? string.Empty
            : Textos.Formato(
                "radio.satelite",
                estado.Satelite,
                estado.Azimut.ToString("0", CultureInfo.InvariantCulture),
                estado.Elevacion.ToString("0", CultureInfo.InvariantCulture)));
    }

    private void AlPerderConexion()
    {
        if (PttActivo)
        {
            _ = LiberarAsync("red", enviar: false);
        }

        _botonPulsado = false;
        PttArmado = false;
        Refrescar();
    }

    /// <summary>Aplica los ajustes visibles: modo de una mano, modo portatil, pantalla encendida y tamano de botones.</summary>
    public void AplicarAjustes()
    {
        AjustesMovil a = _ajustes.Actuales;
        AlineacionControles = a.UnaMano switch
        {
            "izquierda" => HorizontalAlignment.Left,
            "derecha" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Stretch
        };
        AlturaBoton = a.ModoPortatil ? 72 : 48;
        _pantalla.Establecer(a.PantallaEncendida || a.ModoPortatil);
        if (a.ModoPortatil != _portatilAplicado)
        {
            _portatilAplicado = a.ModoPortatil;
            _ = CambiarTemaPortatilAsync(a.ModoPortatil);
        }
    }

    private async Task CambiarTemaPortatilAsync(bool activar)
    {
        if (_temas is null)
        {
            return;
        }

        try
        {
            if (activar)
            {
                _temaPrevio = _temas.Preferencia;
                await _temas.CambiarTemaAsync(CatalogoTemas.IdContrasteOscuro).ConfigureAwait(false);
            }
            else
            {
                await _temas.CambiarTemaAsync(_temaPrevio ?? CatalogoTemas.IdPorDefecto).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Mensaje = Textos["radio.sinRespuesta"];
        }
    }

    partial void OnPasoSeleccionadoChanged(int value)
    {
        if (_ajustes.Actuales.PasoHz != value)
        {
            _ajustes.Actuales.PasoHz = value;
            _ajustes.Guardar();
        }
    }

    private async Task<bool> EnviarAsync(TipoComandoRig tipo, params (string Clave, string Valor)[] datos)
    {
        Dictionary<string, string> payload = datos.ToDictionary(d => d.Clave, d => d.Valor);
        RespuestaRemotoRig respuesta = await _relay.EnviarComandoAsync(tipo, payload).ConfigureAwait(false);
        if (respuesta.Exitoso)
        {
            _ui.Publicar(() => Mensaje = string.Empty);
            return true;
        }

        string motivo = respuesta.CodigoMensaje == "sin_respuesta"
            ? Textos["radio.sinRespuesta"]
            : Textos.Formato("radio.rechazado", string.IsNullOrWhiteSpace(respuesta.MensajeError) ? respuesta.CodigoMensaje ?? "-" : respuesta.MensajeError);
        _ui.Publicar(() => Mensaje = motivo);

        // El panel vuelve al valor real que tiene la radio.
        _ = _relay.EnviarComandoAsync(TipoComandoRig.ObtenerEstado);
        return false;
    }

    /// <summary>Sintoniza la frecuencia escrita (MHz, kHz o Hz).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task SintonizarAsync()
    {
        if (!AnalizadorFrecuencia.TryParse(FrecuenciaEntrada, out long hz))
        {
            Mensaje = Textos["radio.error.frecuencia"];
            return;
        }

        await EnviarAsync(TipoComandoRig.CambiarFrecuencia, ("valor", hz.ToString(CultureInfo.InvariantCulture))).ConfigureAwait(false);
        _ui.Publicar(() => FrecuenciaEntrada = string.Empty);
    }

    /// <summary>Sube la frecuencia un paso.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task SubirAsync() => MoverAsync(+1);

    /// <summary>Baja la frecuencia un paso.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task BajarAsync() => MoverAsync(-1);

    private async Task MoverAsync(int sentido)
    {
        EstadoRigRemotoDto? e = _relay.UltimoEstadoRig;
        if (e is null)
        {
            return;
        }

        long destino = e.FrecuenciaHz + (sentido * (long)PasoSeleccionado);
        if (destino is < AnalizadorFrecuencia.MinimaHz or > AnalizadorFrecuencia.MaximaHz)
        {
            return;
        }

        await EnviarAsync(TipoComandoRig.CambiarFrecuencia, ("valor", destino.ToString(CultureInfo.InvariantCulture))).ConfigureAwait(false);
    }

    /// <summary>Salta a la frecuencia de llamada de una banda.</summary>
    /// <param name="hz">Frecuencia en Hz.</param>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task IrABandaAsync(long hz) => EnviarAsync(TipoComandoRig.CambiarBanda, ("valor", hz.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Cambia el modo con el valor elegido en el selector.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task AplicarModoAsync()
    {
        if (string.IsNullOrWhiteSpace(ModoSeleccionado))
        {
            return;
        }

        ModoSeleccionadoEditando = true;
        try
        {
            await EnviarAsync(TipoComandoRig.CambiarModo, ("valor", ModoSeleccionado)).ConfigureAwait(false);
        }
        finally
        {
            ModoSeleccionadoEditando = false;
        }
    }

    /// <summary>Activa o desactiva el split.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AlternarSplitAsync() => EnviarAsync(TipoComandoRig.CambiarSplit, ("valor", (!SplitActivo).ToString()));

    /// <summary>Alterna entre el VFO A y el B.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AlternarVfoAsync() => EnviarAsync(TipoComandoRig.CambiarVfo, ("valor", VfoActivo == "A" ? "B" : "A"));

    /// <summary>Aplica la potencia elegida.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task AplicarPotenciaAsync()
        => EnviarAsync(TipoComandoRig.CambiarPotencia, ("valor", Math.Round(PotenciaDeseada).ToString(CultureInfo.InvariantCulture)));

    /// <summary>Pide el estado actual de la radio.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ActualizarEstadoAsync() => await _relay.EnviarComandoAsync(TipoComandoRig.ObtenerEstado).ConfigureAwait(false);

    /// <summary>Reanuda los reintentos de conexion.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task ReintentarAsync() => _relay.ReintentarAsync();

    // ------------------------------------------------------------------ Favoritas

    /// <summary>Guarda la frecuencia y el modo actuales en la lista de favoritas.</summary>
    [RelayCommand]
    public void GuardarFavorita()
    {
        EstadoRigRemotoDto? e = _relay.UltimoEstadoRig;
        if (e is null || Favoritas.Count >= MaximoFavoritas)
        {
            return;
        }

        string nombre = string.IsNullOrWhiteSpace(NombreFavorita)
            ? $"{(string.IsNullOrWhiteSpace(e.Banda) ? string.Empty : e.Banda + " ")}{AnalizadorFrecuencia.Formatear(e.FrecuenciaHz)}".Trim()
            : NombreFavorita.Trim();
        FrecuenciaFavorita favorita = new(nombre.Length > 40 ? nombre[..40] : nombre, e.FrecuenciaHz, e.Modo);
        Favoritas.Add(favorita);
        _ajustes.Actuales.Favoritas = Favoritas.ToList();
        _ajustes.Guardar();
        NombreFavorita = string.Empty;
    }

    /// <summary>Sintoniza una favorita con un toque.</summary>
    /// <param name="favorita">Favorita.</param>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task SintonizarFavoritaAsync(FrecuenciaFavorita? favorita)
    {
        if (favorita is null)
        {
            return;
        }

        if (await EnviarAsync(TipoComandoRig.CambiarFrecuencia, ("valor", favorita.FrecuenciaHz.ToString(CultureInfo.InvariantCulture))).ConfigureAwait(false)
            && !string.IsNullOrWhiteSpace(favorita.Modo))
        {
            await EnviarAsync(TipoComandoRig.CambiarModo, ("valor", favorita.Modo)).ConfigureAwait(false);
        }
    }

    /// <summary>Quita una favorita.</summary>
    /// <param name="favorita">Favorita.</param>
    [RelayCommand]
    public void QuitarFavorita(FrecuenciaFavorita? favorita)
    {
        if (favorita is not null && Favoritas.Remove(favorita))
        {
            _ajustes.Actuales.Favoritas = Favoritas.ToList();
            _ajustes.Guardar();
        }
    }

    // ------------------------------------------------------------------ Perfiles

    /// <summary>Carga la lista de perfiles de la radio de casa.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task CargarPerfilesAsync()
    {
        PerfilesCargando = true;
        try
        {
            RespuestaRemotoRig respuesta = await _relay.EnviarComandoAsync(TipoComandoRig.ListarPerfiles).ConfigureAwait(false);
            if (!respuesta.Exitoso || respuesta.Datos is null || !respuesta.Datos.TryGetValue("json", out string? json))
            {
                _ui.Publicar(() => Mensaje = Textos.Formato("radio.rechazado", respuesta.MensajeError ?? "-"));
                return;
            }

            List<PerfilMovil> lista = LeerPerfiles(json);
            _ui.Publicar(() =>
            {
                Perfiles.Clear();
                foreach (PerfilMovil p in lista)
                {
                    Perfiles.Add(p with
                    {
                        AccionActivar = Textos["radio.perfiles.activar"] + " " + p.Nombre,
                        EtiquetaActivo = Textos["radio.perfiles.activo"]
                    });
                }
            });
        }
        finally
        {
            _ui.Publicar(() => PerfilesCargando = false);
        }
    }

    /// <summary>Interpreta la respuesta de <c>ListarPerfiles</c>.</summary>
    /// <param name="json">JSON con <c>perfiles</c> y <c>activoId</c>.</param>
    /// <returns>Perfiles (vacio si el JSON no es valido).</returns>
    public static List<PerfilMovil> LeerPerfiles(string json)
    {
        List<PerfilMovil> lista = new();
        try
        {
            using JsonDocument documento = JsonDocument.Parse(json);
            Guid activo = documento.RootElement.TryGetProperty("activoId", out JsonElement a) && a.ValueKind == JsonValueKind.String && Guid.TryParse(a.GetString(), out Guid g) ? g : Guid.Empty;
            if (!documento.RootElement.TryGetProperty("perfiles", out JsonElement perfiles) || perfiles.ValueKind != JsonValueKind.Array)
            {
                return lista;
            }

            foreach (JsonElement p in perfiles.EnumerateArray())
            {
                if (!p.TryGetProperty("id", out JsonElement idElemento) || !Guid.TryParse(idElemento.GetString(), out Guid id))
                {
                    continue;
                }

                string nombre = p.TryGetProperty("nombre", out JsonElement n) ? n.GetString() ?? string.Empty : string.Empty;
                string descripcion = p.TryGetProperty("descripcionModelo", out JsonElement d) ? d.GetString() ?? string.Empty : string.Empty;
                bool activable = p.TryGetProperty("esActivable", out JsonElement ea) && ea.ValueKind == JsonValueKind.True;
                lista.Add(new PerfilMovil(id, nombre, descripcion, activable, id == activo));
            }
        }
        catch (JsonException)
        {
            lista.Clear();
        }

        return lista;
    }

    /// <summary>Activa un perfil aprobado; si la radio transmite pide confirmacion antes.</summary>
    /// <param name="perfil">Perfil.</param>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ActivarPerfilAsync(PerfilMovil? perfil)
    {
        if (perfil is null)
        {
            return;
        }

        if (!perfil.Activable)
        {
            Mensaje = Textos["radio.perfiles.pendiente"];
            return;
        }

        if (_relay.UltimoEstadoRig?.Transmitiendo == true || PttActivo)
        {
            _perfilPendiente = perfil;
            ConfirmacionTexto = Textos["radio.perfiles.confirmarTx"];
            ConfirmacionVisible = true;
            return;
        }

        await EnviarActivarPerfilAsync(perfil, confirmado: false).ConfigureAwait(false);
    }

    private async Task EnviarActivarPerfilAsync(PerfilMovil perfil, bool confirmado)
    {
        Dictionary<string, string> payload = new() { ["perfilId"] = perfil.Id.ToString() };
        if (confirmado)
        {
            payload["confirmado"] = "true";
        }

        RespuestaRemotoRig respuesta = await _relay.EnviarComandoAsync(TipoComandoRig.ActivarPerfil, payload).ConfigureAwait(false);
        if (respuesta.Exitoso)
        {
            _ui.Publicar(() => Mensaje = Textos["radio.perfiles.cambiado"]);
            await CargarPerfilesAsync().ConfigureAwait(false);
            _ = _relay.EnviarComandoAsync(TipoComandoRig.ObtenerEstado);
        }
        else if (respuesta.CodigoHttp == 409 && respuesta.CodigoMensaje?.Contains("confirm", StringComparison.OrdinalIgnoreCase) == true)
        {
            _perfilPendiente = perfil;
            _ui.Publicar(() =>
            {
                ConfirmacionTexto = Textos["radio.perfiles.confirmarOrden"];
                ConfirmacionVisible = true;
            });
        }
        else
        {
            _ui.Publicar(() => Mensaje = Textos.Formato("radio.rechazado", string.IsNullOrWhiteSpace(respuesta.MensajeError) ? respuesta.CodigoMensaje ?? "-" : respuesta.MensajeError));
        }
    }

    /// <summary>Confirma el cambio de perfil pendiente.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ConfirmarCambioPerfilAsync()
    {
        PerfilMovil? perfil = _perfilPendiente;
        ConfirmacionVisible = false;
        _perfilPendiente = null;
        if (perfil is not null)
        {
            await EnviarActivarPerfilAsync(perfil, confirmado: true).ConfigureAwait(false);
        }
    }

    /// <summary>Cancela el cambio de perfil pendiente.</summary>
    [RelayCommand]
    public void CancelarCambioPerfil()
    {
        _perfilPendiente = null;
        ConfirmacionVisible = false;
    }

    // ------------------------------------------------------------------ PTT

    /// <summary>
    /// Arma el PTT: exige aceptar el aviso de operacion remota una vez y, si el usuario lo activo, la confirmacion biometrica del
    /// sistema. Si algo falla, el PTT sigue sin armar.
    /// </summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ArmarPttAsync()
    {
        if (!PttVisible)
        {
            Mensaje = Textos["ptt.noDisponible"];
            return;
        }

        if (!_ajustes.Actuales.AvisoRemotoAceptado)
        {
            AvisoRemotoVisible = true;
            return;
        }

        if (_ajustes.Actuales.BiometriaParaArmar)
        {
            if (!_biometria.Disponible)
            {
                Mensaje = Textos["ptt.biometria.noDisponible"];
                return;
            }

            bool confirmado = await _biometria.ConfirmarAsync(Textos["ptt.biometria.motivo"]).ConfigureAwait(false);
            if (!confirmado)
            {
                _ui.Publicar(() => Mensaje = Textos["ptt.biometria.fallo"]);
                return;
            }
        }

        _ui.Publicar(() =>
        {
            PttArmado = true;
            Mensaje = string.Empty;
            ActualizarEstadoPtt();
        });
    }

    /// <summary>Acepta el aviso de operacion remota (queda recordado) y sigue con el armado.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task AceptarAvisoRemotoAsync()
    {
        _ajustes.Actuales.AvisoRemotoAceptado = true;
        _ajustes.Guardar();
        AvisoRemotoVisible = false;
        await ArmarPttAsync().ConfigureAwait(false);
    }

    /// <summary>Rechaza el aviso de operacion remota: el PTT sigue sin armar.</summary>
    [RelayCommand]
    public void RechazarAvisoRemoto() => AvisoRemotoVisible = false;

    /// <summary>Desarma el PTT (y lo suelta si estaba transmitiendo).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task DesarmarPttAsync()
    {
        if (PttActivo)
        {
            await SoltarPttAsync().ConfigureAwait(false);
        }

        _ui.Publicar(() =>
        {
            PttArmado = false;
            ActualizarEstadoPtt();
        });
    }

    /// <summary>El usuario pulsa el boton de transmitir: solo transmite si el PTT esta armado y disponible.</summary>
    /// <returns>Tarea.</returns>
    public async Task PulsarPttAsync()
    {
        if (!PttArmado)
        {
            Mensaje = Textos["ptt.noArmado"];
            return;
        }

        if (!PttVisible || PttOcupado || PttActivo || _activando)
        {
            if (PttOcupado)
            {
                Mensaje = Textos["ptt.ocupado"];
            }

            return;
        }

        _botonPulsado = true;
        _activando = true;
        DateTime inicio = _reloj.GetUtcNow().UtcDateTime;
        RespuestaRemotoRig respuesta;
        try
        {
            respuesta = await _relay.EnviarComandoAsync(TipoComandoRig.CambiarPtt, new Dictionary<string, string> { ["valor"] = "true" }).ConfigureAwait(false);
        }
        finally
        {
            _activando = false;
        }

        if (!respuesta.Exitoso)
        {
            _botonPulsado = false;
            _ui.Publicar(() =>
            {
                PttOcupado = respuesta.CodigoMensaje == "ptt_ocupado";
                Mensaje = PttOcupado ? Textos["ptt.ocupado"] : Textos["ptt.noDisponible"];
                ActualizarEstadoPtt();
            });
            return;
        }

        int limite = respuesta.Datos is not null && respuesta.Datos.TryGetValue("limiteSegundos", out string? l)
            && int.TryParse(l, NumberStyles.None, CultureInfo.InvariantCulture, out int valor) && valor > 0 ? valor : 180;
        lock (_candadoPtt)
        {
            _inicioPttUtc = inicio;
        }

        _ui.Publicar(() =>
        {
            LimiteSegundos = limite;
            SegundosTransmitidos = 0;
            PttActivo = true;
            ActualizarEstadoPtt();
        });
        if (_ajustes.Actuales.Vibracion)
        {
            _vibracion.Vibrar(new[] { 0, 60 });
        }

        _temporizadorLatido?.Dispose();
        _temporizadorLatido = _reloj.CreateTimer(_ => LatirPtt(), null, _periodoLatido, _periodoLatido);

        // Si el usuario solto el boton mientras llegaba la respuesta, se libera enseguida.
        if (!_botonPulsado)
        {
            await LiberarAsync("usuario", enviar: true).ConfigureAwait(false);
        }
    }

    /// <summary>El usuario suelta el boton de transmitir.</summary>
    /// <returns>Tarea.</returns>
    public async Task SoltarPttAsync()
    {
        _botonPulsado = false;
        if (_activando || !PttActivo)
        {
            return;
        }

        await LiberarAsync("usuario", enviar: true).ConfigureAwait(false);
    }

    private void LatirPtt()
    {
        _relay.EnviarLatidoPtt();
        double segundos = (_reloj.GetUtcNow().UtcDateTime - _inicioPttUtc).TotalSeconds;
        _ui.Publicar(() =>
        {
            SegundosTransmitidos = Math.Floor(segundos);
            ActualizarEstadoPtt();
        });
    }

    private async Task LiberarAsync(string causa, bool enviar)
    {
        ITimer? temporizador = _temporizadorLatido;
        _temporizadorLatido = null;
        temporizador?.Dispose();
        DateTime inicio;
        lock (_candadoPtt)
        {
            inicio = _inicioPttUtc;
            if (!PttActivo)
            {
                return;
            }

            PttActivo = false;
        }

        double duracion = (_reloj.GetUtcNow().UtcDateTime - inicio).TotalSeconds;
        if (enviar)
        {
            RespuestaRemotoRig respuesta = await _relay.EnviarComandoAsync(TipoComandoRig.CambiarPtt, new Dictionary<string, string> { ["valor"] = "false" }).ConfigureAwait(false);
            if (!respuesta.Exitoso)
            {
                // Un segundo intento: soltar es lo mas importante. Si tambien falla, la radio lo soltara por falta de latido.
                await _relay.EnviarComandoAsync(TipoComandoRig.CambiarPtt, new Dictionary<string, string> { ["valor"] = "false" }).ConfigureAwait(false);
            }
        }

        _registro.Anotar(inicio, duracion, causa);
        if (_ajustes.Actuales.Vibracion)
        {
            _vibracion.Vibrar(new[] { 0, 40, 60, 40 });
        }

        string texto = TextoLiberacion(causa);
        if (causa != "usuario")
        {
            _alertas.Avisar(Textos.Formato("alerta.pttLiberado", texto), "aviso", vibrar: true);
        }

        _ui.Publicar(() =>
        {
            SegundosTransmitidos = 0;
            UltimaLiberacion = texto;
            ActualizarEstadoPtt();
        });
    }

    private string TextoLiberacion(string causa) => causa switch
    {
        "limite" => Textos["ptt.liberado.limite"],
        "latido" => Textos["ptt.liberado.latido"],
        "red" => Textos["ptt.liberado.red"],
        "segundo-plano" => Textos["ptt.liberado.segundoPlano"],
        _ => Textos["ptt.liberado.usuario"]
    };

    private void ActualizarEstadoPtt()
    {
        PttEstadoTexto = PttActivo
            ? Textos.Formato("ptt.transmitiendo", SegundosTransmitidos.ToString("0", CultureInfo.InvariantCulture), LimiteSegundos.ToString(CultureInfo.InvariantCulture))
            : PttOcupado
                ? Textos["ptt.ocupado"]
                : !PttVisible
                    ? Textos["ptt.noDisponible"]
                    : PttArmado
                        ? Textos["ptt.armado"] + ". " + Textos["ptt.mantener"]
                        : Textos["ptt.noArmado"];
    }

    /// <summary>La app pasa a segundo plano o se bloquea la pantalla: se libera el PTT antes de suspenderse y se desarma.</summary>
    /// <returns>Tarea.</returns>
    public async Task AlPasarASegundoPlanoAsync()
    {
        _botonPulsado = false;
        if (PttActivo)
        {
            await LiberarAsync("segundo-plano", enviar: true).ConfigureAwait(false);
        }

        _ui.Publicar(() =>
        {
            PttArmado = false;
            ActualizarEstadoPtt();
        });
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _temporizadorLatido?.Dispose();
        _temporizadorLatido = null;
    }
}
