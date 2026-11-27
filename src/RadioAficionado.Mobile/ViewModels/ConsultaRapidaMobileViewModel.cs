using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Contacto anterior con un indicativo en la consulta rapida.</summary>
/// <param name="Fecha">Fecha y hora UTC.</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Senal">Senal enviada y recibida.</param>
public sealed record ContactoPrevioItem(string Fecha, string Banda, string Modo, string Senal);

/// <summary>
/// Consulta rapida del logbook en el movil: al teclear un indicativo dice si ya se ha trabajado (y en que bandas y modos), si seria
/// nuevo en la banda y el modo de la radio de casa, que entidad es por su prefijo y permite registrar el contacto con un toque tomando la
/// frecuencia y el modo de la radio en vivo. Se complementa con el registro manual del panel de Logbook.
/// </summary>
public partial class ConsultaRapidaMobileViewModel : ViewModelBase
{
    /// <summary>Minutos dentro de los que un contacto igual (indicativo, banda y modo) se considera duplicado.</summary>
    public const int MinutosDuplicado = 10;

    private readonly IRepositorioQso _repositorio;
    private readonly IServicioConfiguracion _configuracion;
    private readonly IClienteRelay _relay;
    private readonly TimeProvider _reloj;
    private IReadOnlyList<Qso> _previos = Array.Empty<Qso>();
    private string _consultado = string.Empty;

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Ultimos contactos con el indicativo consultado.</summary>
    public ObservableCollection<ContactoPrevioItem> Previos { get; } = new();

    /// <summary>Indicativo escrito.</summary>
    [ObservableProperty]
    private string _indicativo = string.Empty;

    /// <summary>Senal enviada para el registro rapido.</summary>
    [ObservableProperty]
    private string _senalEnviada = "59";

    /// <summary>Permite registrar aunque haya un contacto igual en los ultimos minutos.</summary>
    [ObservableProperty]
    private bool _permitirDuplicado;

    /// <summary>Resumen de lo trabajado (veces, bandas).</summary>
    [ObservableProperty]
    private string _resumenTexto = string.Empty;

    /// <summary>Entidad (pais, continente y zonas) deducida del prefijo.</summary>
    [ObservableProperty]
    private string _entidadTexto = string.Empty;

    /// <summary>Estado respecto a la banda y el modo de la radio en vivo.</summary>
    [ObservableProperty]
    private string _bandaActualTexto = string.Empty;

    /// <summary>Radio en vivo usada para el registro (frecuencia y modo).</summary>
    [ObservableProperty]
    private string _radioTexto = string.Empty;

    /// <summary>Hay una consulta o un registro en curso.</summary>
    [ObservableProperty]
    private bool _cargando;

    /// <summary>Todavia no se ha consultado nada.</summary>
    [ObservableProperty]
    private bool _vacio = true;

    /// <summary>Se puede registrar el contacto consultado.</summary>
    [ObservableProperty]
    private bool _puedeRegistrar;

    /// <summary>Error de la ultima accion.</summary>
    [ObservableProperty]
    private string _errorTexto = string.Empty;

    /// <summary>Resultado de la ultima accion.</summary>
    [ObservableProperty]
    private string _mensaje = string.Empty;

    /// <summary>Crea el panel.</summary>
    /// <param name="repositorio">Repositorio de contactos.</param>
    /// <param name="configuracion">Configuracion (indicativo propio).</param>
    /// <param name="relay">Cliente del relay (radio en vivo).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="reloj">Reloj.</param>
    public ConsultaRapidaMobileViewModel(IRepositorioQso repositorio, IServicioConfiguracion configuracion, IClienteRelay relay, TextosMovil textos, TimeProvider reloj)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Traduce el modo de la radio al nombre de modo ADIF (USB y LSB son SSB).</summary>
    /// <param name="modoRadio">Modo que informa la radio.</param>
    /// <param name="modo">Modo resultante.</param>
    /// <returns>true si se reconoce.</returns>
    public static bool TraducirModo(string? modoRadio, out ModoOperacion modo)
    {
        string texto = (modoRadio ?? string.Empty).Trim().ToUpperInvariant();
        string adif = texto is "USB" or "LSB" ? "SSB" : texto is "CW-R" or "CWR" ? "CW" : texto is "PKTUSB" or "PKTLSB" or "DATA-U" or "DATA-L" ? "FT8" : texto;
        return ModoOperacionExtensiones.IntentarDesdeAdif(adif, out modo);
    }

    /// <summary>Consulta el indicativo escrito en el logbook y por prefijo.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ConsultarAsync()
    {
        ErrorTexto = string.Empty;
        Mensaje = string.Empty;
        (bool valido, string baseCall, _) = ServicioConsultaIndicativos.Normalizar(Indicativo);
        if (!valido)
        {
            ErrorTexto = Textos["consulta.error.indicativo"];
            return;
        }

        Cargando = true;
        try
        {
            _previos = await _repositorio.BuscarPorIndicativoAsync(new Indicativo(baseCall), CancellationToken.None).ConfigureAwait(true);
            _consultado = baseCall;
            Vacio = false;
            Previos.Clear();
            foreach (Qso q in _previos.OrderByDescending(x => x.FechaHoraInicio).Take(10))
            {
                Previos.Add(new ContactoPrevioItem(
                    q.FechaHoraInicio.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                    Etiqueta(NombreBanda(q)),
                    q.Modo.ObtenerNombreAdif(),
                    q.SenalEnviada + "/" + q.SenalRecibida));
            }

            ResumenTexto = ConstruirResumen();
            DatosIndicativo? prefijo = ServicioConsultaIndicativos.DatosDePrefijo(baseCall, _reloj.GetUtcNow());
            EntidadTexto = prefijo is null
                ? Textos["consulta.entidad.desconocida"]
                : Textos.Formato("consulta.entidad", prefijo.Pais ?? "-", prefijo.Continente ?? "-", prefijo.ZonaCq?.ToString(CultureInfo.InvariantCulture) ?? "-", prefijo.ZonaItu?.ToString(CultureInfo.InvariantCulture) ?? "-");
            ActualizarRadio();
            PuedeRegistrar = true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        {
            ErrorTexto = Textos["consulta.error.logbook"];
        }
        finally
        {
            Cargando = false;
        }
    }

    private static string BandaDeRadio(EstadoRigRemotoDto e)
    {
        try
        {
            BandaRadio? banda = Frecuencia.DesdeHz(e.FrecuenciaHz).ObtenerBanda();
            return banda.HasValue ? banda.Value.ToString() : string.Create(CultureInfo.InvariantCulture, $"{e.FrecuenciaHz / 1_000_000.0:F3}");
        }
        catch (ArgumentException)
        {
            return e.Banda;
        }
    }

    /// <summary>Nombre de la banda en el idioma actual a partir de su clave interna (nombre del enum, "20m" o una frecuencia).</summary>
    private string Etiqueta(string claveBanda) => NombresRadio.Banda(claveBanda, Textos.Idioma);

    private static string NombreBanda(Qso q)
    {
        BandaRadio? banda = q.Frecuencia.ObtenerBanda();
        return banda.HasValue ? banda.Value.ToString() : string.Create(CultureInfo.InvariantCulture, $"{q.Frecuencia.MHz:F3}");
    }

    private string ConstruirResumen()
    {
        if (_previos.Count == 0)
        {
            return Textos["consulta.nuevo"];
        }

        string bandas = string.Join(" ", _previos.Select(NombreBanda).Distinct().OrderBy(b => b, StringComparer.Ordinal).Select(Etiqueta));
        return Textos.Formato("consulta.trabajado", _previos.Count, bandas);
    }

    /// <summary>Vuelve a leer la radio en vivo y actualiza si el contacto seria nuevo en su banda y modo.</summary>
    public void ActualizarRadio()
    {
        EstadoRigRemotoDto? e = _relay.UltimoEstadoRig;
        if (e is null)
        {
            RadioTexto = Textos["consulta.radio.sinEstado"];
            BandaActualTexto = string.Empty;
            return;
        }

        RadioTexto = Textos.Formato("consulta.radio", e.FrecuenciaDisplay, e.Modo);
        if (_consultado.Length == 0 || !TraducirModo(e.Modo, out ModoOperacion modo))
        {
            BandaActualTexto = string.Empty;
            return;
        }

        string banda = BandaDeRadio(e);
        bool yaEnBandaModo = _previos.Any(q => q.Modo == modo && NombreBanda(q) == banda);
        bool yaEnBanda = _previos.Any(q => NombreBanda(q) == banda);
        BandaActualTexto = yaEnBandaModo
            ? Textos.Formato("consulta.yaEnBandaModo", Etiqueta(banda), modo.ObtenerNombreAdif())
            : yaEnBanda ? Textos.Formato("consulta.nuevoModo", Etiqueta(banda), modo.ObtenerNombreAdif()) : Textos.Formato("consulta.nuevaBanda", Etiqueta(banda));
    }

    /// <summary>Registra el contacto consultado con la frecuencia y el modo de la radio en vivo.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task RegistrarAsync()
    {
        ErrorTexto = string.Empty;
        Mensaje = string.Empty;
        if (_consultado.Length == 0)
        {
            ErrorTexto = Textos["consulta.error.indicativo"];
            return;
        }

        EstadoRigRemotoDto? e = _relay.UltimoEstadoRig;
        if (e is null || e.FrecuenciaHz <= 0)
        {
            ErrorTexto = Textos["consulta.error.sinRadio"];
            return;
        }

        if (!TraducirModo(e.Modo, out ModoOperacion modo))
        {
            ErrorTexto = Textos.Formato("consulta.error.modo", e.Modo);
            return;
        }

        string senal = SenalEnviada?.Trim() ?? string.Empty;
        if (senal.Length is < 1 or > 4)
        {
            ErrorTexto = Textos["consulta.error.senal"];
            return;
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        string banda = BandaDeRadio(e);
        bool duplicado = _previos.Any(q => q.Modo == modo && NombreBanda(q) == banda && (ahora - q.FechaHoraInicio).Duration() < TimeSpan.FromMinutes(MinutosDuplicado));
        if (duplicado && !PermitirDuplicado)
        {
            ErrorTexto = Textos.Formato("consulta.error.duplicado", MinutosDuplicado);
            return;
        }

        Cargando = true;
        try
        {
            ConfiguracionCompleta configuracion = await _configuracion.CargarAsync(CancellationToken.None).ConfigureAwait(true);
            string propio = string.IsNullOrWhiteSpace(configuracion.Estacion.IndicativoPropio) ? "N0CALL" : configuracion.Estacion.IndicativoPropio;
            Qso nuevo = Qso.Crear(new Indicativo(propio), new Indicativo(_consultado), ahora, Frecuencia.DesdeHz(e.FrecuenciaHz), modo, senal);
            await _repositorio.AgregarAsync(nuevo, CancellationToken.None).ConfigureAwait(true);
            Mensaje = Textos.Formato("consulta.registrado", _consultado);
            await ConsultarAsync().ConfigureAwait(true);
            Mensaje = Textos.Formato("consulta.registrado", _consultado);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        {
            ErrorTexto = Textos["consulta.error.registrar"];
        }
        finally
        {
            Cargando = false;
        }
    }
}
