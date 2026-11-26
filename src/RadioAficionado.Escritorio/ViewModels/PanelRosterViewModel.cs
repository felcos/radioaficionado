using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Una fila del roster en el panel de Escritorio.</summary>
public sealed class FilaRosterVm
{
    /// <summary>Clave de la estacion (indicativo y banda).</summary>
    public string Clave { get; init; } = string.Empty;

    /// <summary>Indicativo.</summary>
    public string Indicativo { get; init; } = string.Empty;

    /// <summary>Nombre de la entidad.</summary>
    public string Entidad { get; init; } = string.Empty;

    /// <summary>Cuadricula.</summary>
    public string Cuadricula { get; init; } = string.Empty;

    /// <summary>Distancia y rumbo en texto.</summary>
    public string DistanciaRumbo { get; init; } = string.Empty;

    /// <summary>Relacion senal ruido.</summary>
    public string Snr { get; init; } = string.Empty;

    /// <summary>Banda y modo.</summary>
    public string BandaModo { get; init; } = string.Empty;

    /// <summary>Edad en texto.</summary>
    public string Edad { get; init; } = string.Empty;

    /// <summary>Etiquetas de necesidad, cada una con su icono y su texto (el estado nunca va solo por color).</summary>
    public string Etiquetas { get; init; } = string.Empty;

    /// <summary>Icono de la necesidad de mayor prioridad (vacio si no aporta nada).</summary>
    public string Icono { get; init; } = string.Empty;

    /// <summary>La estacion aporta algo nuevo.</summary>
    public bool EsNecesaria { get; init; }

    /// <summary>Otra aplicacion pidio resaltarla.</summary>
    public bool Resaltada { get; init; }
}

/// <summary>
/// Panel de Escritorio del roster: lista de llamadas en vivo con las necesidades de cada estacion, filtros, estados de carga,
/// vacio y error, y responder a una estacion. Usa el mismo motor (<see cref="RosterEnVivo"/>) que el Servicio web.
/// </summary>
public sealed partial class PanelRosterViewModel : ViewModelBase, IDisposable
{
    private static readonly IReadOnlyDictionary<CategoriaNecesidad, string> _iconos = new Dictionary<CategoriaNecesidad, string>
    {
        [CategoriaNecesidad.EntidadNueva] = "★",
        [CategoriaNecesidad.EntidadNuevaEnBanda] = "◆",
        [CategoriaNecesidad.EntidadNuevaEnModo] = "◇",
        [CategoriaNecesidad.ZonaCqNueva] = "▣",
        [CategoriaNecesidad.CuadriculaNueva] = "▦",
        [CategoriaNecesidad.CuadriculaNuevaEnBanda] = "▩",
        [CategoriaNecesidad.ContinenteNuevo] = "◉",
        [CategoriaNecesidad.YaTrabajado] = "✓",
        [CategoriaNecesidad.YaConfirmado] = "✔"
    };

    private readonly RosterEnVivo _roster;
    private readonly IIndiceLogbook _indice;
    private readonly IRegistroDecodificadores _decodificadores;
    private readonly IRepositorioQso _repositorioQso;
    private readonly IRepositorioConfirmaciones? _repositorioConfirmaciones;
    private readonly IServicioConfiguracion? _configuracion;
    private readonly IServicioOperacionDigital? _operacion;
    private readonly ILogger<PanelRosterViewModel> _logger;
    private readonly Action<Action> _despachar;
    private readonly List<(IDecodificadorDigital, EventHandler<MensajeDecodificado>)> _suscripciones = new();
    private CancellationTokenSource? _cts;
    private bool _suscrito;
    private bool _hayDatosDeConfirmacion;
    private bool _hayLocalizador;

    /// <summary>Textos localizados (es/en).</summary>
    public TextosRoster Textos { get; }

    /// <summary>Filas visibles (ya filtradas y ordenadas).</summary>
    public ObservableCollection<FilaRosterVm> Filas { get; } = new();

    /// <summary>Se esta cargando el panel.</summary>
    [ObservableProperty]
    private bool _estaCargando;

    /// <summary>El panel ya se cargo.</summary>
    [ObservableProperty]
    private bool _estaCargado;

    /// <summary>Hubo un error al cargar.</summary>
    [ObservableProperty]
    private bool _hayError;

    /// <summary>Texto del error de carga.</summary>
    [ObservableProperty]
    private string _textoError = string.Empty;

    /// <summary>Mensaje de la ultima accion (responder, limpiar).</summary>
    [ObservableProperty]
    private string _mensajeEstado = string.Empty;

    /// <summary>Total de estaciones visibles y en la lista, en texto.</summary>
    [ObservableProperty]
    private string _totalTexto = string.Empty;

    /// <summary>No hay ninguna decodificacion (estado vacio con explicacion).</summary>
    [ObservableProperty]
    private bool _estaVacio = true;

    /// <summary>Hay estaciones pero ninguna cumple los filtros.</summary>
    [ObservableProperty]
    private bool _sinCoincidencias;

    /// <summary>Aviso de que falta el localizador propio.</summary>
    [ObservableProperty]
    private bool _avisoSinLocalizador;

    /// <summary>Aviso de que aun no hay datos de confirmacion.</summary>
    [ObservableProperty]
    private bool _avisoSoloTrabajado;

    /// <summary>Filtro: solo llamadas CQ.</summary>
    [ObservableProperty]
    private bool _soloCq;

    /// <summary>Filtro: solo estaciones con alguna necesidad.</summary>
    [ObservableProperty]
    private bool _soloNecesarias;

    /// <summary>Crea el panel.</summary>
    public PanelRosterViewModel(
        RosterEnVivo roster,
        IIndiceLogbook indice,
        IRegistroDecodificadores decodificadores,
        IRepositorioQso repositorioQso,
        ILogger<PanelRosterViewModel> logger,
        IRepositorioConfirmaciones? repositorioConfirmaciones = null,
        IServicioConfiguracion? configuracion = null,
        IServicioOperacionDigital? operacion = null,
        Action<Action>? despachar = null)
    {
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _indice = indice ?? throw new ArgumentNullException(nameof(indice));
        _decodificadores = decodificadores ?? throw new ArgumentNullException(nameof(decodificadores));
        _repositorioQso = repositorioQso ?? throw new ArgumentNullException(nameof(repositorioQso));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _repositorioConfirmaciones = repositorioConfirmaciones;
        _configuracion = configuracion;
        _operacion = operacion;
        _despachar = despachar ?? (accion => Dispatcher.UIThread.Post(accion));
        Textos = TextosRoster.Instancia;
        _roster.EstacionActualizada += AlCambiarElRoster;
        _roster.EstacionesCaducadas += AlCambiarElRosterVacio;
        _roster.Limpiado += AlLimpiarElRoster;
    }

    partial void OnSoloCqChanged(bool value)
    {
        ActualizarFilas();
    }

    partial void OnSoloNecesariasChanged(bool value)
    {
        ActualizarFilas();
    }

    /// <summary>Carga el panel: construye el indice del logbook, aplica los ajustes y empieza a recibir decodificaciones.</summary>
    [RelayCommand]
    public async Task CargarAsync()
    {
        EstaCargando = true;
        HayError = false;
        try
        {
            if (_configuracion is not null)
            {
                RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta completa = await _configuracion.CargarAsync().ConfigureAwait(false);
                Textos.EstablecerIdioma(completa.General.IdiomaInterfaz);
                _roster.EstablecerLocalizadorPropio(completa.Estacion.Localizador);
                _roster.EstablecerCaducidad(completa.Interoperabilidad.Roster.CaducidadMin);
                _hayLocalizador = _roster.TienePosicionPropia;
            }

            IReadOnlyList<Qso> qsos = await _repositorioQso.ObtenerTodosAsync(CancellationToken.None).ConfigureAwait(false);
            HashSet<Guid> confirmados = new();
            if (_repositorioConfirmaciones is not null)
            {
                IReadOnlyList<RegistroConfirmacion> registros = await _repositorioConfirmaciones.ObtenerTodosAsync(CancellationToken.None).ConfigureAwait(false);
                _hayDatosDeConfirmacion = registros.Count > 0;
                foreach (RadioAficionado.Dominio.Dxcc.ConfirmacionQso confirmacion in ConfirmacionesParaPremios.Desde(registros))
                {
                    confirmados.Add(confirmacion.QsoId);
                }
            }

            _indice.Reconstruir(qsos, confirmados, _hayDatosDeConfirmacion);
            _roster.Reevaluar();
            SuscribirDecodificadores();
            IniciarMantenimiento();

            _despachar(() =>
            {
                EstaCargado = true;
                AvisoSinLocalizador = !_hayLocalizador;
                AvisoSoloTrabajado = !_hayDatosDeConfirmacion;
                ActualizarFilas();
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo cargar el panel de roster.");
            _despachar(() =>
            {
                HayError = true;
                TextoError = Textos.Formatear("Int_ErrorCarga", ex.Message);
            });
        }
        finally
        {
            _despachar(() => EstaCargando = false);
        }
    }

    /// <summary>Vacia el roster.</summary>
    [RelayCommand]
    public void Limpiar()
    {
        _roster.Limpiar("limpieza manual");
    }

    /// <summary>Prepara la respuesta a una estacion con la decodificacion propia.</summary>
    /// <param name="fila">Fila elegida.</param>
    [RelayCommand]
    public async Task ResponderAsync(FilaRosterVm? fila)
    {
        if (fila is null)
        {
            return;
        }

        EstacionRoster? estacion = _roster.Obtener(fila.Clave);
        if (estacion is null || _operacion is null)
        {
            MensajeEstado = Textos.Formatear("Int_Responder_Error", fila.Indicativo);
            return;
        }

        try
        {
            await _operacion.SeleccionarEstacionAsync(estacion.Indicativo, estacion.Necesidad.Cuadricula, estacion.Snr, CancellationToken.None).ConfigureAwait(false);
            _despachar(() => MensajeEstado = Textos.Formatear("Int_Responder_Local", fila.Indicativo));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo preparar la respuesta a {Indicativo}.", fila.Indicativo);
            _despachar(() => MensajeEstado = Textos.Formatear("Int_Responder_Error", ex.Message));
        }
    }

    /// <summary>Reconstruye las filas visibles a partir del roster con los filtros actuales.</summary>
    public void ActualizarFilas()
    {
        DateTimeOffset ahora = DateTimeOffset.UtcNow;
        IReadOnlyList<EstacionRoster> todas = _roster.ObtenerEstaciones();
        List<EstacionRoster> visibles = todas
            .Where(e => (!SoloCq || e.Cq.EsCq) && (!SoloNecesarias || e.Necesidad.EsNecesaria))
            .OrderByDescending(e => e.Necesidad.EsNecesaria)
            .ThenByDescending(e => e.UltimaVez)
            .Take(500)
            .ToList();

        List<FilaRosterVm> filas = visibles.Select(e => CrearFila(e, ahora)).ToList();
        Filas.Clear();
        foreach (FilaRosterVm fila in filas)
        {
            Filas.Add(fila);
        }

        EstaVacio = todas.Count == 0;
        SinCoincidencias = todas.Count > 0 && filas.Count == 0;
        TotalTexto = Textos.Formatear("Int_Roster_Total", filas.Count, todas.Count);
    }

    private FilaRosterVm CrearFila(EstacionRoster e, DateTimeOffset ahora)
    {
        NecesidadIndicativo n = e.Necesidad;
        List<string> etiquetas = new();
        if (e.Cq.EsCq)
        {
            string cq = e.Cq.Modificador switch
            {
                ModificadorCq.Region => Textos.Formatear("Int_Cq_Region", e.Cq.Region ?? string.Empty),
                ModificadorCq.Ninguno => Textos["Int_Cq_Cq"],
                _ => Textos["Int_Cq_" + e.Cq.Modificador]
            };
            etiquetas.Add("☎ " + cq);
        }

        foreach (CategoriaNecesidad categoria in n.Categorias)
        {
            if (categoria == CategoriaNecesidad.YaConfirmado && !n.ConfirmacionDisponible)
            {
                continue;
            }

            etiquetas.Add(_iconos[categoria] + " " + Textos["Int_Cat_" + categoria]);
        }

        if (n.EntidadDesconocida)
        {
            etiquetas.Add("? " + Textos["Int_Cat_EntidadDesconocida"]);
        }
        else if (n.ZonaCq.HasValue && !n.ZonaSegura)
        {
            etiquetas.Add("? " + Textos["Int_Cat_ZonaNoSegura"]);
        }

        if (e.Resaltada)
        {
            etiquetas.Add("⚑ " + Textos["Int_Cat_Resaltada"]);
        }

        CategoriaNecesidad? principal = n.Categorias.Count > 0 ? n.Categorias[0] : null;
        double edad = Math.Max(0, (ahora - e.UltimaVez).TotalSeconds);
        return new FilaRosterVm
        {
            Clave = e.Clave,
            Indicativo = e.Indicativo,
            Entidad = n.Entidad is null ? "—" : RadioAficionado.Compartido.Idiomas.NombresRadio.Entidad(n.Entidad.Nombre, TextosEscritorio.Instancia.Idioma),
            Cuadricula = n.Cuadricula ?? "—",
            DistanciaRumbo = e.DistanciaKm.HasValue ? Textos.Formatear("Int_Km", Math.Round(e.DistanciaKm.Value)) + " / " + Math.Round(e.RumboGrados ?? 0) + "°" : "—",
            Snr = e.Snr.ToString(System.Globalization.CultureInfo.InvariantCulture),
            BandaModo = string.Join(" / ", new[] { ((BandaRadio?)e.Banda).ObtenerEtiqueta(), e.Modo?.ToString() ?? string.Empty }.Where(t => t.Length > 0)),
            Edad = edad < 90 ? Textos.Formatear("Int_Edad_Seg", Math.Round(edad)) : Textos.Formatear("Int_Edad_Min", Math.Round(edad / 60)),
            Etiquetas = string.Join("   ", etiquetas),
            Icono = principal.HasValue ? _iconos[principal.Value] : string.Empty,
            EsNecesaria = n.EsNecesaria,
            Resaltada = e.Resaltada
        };
    }

    private void SuscribirDecodificadores()
    {
        if (_suscrito)
        {
            return;
        }

        _suscrito = true;
        foreach (IDecodificadorDigital decodificador in _decodificadores.ObtenerTodos())
        {
            EventHandler<MensajeDecodificado> manejador = AlDecodificar;
            decodificador.MensajeDecodificadoRecibido += manejador;
            _suscripciones.Add((decodificador, manejador));
        }
    }

    private void AlDecodificar(object? emisor, MensajeDecodificado mensaje)
    {
        try
        {
            MensajeAnalizado analizado = AnalizadorMensajeCq.Analizar(mensaje.Texto);
            string? indicativo = !string.IsNullOrWhiteSpace(mensaje.IndicativoEmisor) && AnalizadorMensajeCq.PareceIndicativo(mensaje.IndicativoEmisor)
                ? mensaje.IndicativoEmisor
                : analizado.Origen;
            if (indicativo is null)
            {
                return;
            }

            _roster.Registrar(new DecodificacionRoster(
                indicativo,
                mensaje.IndicativoDestinatario ?? analizado.Destinatario,
                mensaje.MarcaDeTiempo,
                mensaje.Texto,
                mensaje.Localizador ?? analizado.Cuadricula,
                mensaje.Snr,
                mensaje.DeltaTiempo,
                mensaje.FrecuenciaAudioHz,
                null,
                mensaje.Modo,
                "local",
                analizado.Cq,
                null));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo registrar una decodificacion en el roster.");
        }
    }

    private void IniciarMantenimiento()
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            using PeriodicTimer temporizador = new(TimeSpan.FromSeconds(5));
            try
            {
                while (await temporizador.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    _roster.PurgarCaducadas();
                    _despachar(ActualizarFilas);
                }
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }, ct);
    }

    private void AlCambiarElRoster(object? emisor, (EstacionRoster Estacion, bool EsNueva) datos)
    {
        _despachar(ActualizarFilas);
    }

    private void AlCambiarElRosterVacio(object? emisor, IReadOnlyList<string> claves)
    {
        _despachar(ActualizarFilas);
    }

    private void AlLimpiarElRoster(object? emisor, string motivo)
    {
        _despachar(ActualizarFilas);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _roster.EstacionActualizada -= AlCambiarElRoster;
        _roster.EstacionesCaducadas -= AlCambiarElRosterVacio;
        _roster.Limpiado -= AlLimpiarElRoster;
        foreach ((IDecodificadorDigital decodificador, EventHandler<MensajeDecodificado> manejador) in _suscripciones)
        {
            decodificador.MensajeDecodificadoRecibido -= manejador;
        }

        _suscripciones.Clear();
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
