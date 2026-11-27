using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.ViewModels;

/// <summary>Spot de POTA o SOTA tal como se muestra.</summary>
/// <param name="Spot">Datos del spot.</param>
/// <param name="Banda">Banda (vacia si no se conoce).</param>
/// <param name="Titulo">Indicativo y referencia.</param>
/// <param name="Detalle">Frecuencia, modo, hora y comentario.</param>
public sealed record SpotItem(SpotActivacion Spot, string Banda, string Titulo, string Detalle)
{
    /// <summary>Frecuencia en Hz (para sintonizar).</summary>
    public long FrecuenciaHz => Spot.FrecuenciaHz;

    /// <summary>Programa en texto (POTA o SOTA).</summary>
    public string Programa => Spot.Programa.ToString().ToUpperInvariant();
}

/// <summary>Concurso del calendario tal como se muestra.</summary>
/// <param name="Concurso">Datos del concurso.</param>
/// <param name="Titulo">Nombre.</param>
/// <param name="Horario">Inicio y fin en UTC.</param>
/// <param name="Estado">En curso, proximo o terminado, en texto.</param>
/// <param name="EnCurso">true si esta en marcha.</param>
public sealed record ConcursoItem(EntradaCalendarioConcurso Concurso, string Titulo, string Horario, string Estado, bool EnCurso)
{
    /// <summary>Bandas y modos en texto.</summary>
    public string Detalle => string.Join(" ", Concurso.Bandas.Concat(Concurso.Modos));
}

/// <summary>
/// Servicios en linea en el movil: consulta de indicativos (por el servidor de la cuenta, con respaldo local por prefijo), spots de
/// POTA y SOTA con toque para sintonizar la radio de casa y calendario de concursos. Todo con copia local para ver sin conexion.
/// </summary>
public partial class PanelServiciosLineaMobileViewModel : ViewModelBase
{
    /// <summary>Valores del filtro de programa (vacio = todos).</summary>
    public static readonly IReadOnlyList<string> Programas = new[] { string.Empty, "POTA", "SOTA" };

    /// <summary>Valores del filtro de dias del calendario.</summary>
    public static readonly IReadOnlyList<int> OpcionesDias = new[] { 7, 30, 60 };

    /// <summary>Valores del filtro de programa (instancia, para el enlace de la vista).</summary>
    public IReadOnlyList<string> ProgramasDisponibles => Programas;

    /// <summary>Valores del filtro de dias (instancia, para el enlace de la vista).</summary>
    public IReadOnlyList<int> DiasDisponibles => OpcionesDias;

    private readonly IConsultaIndicativoMovil _consulta;
    private readonly IServiciosLineaMovil _servicios;
    private readonly IClienteRelay _relay;
    private readonly TimeProvider _reloj;
    private IReadOnlyList<SpotActivacion> _spots = Array.Empty<SpotActivacion>();
    private IReadOnlyList<EntradaCalendarioConcurso> _concursos = Array.Empty<EntradaCalendarioConcurso>();

    /// <summary>Textos traducidos.</summary>
    public TextosMovil Textos { get; }

    /// <summary>Spots que cumplen los filtros.</summary>
    public ObservableCollection<SpotItem> Spots { get; } = new();

    /// <summary>Concursos que cumplen los filtros.</summary>
    public ObservableCollection<ConcursoItem> Concursos { get; } = new();

    /// <summary>Bandas para filtrar (la primera, vacia, es todas).</summary>
    public ObservableCollection<string> BandasFiltro { get; } = new() { string.Empty };

    /// <summary>Indicativo escrito para consultar.</summary>
    [ObservableProperty]
    private string _indicativo = string.Empty;

    /// <summary>Resultado de la consulta en texto (varias lineas).</summary>
    [ObservableProperty]
    private string _resultadoIndicativo = string.Empty;

    /// <summary>Aviso de que los datos son aproximados (solo prefijo).</summary>
    [ObservableProperty]
    private string _avisoIndicativo = string.Empty;

    /// <summary>Filtro de programa de los spots.</summary>
    [ObservableProperty]
    private string _programaFiltro = string.Empty;

    /// <summary>Filtro de banda de los spots.</summary>
    [ObservableProperty]
    private string _bandaFiltro = string.Empty;

    /// <summary>Dias que cubre el calendario.</summary>
    [ObservableProperty]
    private int _dias = 30;

    /// <summary>Hay una carga en curso.</summary>
    [ObservableProperty]
    private bool _cargando;

    /// <summary>No hay spots que mostrar (sin carga ni error).</summary>
    [ObservableProperty]
    private bool _spotsVacio = true;

    /// <summary>No hay concursos que mostrar.</summary>
    [ObservableProperty]
    private bool _concursosVacio = true;

    /// <summary>Error de la ultima operacion.</summary>
    [ObservableProperty]
    private string _errorTexto = string.Empty;

    /// <summary>Estado de los datos de spots (hora o aviso de copia).</summary>
    [ObservableProperty]
    private string _estadoSpots = string.Empty;

    /// <summary>Estado de los datos del calendario.</summary>
    [ObservableProperty]
    private string _estadoConcursos = string.Empty;

    /// <summary>Resultado de la ultima accion (por ejemplo, sintonizar).</summary>
    [ObservableProperty]
    private string _mensaje = string.Empty;

    /// <summary>Crea el panel.</summary>
    /// <param name="consulta">Consulta de indicativos.</param>
    /// <param name="servicios">Spots y calendario.</param>
    /// <param name="relay">Cliente del relay (sintonizar).</param>
    /// <param name="textos">Textos.</param>
    /// <param name="reloj">Reloj.</param>
    public PanelServiciosLineaMobileViewModel(IConsultaIndicativoMovil consulta, IServiciosLineaMovil servicios, IClienteRelay relay, TextosMovil textos, TimeProvider reloj)
    {
        _consulta = consulta ?? throw new ArgumentNullException(nameof(consulta));
        _servicios = servicios ?? throw new ArgumentNullException(nameof(servicios));
        _relay = relay ?? throw new ArgumentNullException(nameof(relay));
        Textos = textos ?? throw new ArgumentNullException(nameof(textos));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    partial void OnProgramaFiltroChanged(string value) => AplicarFiltroSpots();

    partial void OnBandaFiltroChanged(string value) => AplicarFiltroSpots();

    partial void OnDiasChanged(int value) => AplicarFiltroConcursos();

    /// <summary>Consulta el indicativo escrito.</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public async Task ConsultarIndicativoAsync()
    {
        ErrorTexto = string.Empty;
        ResultadoIndicativo = string.Empty;
        AvisoIndicativo = string.Empty;
        Cargando = true;
        try
        {
            ResultadoConsultaIndicativoMovil r = await _consulta.ConsultarAsync(Indicativo).ConfigureAwait(true);
            switch (r.Estado)
            {
                case EstadoConsultaMovil.Invalido:
                    ErrorTexto = Textos["servicios.error.indicativo"];
                    break;
                case EstadoConsultaMovil.NoEncontrado:
                    ErrorTexto = Textos["servicios.indicativo.noEncontrado"];
                    break;
                default:
                    ResultadoIndicativo = FormatearIndicativo(r.Datos!);
                    if (r.Estado == EstadoConsultaMovil.Aproximado)
                    {
                        AvisoIndicativo = Textos["servicios.indicativo.aproximado"];
                    }

                    break;
            }
        }
        finally
        {
            Cargando = false;
        }
    }

    private string FormatearIndicativo(DatosIndicativo d)
    {
        List<string> lineas = new() { d.Indicativo.ToUpperInvariant() };
        void Anadir(string clave, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                lineas.Add(Textos[clave] + ": " + valor);
            }
        }

        Anadir("servicios.dato.nombre", d.Nombre);
        Anadir("servicios.dato.localidad", d.Localidad);
        Anadir("servicios.dato.pais", d.Pais);
        Anadir("servicios.dato.continente", d.Continente);
        Anadir("servicios.dato.cuadricula", d.Cuadricula);
        Anadir("servicios.dato.zonaCq", d.ZonaCq?.ToString(CultureInfo.InvariantCulture));
        Anadir("servicios.dato.zonaItu", d.ZonaItu?.ToString(CultureInfo.InvariantCulture));
        Anadir("servicios.dato.qsl", d.GestorQsl);
        Anadir("servicios.dato.fuente", d.Fuente);
        return string.Join("\n", lineas);
    }

    /// <summary>Descarga los spots de POTA y SOTA (o usa la copia guardada si no hay respuesta).</summary>
    /// <param name="forzar">true para ignorar el intervalo minimo.</param>
    /// <returns>Tarea.</returns>
    public async Task CargarSpotsAsync(bool forzar)
    {
        ErrorTexto = string.Empty;
        Cargando = true;
        try
        {
            ListaExterna<SpotActivacion> r = await _servicios.ObtenerSpotsAsync(forzar).ConfigureAwait(true);
            _spots = r.Datos;
            EstadoSpots = DescribirEstado(r.DeCopia, r.ObtenidoUtc, r.Resultado);
            if (r.Datos.Count == 0 && r.Resultado != ResultadoFuente.Ok)
            {
                ErrorTexto = TextoResultado(r.Resultado);
            }

            ReconstruirBandas();
            AplicarFiltroSpots();
        }
        finally
        {
            Cargando = false;
        }
    }

    /// <summary>Descarga el calendario de concursos (o usa la copia guardada si no hay respuesta).</summary>
    /// <param name="forzar">true para ignorar el intervalo minimo.</param>
    /// <returns>Tarea.</returns>
    public async Task CargarConcursosAsync(bool forzar)
    {
        ErrorTexto = string.Empty;
        Cargando = true;
        try
        {
            ListaExterna<EntradaCalendarioConcurso> r = await _servicios.ObtenerConcursosAsync(forzar).ConfigureAwait(true);
            _concursos = r.Datos;
            EstadoConcursos = DescribirEstado(r.DeCopia, r.ObtenidoUtc, r.Resultado);
            if (r.Datos.Count == 0 && r.Resultado != ResultadoFuente.Ok)
            {
                ErrorTexto = TextoResultado(r.Resultado);
            }

            AplicarFiltroConcursos();
        }
        finally
        {
            Cargando = false;
        }
    }

    /// <summary>Actualiza los spots ignorando el intervalo minimo (boton de actualizar).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task ActualizarSpotsAsync() => CargarSpotsAsync(true);

    /// <summary>Actualiza el calendario ignorando el intervalo minimo (boton de actualizar).</summary>
    /// <returns>Tarea.</returns>
    [RelayCommand]
    public Task ActualizarConcursosAsync() => CargarConcursosAsync(true);

    /// <summary>Sintoniza la radio de casa en la frecuencia de un spot (la radio decide si lo acepta).</summary>
    /// <param name="spot">Spot.</param>
    /// <returns>Tarea.</returns>
    public async Task SintonizarAsync(SpotItem? spot)
    {
        if (spot is null)
        {
            return;
        }

        Mensaje = string.Empty;
        ErrorTexto = string.Empty;
        RespuestaRemotoRig respuesta = await ComandosRadio.SintonizarAsync(_relay, spot.FrecuenciaHz).ConfigureAwait(true);
        if (respuesta.Exitoso)
        {
            Mensaje = Textos.Formato("servicios.sintonizado", spot.Spot.Activador);
        }
        else
        {
            ErrorTexto = Textos.Formato("radio.rechazado", respuesta.MensajeError ?? string.Empty);
        }
    }

    private string TextoResultado(ResultadoFuente r) => r switch
    {
        ResultadoFuente.Limitado => Textos["servicios.error.limitado"],
        ResultadoFuente.FormatoNoReconocido => Textos["servicios.error.formato"],
        _ => Textos["servicios.error.sinRespuesta"]
    };

    private string DescribirEstado(bool deCopia, DateTime? obtenidoUtc, ResultadoFuente resultado)
    {
        if (obtenidoUtc is null)
        {
            return string.Empty;
        }

        string hora = obtenidoUtc.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return deCopia || resultado != ResultadoFuente.Ok ? Textos.Formato("servicios.copia", hora) : Textos.Formato("servicios.actualizado", hora);
    }

    private void ReconstruirBandas()
    {
        string actual = BandaFiltro;
        BandasFiltro.Clear();
        BandasFiltro.Add(string.Empty);
        foreach (string banda in _spots.Select(s => BandaDe(s.FrecuenciaHz, Textos.Idioma)).Where(b => b.Length > 0).Distinct().OrderBy(b => b, StringComparer.Ordinal))
        {
            BandasFiltro.Add(banda);
        }

        if (!BandasFiltro.Contains(actual))
        {
            BandaFiltro = string.Empty;
        }
    }

    /// <summary>Nombre de la banda de una frecuencia (vacio si esta fuera de las bandas conocidas).</summary>
    /// <param name="hz">Frecuencia en Hz.</param>
    /// <param name="idioma">Idioma del nombre (es por defecto).</param>
    /// <returns>Banda.</returns>
    public static string BandaDe(long hz, string? idioma = null)
    {
        try
        {
            BandaRadio? banda = Frecuencia.DesdeHz(hz).ObtenerBanda();
            return banda.HasValue ? NombresRadio.Banda(banda.Value.ToString(), idioma) : string.Empty;
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    private void AplicarFiltroSpots()
    {
        Spots.Clear();
        foreach (SpotActivacion s in _spots)
        {
            string banda = BandaDe(s.FrecuenciaHz, Textos.Idioma);
            if (ProgramaFiltro.Length > 0 && !string.Equals(s.Programa.ToString(), ProgramaFiltro, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (BandaFiltro.Length > 0 && banda != BandaFiltro)
            {
                continue;
            }

            string referencia = string.IsNullOrWhiteSpace(s.Referencia) ? string.Empty : " · " + s.Referencia;
            string comentario = string.IsNullOrWhiteSpace(s.Comentario) ? string.Empty : " · " + s.Comentario;
            string detalle = string.Create(CultureInfo.InvariantCulture, $"{s.FrecuenciaHz / 1_000_000.0:0.000} MHz · {s.Modo} · {s.Hora.UtcDateTime:HH:mm} UTC{comentario}");
            Spots.Add(new SpotItem(s, banda, s.Activador.ToUpperInvariant() + referencia, detalle));
        }

        SpotsVacio = Spots.Count == 0;
    }

    private void AplicarFiltroConcursos()
    {
        Concursos.Clear();
        DateTimeOffset ahora = _reloj.GetUtcNow();
        DateTimeOffset limite = ahora.AddDays(Dias);
        foreach (EntradaCalendarioConcurso c in _concursos)
        {
            if (c.FinUtc < ahora || c.InicioUtc > limite)
            {
                continue;
            }

            bool enCurso = c.InicioUtc <= ahora && ahora <= c.FinUtc;
            string horario = c.InicioUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " - " + c.FinUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
            Concursos.Add(new ConcursoItem(c, c.Nombre, horario, enCurso ? Textos["servicios.concurso.enCurso"] : Textos["servicios.concurso.proximo"], enCurso));
        }

        ConcursosVacio = Concursos.Count == 0;
    }
}
