using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioAficionado.Escritorio.ServicioLocal;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>Una memoria de la radio en la tabla de edicion (con todos sus campos para poder editarla).</summary>
public sealed class MemoriaFilaVm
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

    /// <summary>Duplex y separacion en texto (vacio si es simplex).</summary>
    public string Duplex { get; init; } = string.Empty;

    /// <summary>Tono en texto (vacio si no usa).</summary>
    public string Tono { get; init; } = string.Empty;

    /// <summary>Potencia en vatios (vacia si no se indico).</summary>
    public string Potencia { get; init; } = string.Empty;

    /// <summary>Notas.</summary>
    public string Notas { get; init; } = string.Empty;

    /// <summary>La frecuencia esta fuera de las bandas de aficionado.</summary>
    public bool FueraDeBandas { get; init; }

    /// <summary>Posicion en la lista (para subir y bajar).</summary>
    public int Posicion { get; init; }

    /// <summary>Se puede subir una posicion.</summary>
    public bool PuedeSubir { get; init; }

    /// <summary>Se puede bajar una posicion.</summary>
    public bool PuedeBajar { get; init; }

    /// <summary>Valores originales para cargar el editor.</summary>
    public JsonElement Origen { get; init; }
}

/// <summary>
/// Panel de Memorias de Escritorio (PRP herramientas-extra): libreta de memorias de la radio con alta y edicion completa,
/// orden manual y por criterio, e importacion y exportacion en formato CHIRP CSV o propio. Consume
/// <c>/api/herramientas/memorias</c>; el Servicio guarda los datos. Importar y exportar usan una ruta de fichero escrita (o
/// elegida con el selector); exportar no sobrescribe un fichero existente sin una segunda pulsacion.
/// </summary>
public sealed partial class PanelMemoriasViewModel : PanelServicioBase
{
    private static readonly string[] _duplex = { "Ninguno", "Mas", "Menos", "Split" };
    private static readonly string[] _tonos = { "Ninguno", "Tono", "TSQL", "DTCS", "Cruzado" };
    private static readonly string[] _formatosImportar = { "auto", "chirp", "propio" };
    private static readonly string[] _formatosExportar = { "chirp", "propio" };
    private static readonly string[] _politicas = { "omitir", "fusionar", "todo" };

    private readonly IAccesoFicheros _ficheros;
    private readonly ConfirmacionDoble _confirmacion = new();
    private Guid? _editandoId;

    /// <summary>Crea el panel.</summary>
    /// <param name="api">Cliente de la API local del Servicio.</param>
    /// <param name="ficheros">Acceso a ficheros (opcional, para pruebas).</param>
    public PanelMemoriasViewModel(IClienteApiLocal api, IAccesoFicheros? ficheros = null) : base(api)
    {
        _ficheros = ficheros ?? new AccesoFicheros();
        Grupos.Add(new GrupoMemoriasVm(string.Empty, Textos["Her_MemTodos"]));
        GrupoSeleccionado = Grupos[0];
        foreach (string d in _duplex)
        {
            Duplexes.Add(new OpcionPanelVm(d, Textos["Mem_Duplex_" + d]));
        }

        foreach (string t in _tonos)
        {
            Tonos.Add(new OpcionPanelVm(t, Textos["Mem_Tono_" + t]));
        }

        foreach (string f in _formatosImportar)
        {
            FormatosImportar.Add(new OpcionPanelVm(f, Textos["Mem_Formato_" + f]));
        }

        foreach (string f in _formatosExportar)
        {
            FormatosExportar.Add(new OpcionPanelVm(f, Textos["Mem_Formato_" + f]));
        }

        foreach (string p in _politicas)
        {
            Politicas.Add(new OpcionPanelVm(p, Textos["Mem_Politica_" + p]));
        }

        DuplexElegido = Duplexes[0];
        TonoElegido = Tonos[0];
        FormatoImportarElegido = FormatosImportar[0];
        FormatoExportarElegido = FormatosExportar[0];
        PoliticaElegida = Politicas[0];
    }

    /// <summary>Memorias visibles.</summary>
    public ObservableCollection<MemoriaFilaVm> Memorias { get; } = new();

    /// <summary>Grupos de memorias (el primero es "todos").</summary>
    public ObservableCollection<GrupoMemoriasVm> Grupos { get; } = new();

    /// <summary>Modos de duplex.</summary>
    public ObservableCollection<OpcionPanelVm> Duplexes { get; } = new();

    /// <summary>Tipos de tono.</summary>
    public ObservableCollection<OpcionPanelVm> Tonos { get; } = new();

    /// <summary>Formatos de importacion.</summary>
    public ObservableCollection<OpcionPanelVm> FormatosImportar { get; } = new();

    /// <summary>Formatos de exportacion.</summary>
    public ObservableCollection<OpcionPanelVm> FormatosExportar { get; } = new();

    /// <summary>Politicas con memorias duplicadas.</summary>
    public ObservableCollection<OpcionPanelVm> Politicas { get; } = new();

    /// <summary>Grupo elegido en el filtro.</summary>
    [ObservableProperty]
    private GrupoMemoriasVm? _grupoSeleccionado;

    /// <summary>Busqueda de memorias.</summary>
    [ObservableProperty]
    private string _busqueda = string.Empty;

    /// <summary>No hay ninguna memoria (estado vacio con explicacion).</summary>
    [ObservableProperty]
    private bool _memoriasVacias = true;

    /// <summary>Hay memorias pero el filtro no devuelve ninguna.</summary>
    [ObservableProperty]
    private bool _memoriasSinCoincidencias;

    /// <summary>Total visible, en texto.</summary>
    [ObservableProperty]
    private string _totalTexto = string.Empty;

    /// <summary>Hay borrados que se pueden deshacer.</summary>
    [ObservableProperty]
    private bool _puedeDeshacer;

    /// <summary>Nombre del editor.</summary>
    [ObservableProperty]
    private string _edNombre = string.Empty;

    /// <summary>Frecuencia (MHz) del editor.</summary>
    [ObservableProperty]
    private string _edFrecuenciaMhz = string.Empty;

    /// <summary>Modo del editor.</summary>
    [ObservableProperty]
    private string _edModo = "FM";

    /// <summary>Grupo del editor.</summary>
    [ObservableProperty]
    private string _edGrupo = string.Empty;

    /// <summary>Separacion (MHz) del editor.</summary>
    [ObservableProperty]
    private string _edSeparacionMhz = string.Empty;

    /// <summary>Duplex del editor.</summary>
    [ObservableProperty]
    private OpcionPanelVm _duplexElegido = new(string.Empty, string.Empty);

    /// <summary>Tipo de tono del editor.</summary>
    [ObservableProperty]
    private OpcionPanelVm _tonoElegido = new(string.Empty, string.Empty);

    /// <summary>Tono de transmision (Hz) del editor.</summary>
    [ObservableProperty]
    private string _edTonoTxHz = string.Empty;

    /// <summary>Tono de recepcion (Hz) del editor.</summary>
    [ObservableProperty]
    private string _edTonoRxHz = string.Empty;

    /// <summary>Codigo DTCS del editor.</summary>
    [ObservableProperty]
    private string _edDtcs = string.Empty;

    /// <summary>Potencia (W) del editor.</summary>
    [ObservableProperty]
    private string _edPotencia = string.Empty;

    /// <summary>Notas del editor.</summary>
    [ObservableProperty]
    private string _edNotas = string.Empty;

    /// <summary>Ruta del fichero a importar.</summary>
    [ObservableProperty]
    private string _rutaImportar = string.Empty;

    /// <summary>Formato de importacion elegido.</summary>
    [ObservableProperty]
    private OpcionPanelVm _formatoImportarElegido = new(string.Empty, string.Empty);

    /// <summary>Politica de duplicados elegida.</summary>
    [ObservableProperty]
    private OpcionPanelVm _politicaElegida = new(string.Empty, string.Empty);

    /// <summary>Grupo de destino de lo importado (vacio: el del fichero).</summary>
    [ObservableProperty]
    private string _grupoImportar = string.Empty;

    /// <summary>Resumen de la vista previa o de la importacion.</summary>
    [ObservableProperty]
    private string _textoImportacion = string.Empty;

    /// <summary>Ruta del fichero a exportar.</summary>
    [ObservableProperty]
    private string _rutaExportar = string.Empty;

    /// <summary>Formato de exportacion elegido.</summary>
    [ObservableProperty]
    private OpcionPanelVm _formatoExportarElegido = new(string.Empty, string.Empty);

    /// <summary>Resumen de la exportacion, con los avisos de campos que el formato no guarda.</summary>
    [ObservableProperty]
    private string _textoExportacion = string.Empty;

    /// <summary>Se esta editando una memoria existente (no creando una nueva).</summary>
    public bool Editando => _editandoId is not null;

    /// <summary>Titulo del editor segun se cree o se edite.</summary>
    public string TituloEditor => Editando ? Textos["Mem_EditarTitulo"] : Textos["Mem_NuevaTitulo"];

    /// <summary>El grupo del filtro es un grupo concreto (no "todos").</summary>
    public bool HayGrupoElegido => !string.IsNullOrEmpty(GrupoSeleccionado?.Valor);

    partial void OnGrupoSeleccionadoChanged(GrupoMemoriasVm? value) => OnPropertyChanged(nameof(HayGrupoElegido));

    partial void OnRutaExportarChanged(string value) => _confirmacion.Reiniciar();

    partial void OnFormatoExportarElegidoChanged(OpcionPanelVm value) => _confirmacion.Reiniciar();

    /// <summary>Carga (o recarga) las memorias con el grupo y la busqueda actuales.</summary>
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

        IReadOnlyList<JsonElement> lista = JsonLector.Lista(r.Datos, "memorias");
        Memorias.Clear();
        for (int i = 0; i < lista.Count; i++)
        {
            Memorias.Add(AFila(lista[i], i, lista.Count));
        }

        ActualizarGrupos(r.Datos);
        PuedeDeshacer = JsonLector.Entero(r.Datos, "deshacer") > 0;
        bool filtrando = !string.IsNullOrWhiteSpace(Busqueda) || HayGrupoElegido;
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

    private MemoriaFilaVm AFila(JsonElement m, int posicion, int total)
    {
        double mhz = JsonLector.Entero(m, "frecuenciaHz") / 1_000_000.0;
        string duplex = JsonLector.Texto(m, "duplex");
        long separacion = JsonLector.Entero(m, "separacionHz");
        long tonoTx = JsonLector.Entero(m, "tonoTxHz10");
        string tipoTono = JsonLector.Texto(m, "tipoTono");
        string tono = tonoTx > 0 ? (tonoTx / 10.0).ToString("0.0", CultureInfo.CurrentCulture) + " Hz" : (tipoTono is "" or "Ninguno" ? string.Empty : tipoTono);
        Guid.TryParse(JsonLector.Texto(m, "id"), out Guid id);
        return new MemoriaFilaVm
        {
            Id = id,
            Grupo = JsonLector.Texto(m, "grupo"),
            Nombre = JsonLector.Texto(m, "nombre"),
            Frecuencia = mhz.ToString("0.000###", CultureInfo.CurrentCulture),
            Modo = JsonLector.Texto(m, "modo"),
            Duplex = duplex is "" or "Ninguno" ? string.Empty : Textos["Mem_Duplex_" + duplex] + (separacion > 0 ? " " + (separacion / 1_000_000.0).ToString("0.###", CultureInfo.CurrentCulture) : string.Empty),
            Tono = tono,
            Potencia = JsonLector.Propiedad(m, "potenciaVatios", out JsonElement p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble().ToString("0.##", CultureInfo.CurrentCulture) : string.Empty,
            Notas = JsonLector.Texto(m, "notas"),
            FueraDeBandas = JsonLector.Booleano(m, "fueraDeBandas"),
            Posicion = posicion,
            PuedeSubir = posicion > 0,
            PuedeBajar = posicion < total - 1,
            Origen = m.Clone()
        };
    }

    /// <summary>Vacia el editor para crear una memoria nueva.</summary>
    [RelayCommand]
    private void NuevaMemoria()
    {
        _editandoId = null;
        EdNombre = string.Empty;
        EdFrecuenciaMhz = string.Empty;
        EdModo = "FM";
        EdGrupo = GrupoSeleccionado?.Valor ?? string.Empty;
        EdSeparacionMhz = string.Empty;
        DuplexElegido = Duplexes[0];
        TonoElegido = Tonos[0];
        EdTonoTxHz = string.Empty;
        EdTonoRxHz = string.Empty;
        EdDtcs = string.Empty;
        EdPotencia = string.Empty;
        EdNotas = string.Empty;
        OnPropertyChanged(nameof(Editando));
        OnPropertyChanged(nameof(TituloEditor));
    }

    /// <summary>Carga una memoria en el editor para modificarla.</summary>
    /// <param name="fila">Memoria a editar.</param>
    [RelayCommand]
    private void EditarMemoria(MemoriaFilaVm? fila)
    {
        if (fila is null)
        {
            return;
        }

        JsonElement m = fila.Origen;
        _editandoId = fila.Id;
        EdNombre = fila.Nombre;
        EdFrecuenciaMhz = (JsonLector.Entero(m, "frecuenciaHz") / 1_000_000.0).ToString("0.000###", CultureInfo.InvariantCulture);
        EdModo = fila.Modo;
        EdGrupo = fila.Grupo;
        long separacion = JsonLector.Entero(m, "separacionHz");
        EdSeparacionMhz = separacion > 0 ? (separacion / 1_000_000.0).ToString("0.###", CultureInfo.InvariantCulture) : string.Empty;
        DuplexElegido = Duplexes.FirstOrDefault(d => d.Valor == JsonLector.Texto(m, "duplex")) ?? Duplexes[0];
        TonoElegido = Tonos.FirstOrDefault(t => t.Valor == JsonLector.Texto(m, "tipoTono")) ?? Tonos[0];
        long tx = JsonLector.Entero(m, "tonoTxHz10");
        long rx = JsonLector.Entero(m, "tonoRxHz10");
        long dtcs = JsonLector.Entero(m, "codigoDtcs");
        EdTonoTxHz = tx > 0 ? (tx / 10.0).ToString("0.0", CultureInfo.InvariantCulture) : string.Empty;
        EdTonoRxHz = rx > 0 ? (rx / 10.0).ToString("0.0", CultureInfo.InvariantCulture) : string.Empty;
        EdDtcs = dtcs > 0 ? dtcs.ToString(CultureInfo.InvariantCulture) : string.Empty;
        EdPotencia = fila.Potencia.Length > 0 ? JsonLector.Decimal(m, "potenciaVatios").ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;
        EdNotas = fila.Notas;
        OnPropertyChanged(nameof(Editando));
        OnPropertyChanged(nameof(TituloEditor));
    }

    private bool TryConstruirCuerpo(out object? cuerpo)
    {
        cuerpo = null;
        if (string.IsNullOrWhiteSpace(EdNombre))
        {
            MensajeEstado = Textos["Her_MemNombreVacio"];
            return false;
        }

        if (!EntradaNumerica.TryDecimal(EdFrecuenciaMhz, out double mhz) || mhz <= 0)
        {
            MensajeEstado = Textos["Her_MemFrecuenciaInvalida"];
            return false;
        }

        long? separacion = null;
        if (!string.IsNullOrWhiteSpace(EdSeparacionMhz))
        {
            if (!EntradaNumerica.TryDecimal(EdSeparacionMhz, out double s) || s < 0)
            {
                MensajeEstado = Textos["Mem_SeparacionInvalida"];
                return false;
            }

            separacion = (long)Math.Round(s * 1_000_000.0);
        }

        if (DuplexElegido.Valor is "Mas" or "Menos" or "Split" && separacion is null)
        {
            MensajeEstado = Textos["Mem_FaltaSeparacion"];
            return false;
        }

        int? tx = null;
        int? rx = null;
        if (!TryTono(EdTonoTxHz, out tx) || !TryTono(EdTonoRxHz, out rx))
        {
            MensajeEstado = Textos["Mem_TonoInvalido"];
            return false;
        }

        int? dtcs = null;
        if (!string.IsNullOrWhiteSpace(EdDtcs))
        {
            if (!EntradaNumerica.TryEntero(EdDtcs, out int d) || d is < 0 or > 777)
            {
                MensajeEstado = Textos["Mem_DtcsInvalido"];
                return false;
            }

            dtcs = d;
        }

        double? potencia = null;
        if (!string.IsNullOrWhiteSpace(EdPotencia))
        {
            if (!EntradaNumerica.TryDecimal(EdPotencia, out double w) || w < 0)
            {
                MensajeEstado = Textos["Mem_PotenciaInvalida"];
                return false;
            }

            potencia = w;
        }

        cuerpo = new
        {
            grupo = EdGrupo?.Trim() ?? string.Empty,
            nombre = EdNombre.Trim(),
            frecuenciaHz = (long)Math.Round(mhz * 1_000_000.0),
            duplex = DuplexElegido.Valor,
            separacionHz = separacion,
            modo = string.IsNullOrWhiteSpace(EdModo) ? "FM" : EdModo.Trim().ToUpperInvariant(),
            tipoTono = TonoElegido.Valor,
            tonoRxHz10 = rx,
            tonoTxHz10 = tx,
            codigoDtcs = dtcs,
            potenciaVatios = potencia,
            orden = 0,
            notas = string.IsNullOrWhiteSpace(EdNotas) ? null : EdNotas.Trim()
        };
        return true;
    }

    private static bool TryTono(string? texto, out int? decimas)
    {
        decimas = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        if (!EntradaNumerica.TryDecimal(texto, out double hz) || hz < 50 || hz > 300)
        {
            return false;
        }

        decimas = (int)Math.Round(hz * 10.0);
        return true;
    }

    /// <summary>Guarda el editor: crea la memoria o modifica la que se esta editando.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task GuardarMemoriaAsync(CancellationToken ct)
    {
        if (!TryConstruirCuerpo(out object? cuerpo))
        {
            return;
        }

        ResultadoApi r = _editandoId is Guid id
            ? await Api.EnviarAsync(HttpMethod.Put, "/api/herramientas/memorias/" + id.ToString("D"), cuerpo, ct)
            : await Api.EnviarAsync(HttpMethod.Post, "/api/herramientas/memorias", cuerpo, ct);
        if (ResolverAccion(r, _editandoId is null ? Textos["Her_MemCreada"] : Textos["Mem_Modificada"]))
        {
            NuevaMemoria();
            await CargarAsync(ct);
        }
    }

    /// <summary>Borra una memoria (se puede deshacer).</summary>
    /// <param name="fila">Memoria a borrar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task BorrarMemoriaAsync(MemoriaFilaVm? fila, CancellationToken ct)
    {
        if (fila is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Delete, "/api/herramientas/memorias/" + fila.Id.ToString("D"), null, ct);
        if (ResolverAccion(r, Textos["Her_MemBorrada"]))
        {
            if (_editandoId == fila.Id)
            {
                NuevaMemoria();
            }

            await CargarAsync(ct);
        }
    }

    /// <summary>Deshace el ultimo borrado.</summary>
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

    /// <summary>Sube una posicion una memoria dentro de su grupo.</summary>
    /// <param name="fila">Memoria.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task SubirAsync(MemoriaFilaVm? fila, CancellationToken ct) => MoverAsync(fila, -1, ct);

    /// <summary>Baja una posicion una memoria dentro de su grupo.</summary>
    /// <param name="fila">Memoria.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private Task BajarAsync(MemoriaFilaVm? fila, CancellationToken ct) => MoverAsync(fila, 1, ct);

    private async Task MoverAsync(MemoriaFilaVm? fila, int desplazamiento, CancellationToken ct)
    {
        if (fila is null)
        {
            return;
        }

        int destino = fila.Posicion + desplazamiento;
        if (destino < 0 || destino >= Memorias.Count)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/herramientas/memorias/" + fila.Id.ToString("D") + "/mover?posicion=" + destino.ToString(CultureInfo.InvariantCulture), null, ct);
        if (ResolverAccion(r, Textos["Mem_Movida"]))
        {
            await CargarAsync(ct);
        }
    }

    /// <summary>Ordena el grupo elegido por nombre o por frecuencia.</summary>
    /// <param name="criterio"><c>nombre</c> o <c>frecuencia</c>.</param>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task OrdenarGrupoAsync(string? criterio, CancellationToken ct)
    {
        if (!HayGrupoElegido)
        {
            MensajeEstado = Textos["Mem_ElijaGrupo"];
            return;
        }

        if (criterio is not ("nombre" or "frecuencia"))
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post,
            "/api/herramientas/memorias/ordenar?grupo=" + Uri.EscapeDataString(GrupoSeleccionado!.Valor) + "&criterio=" + criterio, null, ct);
        if (ResolverAccion(r, Textos["Mem_Ordenadas"]))
        {
            await CargarAsync(ct);
        }
    }

    private async Task<string?> LeerFicheroAsync(CancellationToken ct)
    {
        string ruta = (RutaImportar ?? string.Empty).Trim().Trim('"');
        if (ruta.Length == 0)
        {
            MensajeEstado = Textos["Mem_RutaVacia"];
            return null;
        }

        try
        {
            string texto = await _ficheros.LeerTextoAsync(ruta, ct);
            if (string.IsNullOrWhiteSpace(texto))
            {
                MensajeEstado = Textos["Err_Mem_Err_FicheroVacio"];
                return null;
            }

            return texto;
        }
        catch (InvalidDataException)
        {
            MensajeEstado = Textos["Err_Mem_Err_FicheroGrande"];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MensajeEstado = Textos.Formatear("Mem_NoSeLee", ruta);
        }

        return null;
    }

    private static string ResumenFilas(JsonElement r)
    {
        IReadOnlyList<JsonElement> rechazadas = JsonLector.Lista(r, "rechazadas");
        return string.Join(", ", rechazadas.Take(5).Select(x => "L" + JsonLector.Entero(x, "linea") + " " + JsonLector.Texto(x, "codigo")));
    }

    /// <summary>Lee el fichero y muestra que se importaria (sin guardar nada).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task PrevisualizarAsync(CancellationToken ct)
    {
        string? texto = await LeerFicheroAsync(ct);
        if (texto is null)
        {
            return;
        }

        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/herramientas/memorias/previsualizar", new { contenido = texto, formato = FormatoImportarElegido.Valor }, ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            TextoImportacion = string.Empty;
            return;
        }

        IReadOnlyList<JsonElement> rechazadas = JsonLector.Lista(r.Datos, "rechazadas");
        string resumen = Textos.Formatear("Mem_Previa", JsonLector.Texto(r.Datos, "formato"), JsonLector.Entero(r.Datos, "validas"), rechazadas.Count, JsonLector.Entero(r.Datos, "duplicadas"));
        if (JsonLector.Entero(r.Datos, "fueraDeBandas") > 0)
        {
            resumen += " " + Textos.Formatear("Mem_PreviaFuera", JsonLector.Entero(r.Datos, "fueraDeBandas"));
        }

        if (rechazadas.Count > 0)
        {
            resumen += " " + Textos.Formatear("Mem_Rechazadas", ResumenFilas(r.Datos));
        }

        TextoImportacion = resumen;
        MensajeEstado = Textos["Mem_PreviaLista"];
    }

    /// <summary>Importa el fichero con la politica de duplicados elegida.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ImportarAsync(CancellationToken ct)
    {
        string? texto = await LeerFicheroAsync(ct);
        if (texto is null)
        {
            return;
        }

        object cuerpo = new
        {
            contenido = texto,
            formato = FormatoImportarElegido.Valor,
            grupo = string.IsNullOrWhiteSpace(GrupoImportar) ? null : GrupoImportar.Trim(),
            politica = PoliticaElegida.Valor
        };
        ResultadoApi r = await Api.EnviarAsync(HttpMethod.Post, "/api/herramientas/memorias/importar", cuerpo, ct);
        if (!r.Exito)
        {
            MensajeEstado = TextoDeFallo(r);
            return;
        }

        IReadOnlyList<JsonElement> rechazadas = JsonLector.Lista(r.Datos, "rechazadas");
        string resumen = Textos.Formatear("Mem_Importadas", JsonLector.Entero(r.Datos, "importadas"), JsonLector.Entero(r.Datos, "fusionadas"), JsonLector.Entero(r.Datos, "omitidas"), rechazadas.Count);
        if (rechazadas.Count > 0)
        {
            resumen += " " + Textos.Formatear("Mem_Rechazadas", ResumenFilas(r.Datos));
        }

        TextoImportacion = resumen;
        MensajeEstado = Textos["Mem_ImportacionHecha"];
        await CargarAsync(ct);
    }

    /// <summary>Exporta las memorias (todas o las del grupo elegido) a un fichero CSV. Si el fichero existe, pide pulsar otra vez.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    [RelayCommand]
    private async Task ExportarAsync(CancellationToken ct)
    {
        string ruta = (RutaExportar ?? string.Empty).Trim().Trim('"');
        if (ruta.Length == 0)
        {
            MensajeEstado = Textos["Mem_RutaVacia"];
            return;
        }

        bool existe;
        try
        {
            existe = _ficheros.Existe(ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MensajeEstado = Textos.Formatear("Mem_NoSeEscribe", ruta);
            return;
        }

        if (existe && !_confirmacion.Confirmada("exportar:" + ruta))
        {
            MensajeEstado = Textos.Formatear("Mem_ConfirmarSobrescribir", ruta);
            return;
        }

        _confirmacion.Reiniciar();
        string consulta = "formato=" + Uri.EscapeDataString(FormatoExportarElegido.Valor) + "&grupo=" + Uri.EscapeDataString(GrupoSeleccionado?.Valor ?? string.Empty);
        ResultadoApi avisos = await Api.ObtenerAsync("/api/herramientas/memorias/exportar/avisos?" + consulta, ct);
        ResultadoTexto csv = await Api.ObtenerTextoAsync("/api/herramientas/memorias/exportar?" + consulta, ct);
        if (!csv.Exito)
        {
            MensajeEstado = csv.SinServicio ? Textos["Pan_SinServicio"] : Textos.Formatear("Pan_Error", csv.Estado.ToString(CultureInfo.InvariantCulture));
            return;
        }

        try
        {
            await _ficheros.EscribirTextoAsync(ruta, csv.Texto, true, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MensajeEstado = Textos.Formatear("Mem_NoSeEscribe", ruta);
            return;
        }

        string aviso = avisos.Exito
            ? string.Join(", ", JsonLector.Lista(avisos.Datos).Select(a => JsonLector.Texto(a, "campo") + " (" + JsonLector.Entero(a, "afectadas") + ")"))
            : string.Empty;
        TextoExportacion = aviso.Length > 0 ? Textos.Formatear("Mem_ExportadasAvisos", ruta, aviso) : Textos.Formatear("Mem_Exportadas", ruta);
        MensajeEstado = Textos["Pan_Hecho"];
    }
}
