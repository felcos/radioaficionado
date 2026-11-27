using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Estacion compartida en la lista del movil.</summary>
public sealed class EstacionItem
{
    /// <summary>Crea el elemento a partir de lo que entrega el servidor.</summary>
    /// <param name="dto">Estacion.</param>
    /// <param name="textos">Textos para la descripcion.</param>
    public EstacionItem(EstacionMiembroDto dto, TextosMovil textos)
    {
        Dto = dto ?? throw new ArgumentNullException(nameof(dto));
        PuedeTransmitir = ReglasEstacionMovil.PuedeTransmitir(dto);
        SoloLectura = ReglasEstacionMovil.SoloLectura(dto);
        Titulo = dto.IndicativoPropietario;
        Descripcion = textos.Formato("estacion.item", textos["estacion.rol." + dto.Rol.ToLowerInvariant()], textos["estacion.miembro." + dto.Estado.ToLowerInvariant()],
            dto.Disponible ? textos["estacion.disponible"] : textos["estacion.noDisponible"]);
    }

    /// <summary>Datos del servidor.</summary>
    public EstacionMiembroDto Dto { get; }

    /// <summary>Identificador del propietario.</summary>
    public string PropietarioId => Dto.PropietarioId;

    /// <summary>Indicativo del propietario.</summary>
    public string Titulo { get; }

    /// <summary>Rol, estado y disponibilidad en texto.</summary>
    public string Descripcion { get; }

    /// <summary>true si la cuenta puede transmitir en esta estacion.</summary>
    public bool PuedeTransmitir { get; }

    /// <summary>true si la cuenta solo puede mirar.</summary>
    public bool SoloLectura { get; }
}

/// <summary>
/// Estacion compartida en el movil: unirse con una invitacion (codigo, enlace o QR), ver las estaciones y el estado del turno, pedir y
/// liberar el turno y ver en vivo la radio de solo lectura. El PTT sigue en la pestana Radio, con todas sus salvaguardas (armado,
/// mantener pulsado, latido y liberacion garantizada): aqui nunca se transmite.
/// </summary>
public partial class PanelEstacionMobileViewModel : ViewModelBase, IDisposable
{
    /// <summary>Cada cuanto se refresca el turno mientras la pantalla esta abierta (el servidor no avisa por el hub de los cambios de turno).</summary>
    public static readonly TimeSpan IntervaloRefresco = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _reloj;
    private ITimer? _temporizador;
    private int _refrescando;
    private readonly IServicioEstacionMovil _servicio;
    private readonly IServicioSesion _sesion;
    private readonly IClienteRelay _relay;
    private readonly IHiloUi _ui;
    private readonly IEscanerQr _escaner;
    private EstadoEstacionDto? _estado;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Estaciones a las que pertenece la cuenta.</summary>
    public ObservableCollection<EstacionItem> Estaciones { get; } = new();

    /// <summary>Codigo, enlace o contenido de QR de la invitacion.</summary>
    [ObservableProperty]
    private string _codigoInvitacion = string.Empty;

    /// <summary>El usuario acepta el aviso legal.</summary>
    [ObservableProperty]
    private bool _aceptaAvisoLegal;

    /// <summary>El usuario acepta las reglas de la casa.</summary>
    [ObservableProperty]
    private bool _aceptaReglas;

    /// <summary>Hay una operacion en curso.</summary>
    [ObservableProperty]
    private bool _cargando;

    /// <summary>No hay estaciones (y no hay error ni carga).</summary>
    [ObservableProperty]
    private bool _vacio = true;

    /// <summary>Mensaje de error (vacio si no hay).</summary>
    [ObservableProperty]
    private string _errorTexto = string.Empty;

    /// <summary>Mensaje informativo de la ultima accion.</summary>
    [ObservableProperty]
    private string _mensaje = string.Empty;

    /// <summary>Estacion elegida.</summary>
    [ObservableProperty]
    private EstacionItem? _seleccionada;

    /// <summary>Titular y cola en texto.</summary>
    [ObservableProperty]
    private string _turnoTexto = string.Empty;

    /// <summary>Posicion de la cuenta en el turno en texto.</summary>
    [ObservableProperty]
    private string _posicionTexto = string.Empty;

    /// <summary>La cuenta puede pedir turno.</summary>
    [ObservableProperty]
    private bool _puedePedirTurno;

    /// <summary>La cuenta tiene el turno o esta en la cola y puede liberarlo.</summary>
    [ObservableProperty]
    private bool _puedeLiberarTurno;

    /// <summary>Resumen en vivo de la radio de casa (solo lectura).</summary>
    [ObservableProperty]
    private string _vivoTexto = string.Empty;

    /// <summary>Aun no hay estado de la radio.</summary>
    [ObservableProperty]
    private bool _vivoVacio = true;

    /// <summary>El ultimo refresco automatico del turno fallo: se muestra el ultimo estado conocido.</summary>
    [ObservableProperty]
    private bool _turnoDesactualizado;

    /// <summary>Aviso de que el turno mostrado puede estar desactualizado (vacio si esta al dia).</summary>
    [ObservableProperty]
    private string _turnoAvisoTexto = string.Empty;

    /// <summary>Texto sobre el PTT segun el rol.</summary>
    [ObservableProperty]
    private string _pttAyuda = string.Empty;

    /// <summary>Crea el panel.</summary>
    /// <param name="servicio">Servicio de la estacion compartida.</param>
    /// <param name="sesion">Sesion.</param>
    /// <param name="relay">Cliente del relay (estado en vivo).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="ui">Hilo de la interfaz.</param>
    /// <param name="escaner">Lector de QR (opcional).</param>
    /// <param name="reloj">Reloj del refresco automatico del turno (opcional; por defecto el del sistema).</param>
    public PanelEstacionMobileViewModel(IServicioEstacionMovil servicio, IServicioSesion sesion, IClienteRelay relay, TextosMovil textos, IHiloUi ui, IEscanerQr? escaner = null, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _escaner = escaner ?? new EscanerQrNoDisponible();
        _relay.EstadoRigRecibido += OnEstadoRig;
        ActualizarVivo();
        ActualizarPtt();
    }

    /// <summary>true si la plataforma ofrece lectura de QR.</summary>
    public bool EscanerDisponible => _escaner.Disponible;

    /// <summary>Se une a una estacion con el codigo, enlace o QR escrito.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task UnirseAsync()
    {
        Mensaje = string.Empty;
        ErrorTexto = string.Empty;
        InvitacionAnalizada invitacion = AnalizadorInvitacion.Analizar(CodigoInvitacion);
        if (!invitacion.Valida)
        {
            ErrorTexto = Textos["estacion.error.codigo"];
            return;
        }

        Uri? servidor = _sesion.Servidor;
        if (invitacion.Servidor is not null && servidor is not null && !string.Equals(invitacion.Servidor, servidor.Host, StringComparison.OrdinalIgnoreCase))
        {
            ErrorTexto = Textos["estacion.error.servidorDistinto"];
            return;
        }

        if (!AceptaAvisoLegal || !AceptaReglas)
        {
            ErrorTexto = Textos["estacion.error.aceptar"];
            return;
        }

        Cargando = true;
        try
        {
            ResultadoApi<ResultadoUnirseEstacionDto> r = await _servicio.UnirseAsync(new SolicitudUnirseEstacionDto(invitacion.Codigo, AceptaAvisoLegal, AceptaReglas)).ConfigureAwait(true);
            if (!r.Exito || r.Valor is null)
            {
                ErrorTexto = r.Estado == EstadoApi.Caducada ? Textos["estacion.error.invitacionCaducada"] : ErroresApiMovil.Texto(Textos, r.Estado, r.EsperaSegundos);
                return;
            }

            CodigoInvitacion = string.Empty;
            Mensaje = string.Equals(r.Valor.Estado, "Pendiente", StringComparison.OrdinalIgnoreCase) ? Textos["estacion.unido.pendiente"] : Textos["estacion.unido"];
        }
        finally
        {
            Cargando = false;
        }

        await ActualizarAsync().ConfigureAwait(true);
    }

    /// <summary>Lee la invitacion con la camara (si la plataforma la ofrece) y se une.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task EscanearAsync()
    {
        if (!_escaner.Disponible)
        {
            ErrorTexto = Textos["estacion.error.sinCamara"];
            return;
        }

        ErrorTexto = string.Empty;
        Mensaje = string.Empty;
        string? texto;
        try
        {
            texto = await _escaner.EscanearAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or NotSupportedException or IOException)
        {
            // Permiso de camara denegado o camara ocupada: el usuario aun puede pegar el enlace.
            ErrorTexto = Textos["estacion.error.camara"];
            return;
        }

        if (string.IsNullOrWhiteSpace(texto))
        {
            return;
        }

        CodigoInvitacion = texto;
        InvitacionAnalizada invitacion = AnalizadorInvitacion.Analizar(texto);
        Uri? servidor = _sesion.Servidor;
        if (!invitacion.Valida)
        {
            ErrorTexto = Textos["estacion.error.codigo"];
        }
        else if (invitacion.Servidor is not null && servidor is not null && !string.Equals(invitacion.Servidor, servidor.Host, StringComparison.OrdinalIgnoreCase))
        {
            ErrorTexto = Textos["estacion.error.servidorDistinto"];
        }
        else
        {
            Mensaje = Textos["estacion.qr.leido"];
        }
    }

    /// <summary>
    /// Empieza a refrescar el turno cada <see cref="IntervaloRefresco"/>. La vista lo llama al mostrarse. Es idempotente.
    /// </summary>
    public void IniciarRefresco()
    {
        if (_temporizador is not null)
        {
            return;
        }

        _temporizador = _reloj.CreateTimer(_ => _ = RefrescarTurnoSilenciosoAsync(), null, IntervaloRefresco, IntervaloRefresco);
    }

    /// <summary>Deja de refrescar el turno (la vista lo llama al ocultarse, para no gastar datos ni bateria en segundo plano).</summary>
    public void DetenerRefresco()
    {
        _temporizador?.Dispose();
        _temporizador = null;
    }

    /// <summary>true si el refresco automatico esta en marcha.</summary>
    public bool RefrescoActivo => _temporizador is not null;

    /// <summary>
    /// Un refresco de fondo del turno: no muestra la carga ni borra mensajes ni errores; si falla mantiene el ultimo estado y lo avisa.
    /// Se omite si hay otra operacion en curso o no hay estacion elegida.
    /// </summary>
    /// <returns>Tarea.</returns>
    public async Task RefrescarTurnoSilenciosoAsync()
    {
        EstacionItem? estacion = Seleccionada;
        if (estacion is null || Cargando || Interlocked.Exchange(ref _refrescando, 1) == 1)
        {
            return;
        }

        try
        {
            ResultadoApi<EstadoEstacionDto> r = await _servicio.ObtenerEstadoAsync(estacion.PropietarioId).ConfigureAwait(false);
            _ui.Publicar(() =>
            {
                if (Seleccionada?.PropietarioId != estacion.PropietarioId)
                {
                    return;
                }

                if (r.Exito && r.Valor is not null)
                {
                    AplicarEstado(r.Valor);
                    TurnoDesactualizado = false;
                    TurnoAvisoTexto = string.Empty;
                }
                else
                {
                    TurnoDesactualizado = true;
                    TurnoAvisoTexto = Textos["estacion.turno.desactualizado"];
                }
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            _ui.Publicar(() =>
            {
                TurnoDesactualizado = true;
                TurnoAvisoTexto = Textos["estacion.turno.desactualizado"];
            });
        }
        finally
        {
            Interlocked.Exchange(ref _refrescando, 0);
        }
    }

    /// <summary>Recarga las estaciones y el estado del turno de la elegida.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ActualizarAsync()
    {
        ErrorTexto = string.Empty;
        Cargando = true;
        try
        {
            ResultadoApi<IReadOnlyList<EstacionMiembroDto>> r = await _servicio.ListarMisAsync().ConfigureAwait(true);
            if (!r.Exito || r.Valor is null)
            {
                ErrorTexto = ErroresApiMovil.Texto(Textos, r.Estado, r.EsperaSegundos);
                Vacio = Estaciones.Count == 0;
                return;
            }

            string? anterior = Seleccionada?.PropietarioId;
            Estaciones.Clear();
            foreach (EstacionMiembroDto dto in r.Valor)
            {
                Estaciones.Add(new EstacionItem(dto, Textos));
            }

            Vacio = Estaciones.Count == 0;
            Seleccionada = Estaciones.FirstOrDefault(e => e.PropietarioId == anterior) ?? Estaciones.FirstOrDefault();
        }
        finally
        {
            Cargando = false;
        }

        await ActualizarTurnoAsync().ConfigureAwait(true);
    }

    /// <summary>Al elegir otra estacion se carga su turno.</summary>
    /// <param name="value">Estacion elegida.</param>
    partial void OnSeleccionadaChanged(EstacionItem? value)
    {
        _estado = null;
        TurnoTexto = string.Empty;
        PosicionTexto = string.Empty;
        ActualizarPtt();
        ActualizarBotonesTurno();
    }

    /// <summary>Carga el estado del turno de la estacion elegida.</summary>
    /// <returns>Tarea.</returns>
    public async Task ActualizarTurnoAsync()
    {
        EstacionItem? estacion = Seleccionada;
        if (estacion is null)
        {
            return;
        }

        ResultadoApi<EstadoEstacionDto> r = await _servicio.ObtenerEstadoAsync(estacion.PropietarioId).ConfigureAwait(true);
        if (!r.Exito || r.Valor is null)
        {
            ErrorTexto = ErroresApiMovil.Texto(Textos, r.Estado, r.EsperaSegundos);
            return;
        }

        AplicarEstado(r.Valor);
    }

    /// <summary>Pide el turno de transmision de la estacion elegida.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task PedirTurnoAsync()
    {
        EstacionItem? estacion = Seleccionada;
        if (estacion is null || !estacion.PuedeTransmitir)
        {
            ErrorTexto = Textos["estacion.error.sinPermisoTransmitir"];
            return;
        }

        ErrorTexto = string.Empty;
        Cargando = true;
        try
        {
            ResultadoApi<EstadoEstacionDto> r = await _servicio.PedirTurnoAsync(estacion.PropietarioId).ConfigureAwait(true);
            if (!r.Exito || r.Valor is null)
            {
                ErrorTexto = ErroresApiMovil.Texto(Textos, r.Estado, r.EsperaSegundos);
                return;
            }

            AplicarEstado(r.Valor);
            Mensaje = Textos["estacion.turno.pedido"];
        }
        finally
        {
            Cargando = false;
        }
    }

    /// <summary>Libera el turno o sale de la cola.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task LiberarTurnoAsync()
    {
        EstacionItem? estacion = Seleccionada;
        if (estacion is null)
        {
            return;
        }

        ErrorTexto = string.Empty;
        Cargando = true;
        try
        {
            ResultadoApi<EstadoEstacionDto> r = await _servicio.LiberarTurnoAsync(estacion.PropietarioId).ConfigureAwait(true);
            if (!r.Exito || r.Valor is null)
            {
                ErrorTexto = ErroresApiMovil.Texto(Textos, r.Estado, r.EsperaSegundos);
                return;
            }

            AplicarEstado(r.Valor);
            Mensaje = Textos["estacion.turno.liberado"];
        }
        finally
        {
            Cargando = false;
        }
    }

    private void AplicarEstado(EstadoEstacionDto estado)
    {
        _estado = estado;
        string titular = estado.Titular is null ? Textos["estacion.turno.libre"] : Textos.Formato("estacion.turno.titular", estado.Titular);
        TurnoTexto = estado.Cola.Count == 0 ? titular : titular + " · " + Textos.Formato("estacion.turno.cola", estado.Cola.Count);
        if (estado.CorteActivo)
        {
            TurnoTexto += " · " + Textos["estacion.turno.corte"];
        }
        else if (estado.Suspendido)
        {
            TurnoTexto += " · " + Textos["estacion.turno.suspendido"];
        }

        int posicion = ReglasEstacionMovil.PosicionEnTurno(estado, _sesion.UsuarioId);
        PosicionTexto = posicion switch
        {
            0 => Textos["estacion.posicion.tienes"],
            > 0 => Textos.Formato("estacion.posicion.cola", posicion),
            _ => string.Empty
        };
        ActualizarBotonesTurno();
    }

    private void ActualizarBotonesTurno()
    {
        EstacionItem? estacion = Seleccionada;
        int posicion = _estado is null ? -1 : ReglasEstacionMovil.PosicionEnTurno(_estado, _sesion.UsuarioId);
        bool bloqueado = _estado is { CorteActivo: true } or { Suspendido: true };
        PuedePedirTurno = estacion is { PuedeTransmitir: true } && _estado is not null && posicion < 0 && !bloqueado;
        PuedeLiberarTurno = estacion is not null && posicion >= 0;
    }

    private void ActualizarPtt()
    {
        EstacionItem? estacion = Seleccionada;
        PttAyuda = estacion is null
            ? Textos["estacion.ptt.sinEstacion"]
            : estacion.SoloLectura ? Textos["estacion.ptt.soloLectura"]
            : estacion.PuedeTransmitir ? Textos["estacion.ptt.pestanaRadio"] : Textos["estacion.ptt.sinPermiso"];
    }

    private void OnEstadoRig(EstadoRigRemotoDto estado) => _ui.Publicar(ActualizarVivo);

    /// <summary>Actualiza el resumen en vivo con el ultimo estado conocido de la radio.</summary>
    public void ActualizarVivo()
    {
        EstadoRigRemotoDto? e = _relay.UltimoEstadoRig;
        VivoVacio = e is null;
        if (e is null)
        {
            VivoTexto = string.Empty;
            return;
        }

        string transmision = e.Transmitiendo ? Textos["estacion.vivo.tx"] : Textos["estacion.vivo.rx"];
        VivoTexto = Textos.Formato("estacion.vivo", e.FrecuenciaDisplay, e.Modo, e.NivelSenal.ToString(CultureInfo.InvariantCulture), e.Swr.ToString("0.0", CultureInfo.InvariantCulture), transmision);
    }

    /// <summary>Libera la suscripcion al relay.</summary>
    public void Dispose()
    {
        DetenerRefresco();
        _relay.EstadoRigRecibido -= OnEstadoRig;
    }
}
