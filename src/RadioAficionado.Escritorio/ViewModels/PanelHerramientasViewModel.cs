using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Un tipo de calculo de la lista desplegable.</summary>
/// <param name="Id">Identificador del Dominio (por ejemplo <c>dipolo</c>).</param>
/// <param name="Nombre">Nombre localizado.</param>
public sealed record TipoCalculoVm(string Id, string Nombre);

/// <summary>Un dato de entrada de la calculadora (editable).</summary>
public sealed partial class EntradaCalculoVm : ObservableObject
{
    /// <summary>Crea la entrada.</summary>
    /// <param name="clave">Clave del Dominio.</param>
    /// <param name="etiqueta">Etiqueta localizada.</param>
    /// <param name="valor">Valor inicial.</param>
    public EntradaCalculoVm(string clave, string etiqueta, string valor)
    {
        Clave = clave;
        Etiqueta = etiqueta;
        _valor = valor;
    }

    /// <summary>Clave del Dominio.</summary>
    public string Clave { get; }

    /// <summary>Etiqueta localizada.</summary>
    public string Etiqueta { get; }

    /// <summary>Valor escrito por el usuario.</summary>
    [ObservableProperty]
    private string _valor;
}

/// <summary>Una linea de resultado de calculo (nombre, valor y unidad).</summary>
/// <param name="Nombre">Nombre localizado de la magnitud.</param>
/// <param name="Valor">Valor con su unidad, ya formateado.</param>
public sealed record ResultadoCalculoVm(string Nombre, string Valor);

/// <summary>Una memoria de la radio (fila de la libreta).</summary>
public sealed class MemoriaVm
{
    /// <summary>Identificador en el Servicio.</summary>
    public Guid Id { get; init; }

    /// <summary>Grupo.</summary>
    public string Grupo { get; init; } = string.Empty;

    /// <summary>Nombre.</summary>
    public string Nombre { get; init; } = string.Empty;

    /// <summary>Frecuencia en MHz, formateada.</summary>
    public string Frecuencia { get; init; } = string.Empty;

    /// <summary>Modo.</summary>
    public string Modo { get; init; } = string.Empty;

    /// <summary>Tono (vacio si no usa).</summary>
    public string Tono { get; init; } = string.Empty;

    /// <summary>La frecuencia esta fuera de las bandas de aficionado.</summary>
    public bool FueraDeBandas { get; init; }
}

/// <summary>Un grupo de memorias para el filtro (el valor vacio es "todos").</summary>
/// <param name="Valor">Nombre del grupo (vacio: todos).</param>
/// <param name="Texto">Texto mostrado.</param>
public sealed record GrupoMemoriasVm(string Valor, string Texto);

/// <summary>
/// Panel de Herramientas extra de Escritorio (PRP herramientas-extra): calculadoras de antenas y lineas (motor del Dominio,
/// sin enviar nada) y libreta de memorias de la radio (guardada por el Servicio, accesible por su API local).
/// </summary>
public sealed partial class PanelHerramientasViewModel : PanelServicioBase
{
    private Guid? _memoriaPendienteDeAplicar;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    public PanelHerramientasViewModel(IClienteApiLocal api) : base(api)
    {
        foreach (string id in DespachadorCalculos.Tipos)
        {
            Tipos.Add(new TipoCalculoVm(id, Textos["Her_Calc_" + id]));
        }

        Grupos.Add(new GrupoMemoriasVm(string.Empty, Textos["Her_MemTodos"]));
        GrupoSeleccionado = Grupos[0];
        TipoSeleccionado = Tipos.Count > 0 ? Tipos[0] : null;
    }

    /// <summary>Tipos de calculo disponibles.</summary>
    public ObservableCollection<TipoCalculoVm> Tipos { get; } = new();

    /// <summary>Datos de entrada del calculo elegido.</summary>
    public ObservableCollection<EntradaCalculoVm> Entradas { get; } = new();

    /// <summary>Valores calculados.</summary>
    public ObservableCollection<ResultadoCalculoVm> Resultados { get; } = new();

    /// <summary>Formulas usadas.</summary>
    public ObservableCollection<string> Formulas { get; } = new();

    /// <summary>Hipotesis del calculo.</summary>
    public ObservableCollection<string> Hipotesis { get; } = new();

    /// <summary>Avisos del calculo.</summary>
    public ObservableCollection<string> AvisosCalculo { get; } = new();

    /// <summary>Memorias visibles.</summary>
    public ObservableCollection<MemoriaVm> Memorias { get; } = new();

    /// <summary>Grupos de memorias (el primero es "todos").</summary>
    public ObservableCollection<GrupoMemoriasVm> Grupos { get; } = new();

    /// <summary>Tipo de calculo elegido.</summary>
    [ObservableProperty]
    private TipoCalculoVm? _tipoSeleccionado;

    /// <summary>Mensaje de la calculadora (error de dato o aviso de estimacion).</summary>
    [ObservableProperty]
    private string _mensajeCalculo = string.Empty;

    /// <summary>El ultimo calculo fue valido y hay resultados.</summary>
    [ObservableProperty]
    private bool _hayResultados;

    /// <summary>El ultimo calculo es una estimacion.</summary>
    [ObservableProperty]
    private bool _esEstimacion;

    /// <summary>Grupo elegido en el filtro de memorias.</summary>
    [ObservableProperty]
    private GrupoMemoriasVm? _grupoSeleccionado;

    /// <summary>Texto de busqueda de memorias.</summary>
    [ObservableProperty]
    private string _busqueda = string.Empty;

    /// <summary>No hay ninguna memoria (estado vacio con explicacion).</summary>
    [ObservableProperty]
    private bool _memoriasVacias = true;

    /// <summary>Hay memorias pero la busqueda no devuelve ninguna.</summary>
    [ObservableProperty]
    private bool _memoriasSinCoincidencias;

    /// <summary>Total de memorias visibles, en texto.</summary>
    [ObservableProperty]
    private string _totalTexto = string.Empty;

    /// <summary>Hay borrados que se pueden deshacer.</summary>
    [ObservableProperty]
    private bool _puedeDeshacer;

    /// <summary>Nombre de la memoria nueva.</summary>
    [ObservableProperty]
    private string _nuevaNombre = string.Empty;

    /// <summary>Frecuencia (MHz) de la memoria nueva.</summary>
    [ObservableProperty]
    private string _nuevaFrecuenciaMhz = string.Empty;

    /// <summary>Modo de la memoria nueva.</summary>
    [ObservableProperty]
    private string _nuevoModo = "FM";

    /// <summary>Grupo de la memoria nueva.</summary>
    [ObservableProperty]
    private string _nuevoGrupo = string.Empty;

    partial void OnTipoSeleccionadoChanged(TipoCalculoVm? value) => CargarEjemplo();

    /// <summary>Rellena los datos con el ejemplo del tipo elegido y limpia los resultados.</summary>
    [RelayCommand]
    private void CargarEjemplo()
    {
        Entradas.Clear();
        LimpiarResultados();
        if (TipoSeleccionado is null
            || !DespachadorCalculos.Ejemplos.TryGetValue(TipoSeleccionado.Id, out IReadOnlyDictionary<string, string>? ejemplo))
        {
            return;
        }

        foreach (KeyValuePair<string, string> par in ejemplo)
        {
            string clave = "Her_Campo_" + par.Key;
            string etiqueta = Textos[clave] == clave ? par.Key : Textos[clave];
            Entradas.Add(new EntradaCalculoVm(par.Key, etiqueta, par.Value));
        }
    }

    /// <summary>Calcula con los datos escritos usando el motor del Dominio (todo local).</summary>
    [RelayCommand]
    private void Calcular()
    {
        LimpiarResultados();
        if (TipoSeleccionado is null)
        {
            return;
        }

        Dictionary<string, string> datos = Entradas.ToDictionary(e => e.Clave, e => e.Valor ?? string.Empty, StringComparer.Ordinal);
        RespuestaCalculo respuesta = DespachadorCalculos.Calcular(TipoSeleccionado.Id, datos);
        ResultadoCalculo r = respuesta.Resultado;
        if (!r.Valido)
        {
            MensajeCalculo = Textos.Formatear("Her_ErrCalc", r.CodigoError ?? string.Empty, r.Campo ?? string.Empty);
            return;
        }

        foreach (ValorCalculado v in r.Valores)
        {
            string clave = "Her_Campo_" + v.Clave;
            string nombre = Textos[clave] == clave ? v.Clave : Textos[clave];
            Resultados.Add(new ResultadoCalculoVm(nombre, v.Valor.ToString("0.####", CultureInfo.CurrentCulture) + (string.IsNullOrWhiteSpace(v.Unidad) ? string.Empty : " " + v.Unidad)));
        }

        foreach (string f in r.Formulas)
        {
            Formulas.Add(f);
        }

        foreach (string h in r.Hipotesis)
        {
            Hipotesis.Add(h);
        }

        foreach (string a in r.Avisos)
        {
            AvisosCalculo.Add(a);
        }

        EsEstimacion = r.EsEstimacion;
        HayResultados = Resultados.Count > 0;
    }

    private void LimpiarResultados()
    {
        Resultados.Clear();
        Formulas.Clear();
        Hipotesis.Clear();
        AvisosCalculo.Clear();
        MensajeCalculo = string.Empty;
        HayResultados = false;
        EsEstimacion = false;
    }

    /// <summary>Carga (o recarga) la libreta de memorias con el grupo y la busqueda actuales.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    public async Task CargarAsync(CancellationToken ct)
    {
        IniciarCarga();
        string consulta = "/api/herramientas/memorias?grupo=" + Uri.EscapeDataString(GrupoSeleccionado?.Valor ?? string.Empty)
            + "&q=" + Uri.EscapeDataString(Busqueda ?? string.Empty);
        ResultadoApi r = await Api.ObtenerAsync(consulta, ct);
        if (!r.Exito)
        {
            FallarCarga(TextoDeFallo(r));
            return;
        }

        Memorias.Clear();
        foreach (JsonElement m in JsonLector.Lista(r.Datos, "memorias"))
        {
            Memorias.Add(AMemoriaVm(m));
        }

        ActualizarGrupos(r.Datos);
        PuedeDeshacer = JsonLector.Entero(r.Datos, "deshacer") > 0;
        bool filtrando = !string.IsNullOrWhiteSpace(Busqueda) || !string.IsNullOrEmpty(GrupoSeleccionado?.Valor);
        MemoriasVacias = Memorias.Count == 0 && !filtrando;
        MemoriasSinCoincidencias = Memorias.Count == 0 && filtrando;
        TotalTexto = Textos.Formatear("Her_Total", Memorias.Count);
        TerminarCarga();
    }

    private void ActualizarGrupos(JsonElement datos)
    {
        string actual = GrupoSeleccionado?.Valor ?? string.Empty;
        List<GrupoMemoriasVm> nuevos = new() { new GrupoMemoriasVm(string.Empty, Textos["Her_MemTodos"]) };
        foreach (JsonElement g in JsonLector.Lista(datos, "grupos"))
        {
            string nombre = JsonLector.Texto(g, "grupo");
            if (nombre.Length > 0)
            {
                nuevos.Add(new GrupoMemoriasVm(nombre, nombre + " (" + JsonLector.Entero(g, "cantidad").ToString(CultureInfo.CurrentCulture) + ")"));
            }
        }

        Grupos.Clear();
        foreach (GrupoMemoriasVm g in nuevos)
        {
            Grupos.Add(g);
        }

        GrupoSeleccionado = Grupos.FirstOrDefault(g => g.Valor == actual) ?? Grupos[0];
    }

    private static MemoriaVm AMemoriaVm(JsonElement m)
    {
        double mhz = JsonLector.Entero(m, "frecuenciaHz") / 1_000_000.0;
        long tonoTx = JsonLector.Entero(m, "tonoTxHz10");
        string tipoTono = JsonLector.Texto(m, "tipoTono");
        string tono = tonoTx > 0 ? (tonoTx / 10.0).ToString("0.0", CultureInfo.CurrentCulture) + " Hz" : (tipoTono is "" or "Ninguno" ? string.Empty : tipoTono);
        Guid.TryParse(JsonLector.Texto(m, "id"), out Guid id);
        return new MemoriaVm
        {
            Id = id,
            Grupo = JsonLector.Texto(m, "grupo"),
            Nombre = JsonLector.Texto(m, "nombre"),
            Frecuencia = mhz.ToString("0.000###", CultureInfo.CurrentCulture),
            Modo = JsonLector.Texto(m, "modo"),
            Tono = tono,
            FueraDeBandas = JsonLector.Booleano(m, "fueraDeBandas")
        };
    }

    /// <summary>Guarda una memoria nueva con los datos del formulario.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarMemoriaAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NuevaNombre))
        {
            MensajeEstado = Textos["Her_MemNombreVacio"];
            return;
        }

        if (!double.TryParse((NuevaFrecuenciaMhz ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz) || mhz <= 0)
        {
            MensajeEstado = Textos["Her_MemFrecuenciaInvalida"];
            return;
        }

        object cuerpo = new
        {
            grupo = NuevoGrupo?.Trim() ?? string.Empty,
            nombre = NuevaNombre.Trim(),
            frecuenciaHz = (long)Math.Round(mhz * 1_000_000.0),
            modo = string.IsNullOrWhiteSpace(NuevoModo) ? "FM" : NuevoModo.Trim().ToUpperInvariant(),
            duplex = "Ninguno",
            tipoTono = "Ninguno",
            orden = 0
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/herramientas/memorias", cuerpo, ct);
        if (ResolverAccion(r, Textos["Her_MemCreada"]))
        {
            NuevaNombre = string.Empty;
            NuevaFrecuenciaMhz = string.Empty;
            await CargarAsync(ct);
        }
    }

    /// <summary>Borra una memoria (se puede deshacer).</summary>
    /// <param name="memoria">Memoria a borrar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task BorrarMemoriaAsync(MemoriaVm? memoria, CancellationToken ct)
    {
        if (memoria is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/herramientas/memorias/" + memoria.Id.ToString("D"), null, ct);
        if (ResolverAccion(r, Textos["Her_MemBorrada"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Deshace el ultimo borrado de memorias.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task DeshacerBorradoAsync(CancellationToken ct)
    {
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/herramientas/memorias/deshacer", null, ct);
        if (ResolverAccion(r, Textos["Her_MemDeshecho"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>
    /// Pone la memoria en la radio activa. Si la frecuencia esta fuera de la licencia, el Servicio pide confirmacion y hay que
    /// pulsar el boton una segunda vez sobre la misma memoria.
    /// </summary>
    /// <param name="memoria">Memoria a aplicar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task AplicarMemoriaAsync(MemoriaVm? memoria, CancellationToken ct)
    {
        if (memoria is null)
        {
            return;
        }

        bool confirmar = _memoriaPendienteDeAplicar == memoria.Id;
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post,
            "/api/herramientas/memorias/" + memoria.Id.ToString("D") + "/aplicar?confirmar=" + (confirmar ? "true" : "false"), null, ct);
        if (r.Estado == 409 && r.Codigo == "Mem_Err_FueraDeLicencia")
        {
            _memoriaPendienteDeAplicar = memoria.Id;
            MensajeEstado = Textos["Her_MemConfirmarAplicar"];
            return;
        }

        _memoriaPendienteDeAplicar = null;
        ResolverAccion(r, Textos["Her_MemAplicada"]);
    }
}
