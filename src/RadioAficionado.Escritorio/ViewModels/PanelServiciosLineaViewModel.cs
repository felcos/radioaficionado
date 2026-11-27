using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Estado de una fuente en linea (QRZ, HamQTH, POTA, SOTA, calendario...).</summary>
public sealed class FuenteLineaVm
{
    /// <summary>Nombre de la fuente.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Estado con icono y texto (nunca solo color).</summary>
    public string Estado { get; init; } = string.Empty;

    /// <summary>Uso del dia frente al tope.</summary>
    public string Uso { get; init; } = string.Empty;

    /// <summary>Detalle: ultimo acierto o mensaje de error.</summary>
    public string Detalle { get; init; } = string.Empty;
}

/// <summary>Un par nombre y valor de los datos de un indicativo.</summary>
/// <param name="Nombre">Nombre del dato.</param>
/// <param name="Valor">Valor.</param>
public sealed record ParDatoVm(string Nombre, string Valor);

/// <summary>Un concurso del calendario.</summary>
public sealed class ConcursoVm
{
    /// <summary>Nombre del concurso.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Inicio en UTC, formateado.</summary>
    public string Inicio { get; init; } = string.Empty;

    /// <summary>Fin en UTC, formateado.</summary>
    public string Fin { get; init; } = string.Empty;

    /// <summary>Bandas y modos, en una linea.</summary>
    public string BandasModos { get; init; } = string.Empty;
}

/// <summary>Un aviso de activacion POTA o SOTA.</summary>
public sealed class SpotLineaVm
{
    /// <summary>Indicativo del activador.</summary>
    public string Indicativo { get; init; } = string.Empty;

    /// <summary>Frecuencia en MHz.</summary>
    public string Frecuencia { get; init; } = string.Empty;

    /// <summary>Modo.</summary>
    public string Modo { get; init; } = string.Empty;

    /// <summary>Programa (POTA o SOTA).</summary>
    public string Origen { get; init; } = string.Empty;

    /// <summary>Referencia del parque o cumbre y su nombre.</summary>
    public string Referencia { get; init; } = string.Empty;

    /// <summary>Distancia a la estacion (vacia si no hay localizador).</summary>
    public string Distancia { get; init; } = string.Empty;

    /// <summary>Necesidades que aporta, con icono.</summary>
    public string Necesidades { get; init; } = string.Empty;
}

/// <summary>
/// Panel de Servicios en linea de Escritorio (PRP servicios-en-linea): estado y topes de cada fuente, consulta de indicativos
/// (QRZ/HamQTH con el respaldo del Servicio), calendario de concursos y avisos POTA/SOTA. El Servicio es quien habla con
/// Internet; el panel solo pide y muestra.
/// </summary>
public sealed partial class PanelServiciosLineaViewModel : PanelServicioBase
{
    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelServiciosLineaViewModel(IClienteApiLocal api) : base(api)
    {
    }

    /// <inheritdoc />
    protected override Func<CancellationToken, Task>? AccionRefresco => CargarAsync;

    /// <summary>Estado de las fuentes.</summary>
    public ObservableCollection<FuenteLineaVm> Fuentes { get; } = new();

    /// <summary>Datos del indicativo consultado.</summary>
    public ObservableCollection<ParDatoVm> DatosIndicativo { get; } = new();

    /// <summary>Concursos de los proximos dias.</summary>
    public ObservableCollection<ConcursoVm> Concursos { get; } = new();

    /// <summary>Avisos de activaciones.</summary>
    public ObservableCollection<SpotLineaVm> Spots { get; } = new();

    /// <summary>Modo sin conexion activo en el Servicio.</summary>
    [ObservableProperty]
    private bool _modoSinConexion;

    /// <summary>Indicativo a consultar.</summary>
    [ObservableProperty]
    private string _indicativo = string.Empty;

    /// <summary>Ignorar la copia guardada al consultar.</summary>
    [ObservableProperty]
    private bool _ignorarCache;

    /// <summary>Mensaje de la consulta (fuente usada, sin datos o error).</summary>
    [ObservableProperty]
    private string _mensajeConsulta = string.Empty;

    /// <summary>Dias del calendario a mostrar.</summary>
    [ObservableProperty]
    private int _dias = 60;

    /// <summary>Mostrar solo los avisos que aportan algo nuevo.</summary>
    [ObservableProperty]
    private bool _soloNuevos;

    /// <summary>Hay datos de indicativo que mostrar.</summary>
    public bool HayDatosIndicativo => DatosIndicativo.Count > 0;

    /// <summary>No hay fuentes (estado vacio).</summary>
    public bool FuentesVacias => EstaCargado && !HayError && Fuentes.Count == 0;

    /// <summary>No hay concursos (estado vacio).</summary>
    public bool CalendarioVacio => EstaCargado && !HayError && Concursos.Count == 0;

    /// <summary>No hay avisos de activaciones (estado vacio).</summary>
    public bool SpotsVacios => EstaCargado && !HayError && Spots.Count == 0;

    private void NotificarVacios()
    {
        OnPropertyChanged(nameof(FuentesVacias));
        OnPropertyChanged(nameof(CalendarioVacio));
        OnPropertyChanged(nameof(SpotsVacios));
    }

    /// <summary>Carga el estado de las fuentes, el calendario y los avisos.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        ResultadoApi estado = await Api.ObtenerAsync("/api/servicios-linea/estado", ct);
        if (!estado.Exito)
        {
            FallarCarga(TextoDeFallo(estado));
            NotificarVacios();
            return;
        }

        ModoSinConexion = JsonLector.Booleano(estado.Datos, "modoSinConexion");
        Fuentes.Clear();
        foreach (JsonElement f in JsonLector.Lista(estado.Datos, "fuentes"))
        {
            Fuentes.Add(AFuenteVm(f));
        }

        await CargarCalendarioAsync(ct);
        await CargarSpotsAsync(ct);
        TerminarCarga();
        NotificarVacios();
    }

    private FuenteLineaVm AFuenteVm(JsonElement f)
    {
        bool activa = JsonLector.Booleano(f, "activa");
        bool pausada = JsonLector.Booleano(f, "pausada");
        bool requiereCuenta = JsonLector.Booleano(f, "requiereCuenta");
        bool tieneCredenciales = JsonLector.Booleano(f, "tieneCredenciales");
        string error = JsonLector.Texto(f, "mensajeError");
        string estado;
        if (!activa)
        {
            estado = Textos["Lin_Inactiva"];
        }
        else if (requiereCuenta && !tieneCredenciales)
        {
            estado = Textos["Lin_SinCuenta"];
        }
        else if (pausada)
        {
            estado = Textos["Lin_Pausada"];
        }
        else if (error.Length > 0)
        {
            estado = Textos["Lin_ConError"];
        }
        else
        {
            estado = Textos["Lin_Activa"];
        }

        long tope = JsonLector.Entero(f, "topeDiario");
        string uso = Textos.Formatear("Lin_Uso", JsonLector.Entero(f, "peticionesHoy"), tope > 0 ? tope.ToString(CultureInfo.CurrentCulture) : "∞");
        string exito = FormatearFecha(JsonLector.Texto(f, "ultimoExito"));
        string detalle = error.Length > 0 ? error : (exito.Length > 0 ? Textos.Formatear("Lin_UltimoExito", exito) : string.Empty);
        return new FuenteLineaVm { Nombre = JsonLector.Texto(f, "nombre"), Estado = estado, Uso = uso, Detalle = detalle };
    }

    private static string FormatearFecha(string iso)
    {
        return DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f)
            ? f.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
            : string.Empty;
    }

    private static string FormatearUtc(string iso)
    {
        return DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f)
            ? f.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : iso;
    }

    private async Task CargarCalendarioAsync(CancellationToken ct)
    {
        int dias = Math.Clamp(Dias, 1, 365);
        ResultadoApi r = await Api.ObtenerAsync("/api/servicios-linea/calendario?dias=" + dias.ToString(CultureInfo.InvariantCulture), ct);
        Concursos.Clear();
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        foreach (JsonElement c in JsonLector.Lista(r.Datos, "concursos"))
        {
            string bandas = JsonLector.Texto(c, "bandas");
            string modos = JsonLector.Texto(c, "modos");
            Concursos.Add(new ConcursoVm
            {
                Nombre = JsonLector.Texto(c, "nombre"),
                Inicio = FormatearUtc(JsonLector.Texto(c, "inicioUtc")),
                Fin = FormatearUtc(JsonLector.Texto(c, "finUtc")),
                BandasModos = string.Join(" · ", new[] { bandas, modos }.Where(s => s.Length > 0))
            });
        }
    }

    private async Task CargarSpotsAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.ObtenerAsync("/api/servicios-linea/spots?soloNuevos=" + (SoloNuevos ? "true" : "false"), ct);
        Spots.Clear();
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        foreach (JsonElement s in JsonLector.Lista(r.Datos, "spots"))
        {
            string referencia = JsonLector.Texto(s, "referencia");
            string nombre = JsonLector.Texto(s, "nombre");
            double km = JsonLector.Decimal(s, "distanciaKm");
            Spots.Add(new SpotLineaVm
            {
                Indicativo = JsonLector.Texto(s, "indicativo"),
                Frecuencia = (JsonLector.Entero(s, "frecuenciaHz") / 1_000_000.0).ToString("0.000", CultureInfo.CurrentCulture) + " MHz",
                Modo = JsonLector.Texto(s, "modo"),
                Origen = JsonLector.Texto(s, "origenes"),
                Referencia = nombre.Length > 0 ? referencia + " · " + nombre : referencia,
                Distancia = km > 0 ? Textos.Formatear("Lin_Km", Math.Round(km).ToString("0", CultureInfo.CurrentCulture)) : string.Empty,
                Necesidades = JsonLector.Texto(s, "necesidades")
            });
        }
    }

    /// <summary>Consulta un indicativo (copia guardada y cadena de servicios del Servicio).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ConsultarAsync(CancellationToken ct)
    {
        DatosIndicativo.Clear();
        OnPropertyChanged(nameof(HayDatosIndicativo));
        string llamada = (Indicativo ?? string.Empty).Trim().ToUpperInvariant();
        if (llamada.Length == 0)
        {
            MensajeConsulta = Textos["Lin_IndicativoVacio"];
            return;
        }

        ResultadoApi r = await Api.ObtenerAsync(
            "/api/servicios-linea/indicativo/" + Uri.EscapeDataString(llamada) + "?ignorarCache=" + (IgnorarCache ? "true" : "false"), ct);
        if (r.SinServicio)
        {
            MensajeConsulta = Textos["Pan_SinServicio"];
            return;
        }

        JsonElement datos = JsonLector.Hijo(r.Datos, "datos");
        if (!r.Exito || datos.ValueKind != JsonValueKind.Object)
        {
            MensajeConsulta = Textos["Lin_SinDatos"];
            return;
        }

        foreach (KeyValuePair<string, string> par in JsonLector.Aplanar(datos))
        {
            DatosIndicativo.Add(new ParDatoVm(par.Key, par.Value));
        }

        string fuente = JsonLector.Texto(r.Datos, "fuente");
        string texto = fuente.Length > 0 ? Textos.Formatear("Lin_Fuente", fuente) : string.Empty;
        MensajeConsulta = JsonLector.Booleano(r.Datos, "deCache") ? (texto + " · " + Textos["Lin_DeCache"]).Trim(' ', '·') : texto;
        OnPropertyChanged(nameof(HayDatosIndicativo));
    }

    /// <summary>Vuelve a pedir el calendario con los dias elegidos.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task RecargarCalendarioAsync(CancellationToken ct)
    {
        await CargarCalendarioAsync(ct);
        NotificarVacios();
    }

    /// <summary>Pide al Servicio que actualice el calendario desde Internet.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ActualizarCalendarioAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/servicios-linea/calendario/actualizar?forzar=true", null, ct);
        if (ResolverAccion(r, Textos["Lin_Actualizado"]))
        {
            await CargarCalendarioAsync(ct);
            NotificarVacios();
        }
    }

    /// <summary>Vuelve a pedir los avisos con el filtro actual.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task RecargarSpotsAsync(CancellationToken ct)
    {
        await CargarSpotsAsync(ct);
        NotificarVacios();
    }

    /// <summary>Pide al Servicio que actualice POTA y SOTA desde Internet.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ActualizarSpotsAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/servicios-linea/spots/actualizar", null, ct);
        if (ResolverAccion(r, Textos["Lin_Actualizado"]))
        {
            await CargarSpotsAsync(ct);
            NotificarVacios();
        }
    }
}
